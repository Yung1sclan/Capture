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

using Windows.Media.Ocr;
using Windows.Graphics.Imaging;
using Windows.Security.Cryptography;
using Microsoft.Win32;

partial class Desk
{
    string captureFolder,selectedShot;
    readonly TextBox historyQuery=new(){Background=panel,Foreground=white,CaretBrush=lime,Padding=new Thickness(10,7,10,7),BorderBrush=edge};
    readonly StackPanel shotRows=new();
    readonly Image shotImage=new(){Stretch=System.Windows.Media.Stretch.Uniform};
    readonly TextBlock shotHeading=Label("Ready to capture",19,white,true);
    readonly TextBlock shotDetails=Label("Select a mode above",14,soft);
    readonly TextBlock shotHelp=Label("Ctrl + Shift + S   ·   Select a region",18,lime,true);
    readonly TextBlock shotCount=Label("History",18,white,true);
    StackPanel shotActions;
    BitmapSource currentShot;
    string[] captureFiles=Array.Empty<string>();
    readonly Dictionary<string,string> captureWords=new();
    static BitmapSource LoadShot(string path,int width=0){
        using var input=File.OpenRead(path);
        var b=new BitmapImage();
        b.BeginInit();b.CacheOption=BitmapCacheOption.OnLoad;b.StreamSource=input;
        if(width>0)b.DecodePixelWidth=width;
        b.EndInit();b.Freeze();return b;
    }
    static string WordsFile(string path)=>Path.ChangeExtension(path,"txt");
    static async Task<string> ReadCaptureWords(BitmapSource bitmap)
    {
        var engine=OcrEngine.TryCreateFromUserProfileLanguages()??OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(e=>e!=null);
        if(engine==null)throw new IOException("No Windows OCR language installed.");
        var ratio=Math.Min(1.0,(double)OcrEngine.MaxImageDimension/Math.Max(bitmap.PixelWidth,bitmap.PixelHeight));
        if(ratio<1)bitmap=new TransformedBitmap(bitmap,new ScaleTransform(ratio,ratio));
        var converted=new FormatConvertedBitmap(bitmap,PixelFormats.Bgra32,null,0);
        int stride=checked(converted.PixelWidth*4);
        var buffer=new byte[checked(stride*converted.PixelHeight)];
        converted.CopyPixels(buffer,stride,0);
        using var software=SoftwareBitmap.CreateCopyFromBuffer(CryptographicBuffer.CreateFromByteArray(buffer),BitmapPixelFormat.Bgra8,converted.PixelWidth,converted.PixelHeight,BitmapAlphaMode.Ignore);
        var recognized=await engine.RecognizeAsync(software);
        return string.Join(Environment.NewLine,recognized.Lines.Select(l=>l.Text));
    }
    async Task IndexShot(string path,BitmapSource source)
    {
        try{
            var words=await Task.Run(()=>ReadCaptureWords(source));
            if(!File.Exists(path))return;
            File.WriteAllText(WordsFile(path),words);
            captureWords[path]=words;
            if(selectedShot==path)status.Text=words.Length==0?"Saved locally   ·   No text detected":"Saved locally   ·   Text indexed";
            if(historyQuery.Text.Length!=0)DrawShotList();
        }catch(Exception ex){if(selectedShot==path)status.Text="Saved image. "+ex.Message;}
    }
    string SaveCapture(BitmapSource bitmap)
    {
        Directory.CreateDirectory(captureFolder);
        var name="Capture "+DateTime.Now.ToString("yyyy-MM-dd HH.mm.ss.fff")+"-"+Guid.NewGuid().ToString("N")[..5]+".png";
        var path=Path.Combine(captureFolder,name);
        var png=new PngBitmapEncoder();png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
        using(var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write))png.Save(stream);
        historyQuery.Clear();
        ReloadShots(path);
        status.Text="Saved locally   ·   Reading text…";
        if(!testing)_=IndexShot(path,currentShot);
        return path;
    }
    void ReloadShots(string selected=null)
    {
        captureFiles=Directory.Exists(captureFolder)?Directory.GetFiles(captureFolder,"Capture *.png").OrderByDescending(p=>p).ToArray():Array.Empty<string>();
        foreach(var path in captureFiles){
            if(captureWords.ContainsKey(path))continue;
            try{if(File.Exists(WordsFile(path)))captureWords[path]=File.ReadAllText(WordsFile(path));}catch(IOException){}
        }
        ChooseShot(captureFiles.Contains(selected)?selected:captureFiles.FirstOrDefault());
    }
    void ChooseShot(string path)
    {
        currentShot=null;selectedShot=null;
        if(path!=null){
            try{currentShot=LoadShot(path);selectedShot=path;}
            catch(Exception ex){status.Text=ex.Message;}
        }
        shotImage.Source=currentShot;
        bool empty=currentShot==null;
        shotHelp.Visibility=empty?Visibility.Visible:Visibility.Collapsed;
        shotActions.IsEnabled=!empty;
        shotHeading.Text=empty?"Ready to capture":File.GetCreationTime(path).ToString("ddd d MMM   ·   h:mm:ss tt");
        shotDetails.Text=empty?"Choose a mode or import an image":$"{currentShot.PixelWidth} × {currentShot.PixelHeight}   ·   {new FileInfo(path).Length/1024d:N0} KB";
        DrawShotList();
    }
    int shotLimit=25;
    void DrawShotList()
    {
        shotRows.Children.Clear();
        var q=historyQuery.Text.Trim();
        var found=captureFiles.Where(p=>Path.GetFileName(p).Contains(q,StringComparison.OrdinalIgnoreCase)
            ||captureWords.GetValueOrDefault(p,"").Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
        shotCount.Text=$"History   ·   {found.Length}";
        if(found.Length==0)shotRows.Children.Add(Label(q.Length==0?"No captures yet":"No matches",15,soft));
        foreach(var p in found.Take(shotLimit)){
            try{
                var thumbnail=new Image{Source=LoadShot(p,100),Width=65,Height=46,Stretch=System.Windows.Media.Stretch.Uniform,Margin=new Thickness(0,0,9,0)};
                var group=new DockPanel();
                group.Children.Add(thumbnail);
                var when=File.GetCreationTime(p);
                group.Children.Add(Column(Label(when.ToString("h:mm:ss tt"),15,white,true),Label(when.ToString("d MMM yyyy"),14,soft)));
                var tile=Box(group,9,p==selectedShot?lime:edge);tile.Cursor=Cursors.Hand;
                tile.ToolTip=Path.GetFileName(p);
                tile.MouseLeftButtonUp+=(_,_)=>ChooseShot(p);
                shotRows.Children.Add(tile);
            }catch(IOException){}catch(NotSupportedException){}catch(FileFormatException){}
        }
        if(found.Length>shotLimit)shotRows.Children.Add(Btn("Show more",()=>{shotLimit+=25;DrawShotList();}));
    }
    void PinShot()
    {
        var pic=new Image{Source=currentShot,Stretch=System.Windows.Media.Stretch.Uniform};
        var popup=new Window{Title="Pinned capture",Topmost=true,ResizeMode=ResizeMode.CanResizeWithGrip,
            Width=Math.Clamp(currentShot.PixelWidth,260,660),Height=Math.Clamp(currentShot.PixelHeight+54,180,580),
            WindowStyle=WindowStyle.None,Background=bg,FontFamily=FontFamily,FontSize=15,Icon=Icon};
        var frame=new DockPanel{Margin=new Thickness(6)};
        var bar=Pair(Label("  Pinned",14,lime,true),Btn("×",popup.Close));
        DockPanel.SetDock(bar,Dock.Top);frame.Children.Add(bar);frame.Children.Add(pic);
        popup.Content=frame;
        popup.MouseLeftButtonDown+=(_,e)=>{if(e.LeftButton==MouseButtonState.Pressed)popup.DragMove();};
        popup.KeyDown+=(_,e)=>{if(e.Key==Key.Escape)popup.Close();};
        if(testing){popup.ShowActivated=false;popup.ShowInTaskbar=false;popup.WindowStartupLocation=WindowStartupLocation.Manual;popup.Left=-14000;popup.Top=-14000;}
        popup.Show();
    }
    void SendShot(string app)
    {
        var path=SuiteApp(app);
        var start=new ProcessStartInfo(path){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(path)};
        start.ArgumentList.Add(selectedShot);
        Process.Start(start);
    }
    async Task TextShot()
    {
        var path=selectedShot;
        if(!captureWords.ContainsKey(path))await IndexShot(path,currentShot);
        if(!captureWords.TryGetValue(path,out var text))return;
        var dialog=new Window{Owner=this,Title="Extracted text",Background=bg,FontFamily=FontFamily,FontSize=16,
            Width=560,Height=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var input=new TextBox{Text=text,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,
            Foreground=white,Background=panel,Padding=new Thickness(12),BorderBrush=edge,CaretBrush=lime,Margin=new Thickness(0,14,0,0)};
        var dock=new DockPanel{Margin=new Thickness(16)};
        var title=Pair(Label(text.Length==0?"No text detected":"Extracted text",20,white,true),
            Btn("Copy text",()=>{if(input.Text.Length>0)Clipboard.SetText(input.Text);dialog.Close();},true));
        DockPanel.SetDock(title,Dock.Top);dock.Children.Add(title);dock.Children.Add(input);
        dialog.Content=dock;dialog.ShowDialog();
    }
    void RecycleShot()
    {
        var path=selectedShot;
        if(MessageBox.Show(this,"Move this local PNG and its extracted text to the Recycle Bin?","Remove capture",MessageBoxButton.YesNo,MessageBoxImage.Question,MessageBoxResult.No)!=MessageBoxResult.Yes)return;
        foreach(var file in new[]{WordsFile(path),path})if(File.Exists(file))
            Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(file,Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs,Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
        captureWords.Remove(path);ReloadShots();status.Text="History updated";
    }
    void CaptureDesk()
    {
        captureFolder=testing?Path.GetFullPath("Sample shots "+Guid.NewGuid().ToString("N")):
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Interrupted","Capture");
        var modes=Row();
        foreach(string mode in new[]{"Region","Window","Fullscreen","Scroll"}){
            var b=Btn(mode,async()=>await TakeCapture(mode),mode=="Region");
            if(mode=="Scroll")b.ToolTip="Select the scrolling content only. Skip fixed headers and scrollbars.";
            modes.Children.Add(b);
        }
        modes.Children.Add(Btn("Import",()=>{
            var dialog=new OpenFileDialog{Filter="Image files|*.png;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"};
            if(dialog.ShowDialog(this)==true)SaveCapture(LoadShot(dialog.FileName));
        }));
        AddTop(Pair(Label("New capture",26,white,true),modes),20);
        Bottom(Pair(status,Btn("Open folder",()=>Open(Directory.CreateDirectory(captureFolder).FullName))));
        status.Text="Ctrl + Shift + S   ·   Images and OCR text stay on this PC";
        var container=new DockPanel();
        var sidebar=new DockPanel{Width=222,Margin=new Thickness(0,0,16,0)};
        historyQuery.ToolTip="Search by date, filename or text in a screenshot";
        historyQuery.TextChanged+=(_,_)=>{shotLimit=25;DrawShotList();};
        var search=Column(shotCount,Label("Search text or date",14,soft),historyQuery);
        search.Margin=new Thickness(0,0,0,10);
        DockPanel.SetDock(search,Dock.Top);sidebar.Children.Add(search);
        sidebar.Children.Add(new ScrollViewer{Content=shotRows,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});
        container.Children.Add(sidebar);
        var preview=new DockPanel();
        var detail=Column(shotHeading,shotDetails);detail.Margin=new Thickness(0,0,0,12);
        DockPanel.SetDock(detail,Dock.Top);preview.Children.Add(detail);
        shotActions=new StackPanel();
        var controls=new WrapPanel();
        void ControlButton(string label,Action click,bool primary=false){
            var b=Btn(label,click,primary);b.Margin=new Thickness(0,4,5,0);b.Padding=new Thickness(10,7,10,7);controls.Children.Add(b);
        }
        ControlButton("Edit",()=>EditCapture(currentShot,edited=>SaveCapture(edited)),true);
        ControlButton("Copy",()=>{Clipboard.SetImage(currentShot);status.Text="Image copied";});
        ControlButton("Read text",async()=>await TextShot());
        ControlButton("Pin",PinShot);
        ControlButton("DropZone",()=>SendShot("DropZone"));
        ControlButton("Convert",()=>SendShot("Universal Converter"));
        ControlButton("Save as",()=>{
            var save=new SaveFileDialog{FileName=Path.GetFileName(selectedShot),Filter="PNG image|*.png",OverwritePrompt=true};
            if(save.ShowDialog(this)==true&&!string.Equals(selectedShot,save.FileName,StringComparison.OrdinalIgnoreCase))File.Copy(selectedShot,save.FileName,true);
        });
        ControlButton("Remove",RecycleShot);
        shotActions.Children.Add(controls);DockPanel.SetDock(shotActions,Dock.Bottom);preview.Children.Add(shotActions);
        shotHelp.HorizontalAlignment=HorizontalAlignment.Center;
        var visual=new Grid();visual.Children.Add(shotImage);visual.Children.Add(shotHelp);
        preview.Children.Add(Box(visual,10));
        container.Children.Add(preview);
        body.Children.Add(container);
        ReloadShots();
        if(!testing)SourceInitialized+=(_,_)=>CaptureHotkey();
    }
    async Task TestCapture(Action<bool,string> check)
    {
        var handle=new WindowInteropHelper(this).Handle;
        if(CapNative.RegisterHotKey(handle,28841,0x4006,0x53))
            check(CapNative.UnregisterHotKey(handle,28841),"Ctrl + Shift + S registered and released");
        else check(true,"Ctrl + Shift + S already reserved, capture buttons available");
        await TestCaptureEditor(check);
        var visual=new DrawingVisual();
        using(var context=visual.RenderOpen()){
            context.DrawRectangle(white,null,new Rect(0,0,720,310));
            context.DrawRectangle(bg,null,new Rect(0,0,720,94));
            context.DrawRectangle(lime,null,new Rect(40,39,65,15));
            void Text(string text,int x,int y,int size,Brush ink)=>context.DrawText(new FormattedText(text,System.Globalization.CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight,new Typeface("Segoe UI"),size,ink,1),new Point(x,y));
            Text("Sample image",130,20,36,white);
            Text("CAPTURE TEST",40,132,55,bg);
            Text("Search the text in this image",40,228,31,bg);
        }
        var bitmap=new RenderTargetBitmap(720,310,96,96,PixelFormats.Pbgra32);
        bitmap.Render(visual);bitmap.Freeze();
        var file=SaveCapture(bitmap);
        check(LoadShot(file).PixelWidth==720,"PNG history round trip");
        await IndexShot(file,currentShot);
        check(captureWords.GetValueOrDefault(file,"").Contains("CAPTURE",StringComparison.OrdinalIgnoreCase),"Windows OCR on sample text");
        historyQuery.Text="capture test";check(shotRows.Children.OfType<Border>().Any(),"OCR search result");
        historyQuery.Clear();
        var pixels=new byte[400*300*4];new Random(8).NextBytes(pixels);
        var source=BitmapSource.Create(400,300,96,96,PixelFormats.Bgr32,null,pixels,1600);
        var top=new CroppedBitmap(source,new Int32Rect(0,0,400,200));
        var next=new CroppedBitmap(source,new Int32Rect(0,100,400,200));
        var joined=JoinCapture(top,next);
        var result=new byte[pixels.Length];joined.CopyPixels(result,1600,0);
        check(joined.PixelHeight==300 && pixels.SequenceEqual(result),"Scrolling stitch matches original pixels");
        try{JoinCapture(top,top);throw new Exception("Duplicate accepted");}catch(IOException){check(true,"Duplicate frame rejected");}
        check(Path.GetFileName(SuiteApp("DropZone")) == "DropZone.exe" && (Path.GetFileName(SuiteApp("Universal Converter")) is "Universal Converter.exe" or "Universal-Converter.exe"), "Export app paths");
        var size=CapNative.Desktop();
        check(CapNative.Windows(size).Count>0,"Visible window bounds available");
        var crop=new CroppedBitmap(bitmap,new Int32Rect(40,39,65,15));
        var sample=new byte[65*15*4];crop.CopyPixels(sample,65*4,0);
        check(sample[1]==250&&sample[2]==188,"Region crop preserved colour");
        var before=Application.Current.Windows.Count;
        PinShot();
        var pinned=Application.Current.Windows.OfType<Window>().Single(w=>w.Title=="Pinned capture");
        check(pinned.Topmost&&Application.Current.Windows.Count==before+1,"Pinned test image");
        pinned.Close();
        check(size.Width>0&&CapNative.Pixels(new Int32Rect(size.X,size.Y,1,1)).PixelWidth==1,"Screen read API available");
        status.Text="Test image   ·   OCR text indexed locally";
    }
}

