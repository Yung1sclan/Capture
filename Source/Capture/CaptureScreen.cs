using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Runtime.InteropServices;
using System.Diagnostics;

partial class Desk
{
    static class CapNative
    {
        [StructLayout(LayoutKind.Sequential)] internal struct Bounds { public int X,Y,Right,Bottom; }
        [DllImport("user32")] internal static extern int GetSystemMetrics(int code);
        [DllImport("user32")] static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32")] static extern int ReleaseDC(IntPtr h,IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32")] static extern IntPtr CreateCompatibleBitmap(IntPtr dc,int w,int h);
        [DllImport("gdi32")] static extern IntPtr SelectObject(IntPtr dc,IntPtr obj);
        [DllImport("gdi32")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("gdi32")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32")] static extern bool BitBlt(IntPtr dst,int x,int y,int w,int h,IntPtr src,int sx,int sy,uint operation);
        [DllImport("user32")] internal static extern bool RegisterHotKey(IntPtr h,int id,uint modifiers,uint key);
        [DllImport("user32")] internal static extern bool UnregisterHotKey(IntPtr h,int id);
        [DllImport("user32")] internal static extern bool SetWindowPos(IntPtr h,IntPtr after,int x,int y,int w,int height,uint flags);
        [DllImport("user32")] static extern bool GetWindowRect(IntPtr h,out Bounds rect);
        [DllImport("user32")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32")] static extern bool IsIconic(IntPtr h);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h,uint attr,out Bounds rect,int size);
        [DllImport("dwmapi")] static extern int DwmGetWindowAttribute(IntPtr h,uint attr,out int cloaked,int size);
        delegate bool Enumerate(IntPtr h, IntPtr arg);
        [DllImport("user32")] static extern bool EnumWindows(Enumerate cb,IntPtr arg);
        internal static Int32Rect Desktop()=>new(GetSystemMetrics(76),GetSystemMetrics(77),GetSystemMetrics(78),GetSystemMetrics(79));
        internal static List<Int32Rect> Windows(Int32Rect whole)
        {
            var result=new List<Int32Rect>();
            EnumWindows((h,_)=>{
                if(!IsWindowVisible(h)||IsIconic(h)||DwmGetWindowAttribute(h,14,out int hidden,4)==0&&hidden!=0)return true;
                if(DwmGetWindowAttribute(h,9,out Bounds r,16)!=0&&!GetWindowRect(h,out r))return true;
                int x=Math.Max(0,r.X-whole.X),y=Math.Max(0,r.Y-whole.Y);
                int w=Math.Min(whole.Width,r.Right-whole.X)-x, height=Math.Min(whole.Height,r.Bottom-whole.Y)-y;
                if(w>=24&&height>=24)result.Add(new Int32Rect(x,y,w,height));
                return true;
            },IntPtr.Zero);
            return result;
        }
        internal static BitmapSource Pixels(Int32Rect area)
        {
            var desktop=GetDC(IntPtr.Zero);
            var memory=CreateCompatibleDC(desktop);
            var bmp=CreateCompatibleBitmap(desktop,area.Width,area.Height);
            var previous=SelectObject(memory,bmp);
            try{
                if(bmp==IntPtr.Zero||!BitBlt(memory,0,0,area.Width,area.Height,desktop,area.X,area.Y,0x40CC0020))
                    throw new IOException("Could not read this display.");
                var source=Imaging.CreateBitmapSourceFromHBitmap(bmp,IntPtr.Zero,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions());
                return Opaque(source);
            }finally{
                SelectObject(memory,previous);DeleteObject(bmp);DeleteDC(memory);ReleaseDC(IntPtr.Zero,desktop);
            }
        }
        internal static BitmapSource Opaque(BitmapSource src)
        {
            int stride=checked(src.PixelWidth*4);
            var bytes=new byte[checked(stride*src.PixelHeight)];
            if(src.Format!=PixelFormats.Bgr32&&src.Format!=PixelFormats.Bgra32)
                src=new FormatConvertedBitmap(src,PixelFormats.Bgr32,null,0);
            src.CopyPixels(bytes,stride,0);
            var image=BitmapSource.Create(src.PixelWidth,src.PixelHeight,96,96,PixelFormats.Bgr32,null,bytes,stride);
            image.Freeze();return image;
        }
    }

    // The frozen desktop and the selection share physical pixels, including negative monitor origins.
    Int32Rect PickCaptureArea(BitmapSource screen,Int32Rect desktop,bool windowMode)
    {
        var windows=windowMode?CapNative.Windows(desktop):null;
        var overlay=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            ShowInTaskbar=false,Cursor=Cursors.Cross,WindowStartupLocation=WindowStartupLocation.Manual,
            Width=desktop.Width,Height=desktop.Height,Left=desktop.X,Top=desktop.Y,Background=Brushes.Black};
        var background=new Image{Source=screen,Stretch=Stretch.Fill};
        var stage=new Canvas{Background=Brushes.Transparent,ClipToBounds=true};
        var selection=new Border{BorderBrush=lime,BorderThickness=new Thickness(2),Visibility=Visibility.Collapsed};
        var hint=Box(Label(windowMode?"Click a window   ·   Esc cancels":"Drag to select   ·   Esc cancels",16,white,true),10);
        Canvas.SetLeft(hint,30);Canvas.SetTop(hint,30);
        var surface=new Grid();
        surface.Children.Add(background);surface.Children.Add(stage);
        stage.Children.Add(selection);stage.Children.Add(hint);overlay.Content=surface;
        overlay.SourceInitialized+=(_,_)=>CapNative.SetWindowPos(new WindowInteropHelper(overlay).Handle,new IntPtr(-1),desktop.X,desktop.Y,desktop.Width,desktop.Height,0);
        Int32Rect chosen=default;
        Point? origin=null;
        void Update(Point point)
        {
            double sx=desktop.Width/stage.ActualWidth,sy=desktop.Height/stage.ActualHeight;
            int x=Math.Clamp((int)Math.Round(point.X*sx),0,desktop.Width),y=Math.Clamp((int)Math.Round(point.Y*sy),0,desktop.Height);
            if(windowMode)chosen=windows.FirstOrDefault(b=>x>=b.X&&x<b.X+b.Width&&y>=b.Y&&y<b.Y+b.Height);
            else if(origin.HasValue){
                int px=Math.Clamp((int)Math.Round(origin.Value.X*sx),0,desktop.Width),py=Math.Clamp((int)Math.Round(origin.Value.Y*sy),0,desktop.Height);
                chosen=new Int32Rect(Math.Min(px,x),Math.Min(py,y),Math.Abs(x-px),Math.Abs(y-py));
            }else return;
            selection.Visibility=Visibility.Visible;
            Canvas.SetLeft(selection,chosen.X/sx);Canvas.SetTop(selection,chosen.Y/sy);
            selection.Width=chosen.Width/sx;selection.Height=chosen.Height/sy;
            ((TextBlock)hint.Child).Text=$"{chosen.Width} × {chosen.Height}    ·    Esc cancels";
            Canvas.SetLeft(hint,Math.Max(0,Math.Min(point.X+18,stage.ActualWidth-220)));
            Canvas.SetTop(hint,Math.Max(0,Math.Min(point.Y+18,stage.ActualHeight-65)));
        }
        overlay.MouseLeftButtonDown+=(_,e)=>{origin=e.GetPosition(stage);stage.CaptureMouse();Update(origin.Value);};
        overlay.MouseMove+=(_,e)=>Update(e.GetPosition(stage));
        overlay.MouseLeftButtonUp+=(_,e)=>{
            if(!origin.HasValue)return;
            Update(e.GetPosition(stage));stage.ReleaseMouseCapture();
            overlay.DialogResult=chosen.Width>1&&chosen.Height>1;
        };
        overlay.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)overlay.DialogResult=false;};
        overlay.MouseRightButtonDown+=(_,_)=>overlay.DialogResult=false;
        return overlay.ShowDialog()==true?chosen:Int32Rect.Empty;
    }

    // Match the bottom of the preceding frame to the top of the next one.
    // Reject low-detail or ambiguous joins rather than silently omitting content.
    static BitmapSource JoinCapture(BitmapSource old,BitmapSource next)
    {
        int w=old.PixelWidth,h=next.PixelHeight,rows=old.PixelHeight;
        if(next.PixelWidth!=w||rows<h||h<60||w<60)throw new IOException("Choose a larger scrolling area.");
        var last=new byte[w*h*4];var now=new byte[last.Length];
        old.CopyPixels(new Int32Rect(0,rows-h,w,h),last,w*4,0);
        next.CopyPixels(now,w*4,0);
        if(last.AsSpan().SequenceEqual(now))throw new IOException("No movement detected. Scroll down first.");
        int shift=0,best=0,runner=0;
        for(int d=1;d<=h-h/5;d++){
            int same=0,contrast=0;
            for(int j=0;j<40;j++){
                int y=j*(h-d-1)/40;
                for(int k=1;k<=40;k++){
                    int i=(w*y+w*k/42)*4,offset=i+d*w*4;
                    if(Math.Abs(now[i]-last[offset])+Math.Abs(now[i+1]-last[offset+1])+Math.Abs(now[i+2]-last[offset+2])<=12)same++;
                    if(Math.Abs(now[i+1]-now[i+1+w*4])>20)contrast++;
                }
            }
            if(contrast<6)continue;
            if(same>best){runner=best;best=same;shift=d;}
            else if(same>runner)runner=same;
        }
        if(best<1510||best-runner<5)throw new IOException("No clear overlap. Scroll back a little and try again.");
        if((long)(rows+shift)*w>35000000)throw new IOException("Image limit reached. Finish this capture.");
        var joined=new byte[checked((rows+shift)*w*4)];
        old.CopyPixels(joined,w*4,0);
        Buffer.BlockCopy(now,(h-shift)*w*4,joined,rows*w*4,shift*w*4);
        var result=BitmapSource.Create(w,rows+shift,96,96,PixelFormats.Bgr32,null,joined,w*4);
        result.Freeze();return result;
    }

    async Task<BitmapSource> ScrollingCapture(BitmapSource first,Int32Rect area)
    {
        if(area.Width<60||area.Height<60)throw new IOException("Choose at least 60 × 60 pixels for scrolling.");
        BitmapSource combined=CapNative.Opaque(first);
        var done=new TaskCompletionSource<BitmapSource>();
        var tool=new Window{WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,Topmost=true,
            Background=bg,FontFamily=FontFamily,FontSize=15,Width=465,SizeToContent=SizeToContent.Height,Title="Scrolling capture"};
        var message=Label("Scroll down about half a page, then append.",14,soft);
        var countLabel=Label("1 frame",16,lime,true);int frames=1;
        var controls=Row(Btn("Append",async()=>{
            tool.Hide();
            try{
                await Task.Delay(220);
                var snap=CapNative.Pixels(area);
                combined=await Task.Run(()=>JoinCapture(combined,snap));
                countLabel.Text=$"{++frames} frames";
                message.Text=$"{combined.PixelWidth} × {combined.PixelHeight}    ·    Scroll again or finish";
            }catch(Exception ex){message.Text=ex.Message;}
            finally{if(!done.Task.IsCompleted)tool.Show();}
        }),Btn("Finish",()=>{done.TrySetResult(combined);tool.Close();},true),Btn("Cancel",()=>tool.Close()));
        var content=Column(Pair(countLabel,controls),message);content.Margin=new Thickness(14);
        tool.Content=content;tool.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed)tool.DragMove();};
        tool.Closed+=(_,_)=>done.TrySetResult(null);
        tool.Show();return await done.Task;
    }

    bool captureBusy;
    async Task TakeCapture(string mode)
    {
        if(captureBusy)return;
        captureBusy=true;
        BitmapSource shot=null;
        try{
            Hide();await Task.Delay(240);
            var desktop=CapNative.Desktop();
            var screen=CapNative.Pixels(desktop);
            if(mode=="Fullscreen")shot=screen;
            else{
                var area=PickCaptureArea(screen,desktop,mode=="Window");
                if(!area.IsEmpty){
                    var crop=new CroppedBitmap(screen,area);crop.Freeze();shot=crop;
                    if(mode=="Scroll")shot=await ScrollingCapture(shot,new Int32Rect(area.X+desktop.X,area.Y+desktop.Y,area.Width,area.Height));
                }
            }
        }catch(Exception ex){status.Text=ex.Message;}
        finally{captureBusy=false;WindowState=WindowState.Normal;Show();Activate();}
        if(shot!=null)SaveCapture(shot);
    }
    void CaptureHotkey()
    {
        const int id=28841;
        var handle=new WindowInteropHelper(this).Handle;
        if(!CapNative.RegisterHotKey(handle,id,0x4006,0x53)){
            status.Text="Ctrl + Shift + S is in use. Choose a capture mode above.";return;
        }
        HwndSource.FromHwnd(handle).AddHook((IntPtr hwnd,int msg,IntPtr w,IntPtr l,ref bool handled)=>{
            if(msg==0x312&&w.ToInt32()==id&&IsEnabled&&!captureBusy){handled=true;Dispatcher.InvokeAsync(()=>TakeCapture("Region"));}
            return IntPtr.Zero;
        });
        Closed+=(_,_)=>CapNative.UnregisterHotKey(handle,id);
    }
}
