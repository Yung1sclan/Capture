using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

partial class Desk
{
    void EditCapture(BitmapSource original, Action<BitmapSource> save)
    {
        var editor = new CaptureEditor(original, save) { Owner = this, Icon = Icon };
        editor.ShowDialog();
    }

    // The drawing surface always uses source pixels. Only the outer wrapper is scaled.
    sealed class CaptureEditor : Window
    {
        readonly Canvas paper = new() { ClipToBounds = true, Cursor = Cursors.Cross };
        readonly ScaleTransform scale = new();
        readonly ScrollViewer viewport = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, Background = Paint("121314") };
        readonly Stack<UIElement> undone = new();
        readonly Dictionary<string, Button> tools = new();
        readonly TextBlock hint = Label("", 14, soft);
        readonly TextBlock zoom = Label("", 14, soft);
        readonly TextBox words = new() { Foreground = white, Background = bg, BorderBrush = edge,
            Padding = new Thickness(8, 5, 8, 5), FontSize = 15, MaxLength = 260, Visibility = Visibility.Collapsed,
            VerticalContentAlignment = VerticalAlignment.Center, CaretBrush = lime, Margin = new Thickness(8, 0, 0, 0) };
        readonly Button undo, redo, hex, rgb, weight;
        readonly Border preview = new() { CornerRadius = new CornerRadius(5), Width = 21, Height = 21, Margin = new Thickness(12,0,0,0) };
        readonly Action<BitmapSource> save;
        readonly int w, h;
        Point origin;
        UIElement pending;
        bool fitted = true, saved;
        string tool;
        int thickness = 4;
        Brush ink;

        public CaptureEditor(BitmapSource src, Action<BitmapSource> callback)
        {
            save = callback;
            w = src.PixelWidth; h = src.PixelHeight;
            Title = "Capture   ·   Edit";
            Background = bg; Foreground = white; FontFamily = TypefaceFor("HK Grotesk"); FontSize = 15;
            MinWidth = 810; MinHeight = 420;
            Width = Math.Min(1120, SystemParameters.WorkArea.Width);
            Height = Math.Min(790, SystemParameters.WorkArea.Height);
            WindowStyle = WindowStyle.None; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new() { CaptionHeight = 0, GlassFrameThickness = new Thickness(0),
                ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false });

            var layout = new DockPanel { Margin = new Thickness(18, 8, 18, 12) };
            Content = layout;
            void DockRow(FrameworkElement r, Dock side, int gap = 10)
            {
                r.Margin = side == Dock.Top ? new Thickness(0,0,0,gap) : new Thickness(0,gap,0,0);
                DockPanel.SetDock(r, side); layout.Children.Add(r);
            }
            var header = new Border { Background = bg, Height = 52, Child = Pair(
                Row(Label("Capture", 22, white, true), Label("    /    Edit", 17, soft)),
                Row(Btn("Copy image", Copy), Btn("Save copy", SaveCopy, true), Btn("×", Close))) };
            header.MouseLeftButtonDown += (_, e) => {
                if (e.ClickCount == 2) WindowState = WindowState == WindowState.Normal ? WindowState.Maximized : WindowState.Normal;
                else if (e.LeftButton == MouseButtonState.Pressed) DragMove();
            };
            DockRow(header, Dock.Top);
            foreach (var name in new[] { "Pen", "Arrow", "Box", "Text", "Blur", "Cover", "Picker" })
            {
                var b = Btn(name, () => Choose(name));
                b.Padding = new Thickness(10, 7, 10, 7);
                tools.Add(name,b);
            }
            undo = Btn("Undo", Undo); redo = Btn("Redo", Redo);
            DockRow(Pair(Row(tools.Values.ToArray()), Row(undo, redo)), Dock.Top);
            var palette = Row();
            foreach (var b in new[] { lime, red, Paint("ffc759"), Paint("6dcaff"), white, Brushes.Black })
            {
                var swatch = Btn("", () => Pick(b));
                swatch.Padding = new Thickness(4);
                swatch.Content = new Border { Background = b, Width = 23, Height = 23, CornerRadius = new CornerRadius(6) };
                palette.Children.Add(swatch);
            }
            weight = Btn("4 px", () => {
                thickness = thickness switch { 2 => 4, 4 => 8, 8 => 12, _ => 2 }; weight.Content = thickness + " px";
            });
            weight.ToolTip = "Change stroke and text size"; palette.Children.Add(weight);
            hex = Btn("", () => CopyValue(false)); rgb = Btn("", () => CopyValue(true));
            hex.ToolTip = "Copy hex"; rgb.ToolTip = "Copy RGB";
            var settings = new DockPanel();
            settings.Children.Add(palette);
            var values = Row(preview,hex,rgb); DockPanel.SetDock(values,Dock.Right); settings.Children.Add(values);
            settings.Children.Add(words);
            DockRow(settings, Dock.Top);
            zoom.Width = 63; zoom.TextAlignment = TextAlignment.Center;
            DockRow(Pair(hint, Row(Label($"{w} × {h}    ", 14, soft),
                Btn("−", () => SetZoom(scale.ScaleX / 1.25)), zoom, Btn("+", () => SetZoom(scale.ScaleX * 1.25)),
                Btn("1:1", () => SetZoom(1)), Btn("Fit", Fit))), Dock.Bottom);

            paper.Width = w; paper.Height = h;
            paper.Children.Add(new Image { Width=w, Height=h, Stretch=System.Windows.Media.Stretch.Fill, Source=src });
            // The shared theme's scrollbar template is vertical only.
            viewport.Resources[typeof(ScrollBar)] = new Style(typeof(ScrollBar));
            viewport.Content = new Border { Child=paper, LayoutTransform=scale, HorizontalAlignment=HorizontalAlignment.Center,
                VerticalAlignment=VerticalAlignment.Center };
            layout.Children.Add(viewport);
            viewport.SizeChanged += (_, _) => { if (fitted) Fit(); };
            viewport.PreviewMouseWheel += (_, e) => {
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
                SetZoom(scale.ScaleX * (e.Delta > 0 ? 1.25 : .8)); e.Handled = true;
            };
            paper.MouseLeftButtonDown += (_, e) => {
                if (pending != null) return;
                var p = e.GetPosition(paper);
                if (tool == "Picker") { Sample(p); return; }
                if (tool == "Text" && string.IsNullOrWhiteSpace(words.Text)) { words.Focus(); return; }
                Focus(); Begin(p); paper.CaptureMouse();
            };
            paper.MouseMove += (_, e) => { if (pending != null) MoveTo(e.GetPosition(paper)); };
            paper.MouseLeftButtonUp += (_, e) => {
                if (pending == null) return;
                try { Finish(e.GetPosition(paper)); }
                finally { paper.ReleaseMouseCapture(); }
            };
            paper.LostMouseCapture += (_, _) => Cancel();
            PreviewKeyDown += (_, e) => {
                if (e.Key == Key.Escape) { Cancel(); paper.ReleaseMouseCapture(); Focus(); return; }
                if (!Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) return;
                if (e.Key == Key.S) SaveCopy();
                else if (words.IsKeyboardFocusWithin) return;
                else if (e.Key == Key.C) Copy();
                else if (e.Key == Key.Z) Undo();
                else if (e.Key == Key.Y) Redo();
                else return;
                e.Handled = true;
            };
            Closing += (_,e) => {
                if (!saved && paper.Children.Count > 1 && MessageBox.Show(this, "Discard your edits?", "Capture",
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) e.Cancel = true;
            };
            Pick(lime); Choose("Arrow"); History();
        }
        void SetZoom(double factor)
        {
            fitted = false;
            var limit = Math.Min(8, 900000d / Math.Max(w,h));
            scale.ScaleX = scale.ScaleY = Math.Clamp(factor, .001, limit);
            zoom.Text = scale.ScaleX.ToString("0.#%");
        }
        void Fit()
        {
            SetZoom(Math.Min(1, Math.Min((viewport.ActualWidth-12)/w, (viewport.ActualHeight-12)/h)));
            fitted = true;
        }
        void Choose(string name)
        {
            tool = name;
            foreach (var pair in tools) pair.Value.Foreground = pair.Key == tool ? lime : white;
            words.Visibility = tool == "Text" ? Visibility.Visible : Visibility.Collapsed;
            if (tool == "Text") words.Focus();
            hint.Text = tool switch {
                "Text" => "Type above, then click the image",
                "Picker" => "Click a pixel to sample its colour",
                "Blur" => "Drag to blur. Use Cover to hide secrets.",
                "Cover" => "Drag to cover with a solid colour",
                _ => "Drag to draw   ·   Ctrl + wheel to zoom"
            };
        }
        void History() { undo.IsEnabled = paper.Children.Count > 1; redo.IsEnabled = undone.Count > 0; }
        void Undo()
        {
            if (pending != null || paper.Children.Count < 2) return;
            undone.Push(paper.Children[paper.Children.Count-1]); paper.Children.RemoveAt(paper.Children.Count-1); History();
        }
        void Redo()
        {
            if (pending != null || undone.Count == 0) return;
            paper.Children.Add(undone.Pop()); History();
        }
        void Pick(Brush brush)
        {
            ink = preview.Background = brush;
            var c = ((SolidColorBrush)brush).Color;
            hex.Content = $"#{c.R:X2}{c.G:X2}{c.B:X2}"; rgb.Content = $"RGB  {c.R}, {c.G}, {c.B}";
        }
        void CopyValue(bool useRgb)
        {
            Clipboard.SetText((string)(useRgb ? rgb : hex).Content);
            hint.Text = "Colour copied";
        }
        void Sample(Point p)
        {
            var pixel = RenderRegion(Math.Clamp((int)p.X,0,w-1),Math.Clamp((int)p.Y,0,h-1),1,1);
            var bytes = new byte[4]; pixel.CopyPixels(bytes,4,0);
            Pick(new SolidColorBrush(Color.FromRgb(bytes[2],bytes[1],bytes[0])));
            hint.Text = "Click HEX or RGB to copy";
        }
        void Begin(Point p)
        {
            origin = p;
            pending = tool switch {
                "Pen" or "Arrow" => new Polyline { Stroke=ink,StrokeThickness=thickness,StrokeLineJoin=PenLineJoin.Round,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Points=new PointCollection{p} },
                "Text" => new TextBlock { Text=words.Text, Foreground=ink, FontFamily=heading, FontSize=12+thickness*3, Background=Paint("191a1b"), Padding=new Thickness(5,2,5,2) },
                "Cover" => new Rectangle { Fill=ink },
                "Blur" => new Rectangle { Fill=Paint("66555555"), Stroke=lime,StrokeThickness=1 },
                _ => new Rectangle { Stroke=ink,StrokeThickness=thickness }
            };
            paper.Children.Add(pending);
            MoveTo(p);
        }
        void MoveTo(Point p)
        {
            p = new Point(Math.Clamp(p.X,0,w),Math.Clamp(p.Y,0,h));
            if (pending is Polyline line)
            {
                if (tool == "Pen") { line.Points.Add(p); return; }
                var direction = p-origin;
                var size = Math.Min(direction.Length*.55,thickness*4+6);
                if (size <= 0) return;
                direction.Normalize();
                var basePoint = p - direction*size;
                var wing = new Vector(-direction.Y,direction.X)*size*.55;
                line.Points = new PointCollection {origin,p,basePoint+wing,p,basePoint-wing};
                return;
            }
            if (pending is Rectangle r)
            {
                var bounds = new Rect(origin,p);
                Canvas.SetLeft(r,Math.Floor(bounds.Left)); Canvas.SetTop(r,Math.Floor(bounds.Top));
                r.Width = Math.Ceiling(bounds.Right)-Math.Floor(bounds.Left);
                r.Height = Math.Ceiling(bounds.Bottom)-Math.Floor(bounds.Top);
            }
            else { Canvas.SetLeft(pending,p.X); Canvas.SetTop(pending,p.Y); }
        }
        void Cancel()
        {
            if (pending != null) paper.Children.Remove(pending);
            pending = null;
        }
        void Finish(Point p)
        {
            MoveTo(p);
            if (pending is Rectangle rect)
            {
                if (rect.Width<1 || rect.Height<1) { Cancel(); return; }
                if (tool=="Blur")
                {
                    int x=(int)Canvas.GetLeft(rect), y=(int)Canvas.GetTop(rect);
                    Cancel();
                    var region = RenderRegion(x,y,(int)rect.Width,(int)rect.Height);
                    var blurred = new Image { Width=rect.Width,Height=rect.Height, Source=Blur(region) };
                    Canvas.SetLeft(blurred,x); Canvas.SetTop(blurred,y);
                    paper.Children.Add(blurred);
                }
            }
            pending=null; undone.Clear(); History();
        }
        static BitmapSource Blur(BitmapSource source)
        {
            // Separable box filters keep the blur work proportional to the pixel count.
            int width=source.PixelWidth, height=source.PixelHeight;
            var input=new byte[checked(width*height*4)]; var output=new byte[input.Length];
            source.CopyPixels(input,width*4,0);
            void Pass(int count,int length,int gap,int stride)
            {
                const int radius=10;
                for(int line=0;line<count;line++) for(int channel=0;channel<4;channel++)
                {
                    int first=line*gap+channel;
                    int sum=0;
                    for(int i=0;i<Math.Min(radius,length);i++) sum+=input[first+i*stride];
                    for(int i=0;i<length;i++){
                        if(i+radius<length)sum+=input[first+(i+radius)*stride];
                        if(i>radius)sum-=input[first+(i-radius-1)*stride];
                        output[first+i*stride]=(byte)(sum/(Math.Min(i+radius+1,length)-Math.Max(i-radius,0)));
                    }
                }
                (input,output)=(output,input);
            }
            for(int i=0;i<2;i++){Pass(height,width,width*4,4);Pass(width,height,4,width*4);}
            var result=BitmapSource.Create(width,height,96,96,PixelFormats.Pbgra32,null,input,width*4);
            result.Freeze();return result;
        }
        BitmapSource RenderRegion(int x,int y,int width,int height)
        {
            paper.Measure(new Size(w,h)); paper.Arrange(new Rect(0,0,w,h)); paper.UpdateLayout();
            var visual = new DrawingVisual();
            using(var dc = visual.RenderOpen()){
                var image = new VisualBrush(paper) { ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(x,y,width,height),Stretch=System.Windows.Media.Stretch.Fill };
                dc.DrawRectangle(image,null,new Rect(0,0,width,height));
            }
            var bitmap = new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bitmap.Render(visual); bitmap.Freeze(); return bitmap;
        }
        void Copy()
        {
            if(pending!=null)return;
            Clipboard.SetImage(RenderRegion(0,0,w,h)); hint.Text="Image copied";
        }
        void SaveCopy()
        {
            if(pending!=null)return;
            save(RenderRegion(0,0,w,h)); saved=true; Close();
        }
        public static void Verify(Action<bool,string> check)
        {
            var data=new byte[128*96*4];
            for(int i=0;i<data.Length;i+=4){data[i+2]=(byte)(i/4%128<64?255:0);data[i+3]=255;}
            var src=BitmapSource.Create(128,96,96,96,PixelFormats.Bgra32,null,data,512);
            var e = new CaptureEditor(src,_=>{});
            string Pixel(int x,int y){e.Sample(new Point(x,y));return (string)e.hex.Content;}
            void Stroke(string tool,int x,int y,int right,int bottom){
                e.Choose(tool);e.Begin(new Point(x,y));e.Finish(new Point(right,bottom));
            }
            check(Pixel(12,8)=="#FF0000"&&Pixel(105,10)=="#000000","Editor samples source pixels");
            Stroke("Blur",40,10,100,80);
            check(Pixel(64,44)!="#000000"&&Pixel(20,22)=="#FF0000","Blur confined to selection");
            e.Undo();check(Pixel(64,44)=="#000000","Undo restores source");
            e.Redo();check(Pixel(64,44)!="#000000","Redo restores blur");
            e.Pick(lime);Stroke("Cover",10,20,30,50);e.SetZoom(2);
            check(Pixel(20,25)=="#BCFA72","Solid cover at source resolution");
            e.words.Text="Test";Stroke("Text",5,5,5,5);Stroke("Arrow",5,50,100,70);Stroke("Box",10,20,100,70);Stroke("Pen",0,80,126,80);
            var result=e.RenderRegion(0,0,128,96);
            check(result.PixelWidth==128 && result.PixelHeight==96 && Pixel(50,80)=="#BCFA72","Annotations flattened at original dimensions");
            e.saved=true;e.Close();
        }
    }
    async Task TestCaptureEditor(Action<bool,string> check)
    {
        await Task.Yield();
        CaptureEditor.Verify(check);
    }
}
