using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.IO;

sealed class Glass {
    public readonly string Name;
    public readonly Color Left,Mid,Right;
    public readonly bool Light;
    public static readonly Glass[] Themes={
        new Glass("极光蓝紫","#36C9FF","#7667FF","#F18BD3"),
        new Glass("冰川浅蓝","#51C5FA","#8E9CFF","#EEA5EA",true),
        new Glass("薄荷青绿","#40E5C7","#24AFC0","#4D94FF"),
        new Glass("暮色玫瑰","#F7A07C","#D95799","#A480FF"),
        new Glass("落日琥珀","#FFD86E","#F57F53","#EC5997"),
        new Glass("月光银灰","#BFDCED","#91A0BA","#D5CBF3",true)
    };
    Glass(string name,string left,string mid,string right,bool light=false) {
        Name=name; Left=Parse(left); Mid=Parse(mid); Right=Parse(right); Light=light;
    }
    static Color Parse(string s) { return (Color)ColorConverter.ConvertFromString(s); }
    static Color Mix(Color a,Color b,double f) {
        return Color.FromRgb((byte)(a.R+(b.R-a.R)*f),(byte)(a.G+(b.G-a.G)*f),(byte)(a.B+(b.B-a.B)*f));
    }
    public static Glass Custom(string hex) {
        Color c=Parse(hex);
        return new Glass("自定义",Mix(c,Parse("#55DFFF"),0.48).ToString(),hex,Mix(c,Parse("#FFAAD9"),0.45).ToString());
    }
    static Color Alpha(Color c,byte a) { c.A=a; return c; }
    static Brush Gradient(bool vertical,params Color[] stops) {
        var b=new LinearGradientBrush { StartPoint=new Point(0,0),EndPoint=vertical?new Point(0,1):new Point(1,0) };
        for(int i=0;i<stops.Length;i++) b.GradientStops.Add(new GradientStop(stops[i],i/(stops.Length-1.0)));
        b.Freeze(); return b;
    }
    public string Ink { get { return Light?"#14112D":"#FFFFFF"; } }
    static double Luminance(Color c) {
        return .2126*c.ScR+.7152*c.ScG+.0722*c.ScB;
    }
    public static Grid Row(Border bar) {
        var row=new Grid();
        var surface=new Border();
        surface.SizeChanged+=delegate { LayoutTint(surface,bar); };
        row.Children.Add(surface);
        row.Children.Add(bar);
        return row;
    }
    public static Border Surface(Border frame) { return (Border)((Grid)frame.Child).Children[0]; }
    static void Ramp(LinearGradientBrush brush,Color from,Color to,double start,double end) {
        for(int i=0;i<=12;i++) {
            double t=i/12.0,weight=t*t*(3-2*t);
            brush.GradientStops.Add(new GradientStop(Alpha(from,(byte)Math.Round(from.A+(to.A-from.A)*weight)),start+(end-start)*t));
        }
    }
    internal static void LayoutTint(Border surface,Border bar) {
        if(surface.Background==null || surface.ActualWidth<=0) return;
        if(bar.Visibility!=Visibility.Visible) { surface.OpacityMask=Brushes.Transparent; return; }
        double width=surface.ActualWidth;
        double center=width/2+((TranslateTransform)bar.RenderTransform).X;
        // The bar has 12 DIPs of padding on each side. Keep 8 solid next to the text.
        double half=bar.Width/2-4;
        double left=Math.Max(0,(center-half)/width),right=Math.Min(1,(center+half)/width);
        // Apply one fade to the composite so the contrast layer doesn't shorten the transition.
        double spare=width*(1-right)-RestBadge.BadgeWidth-RestBadge.EdgeGap;
        double fade=Math.Min(Math.Min(260,width*.26),Math.Max(56,spare))/width;
        var mask=new LinearGradientBrush { StartPoint=new Point(0,0),EndPoint=new Point(1,0) };
        Ramp(mask,Alpha(Colors.Black,0),Colors.Black,Math.Max(0,left-fade),left);
        Ramp(mask,Colors.Black,Alpha(Colors.Black,0),right,Math.Min(1,right+fade));
        surface.OpacityMask=mask;
    }
    Brush ContrastWash(Color ink) {
        double l=Luminance(ink);
        bool darkText=l<.179;
        Color baseColor=darkText?Colors.White:Colors.Black;
        double strength=darkText?Math.Min(1,l*6):Math.Min(1,.18/l);
        Color tone=Mix(baseColor,Mid,(darkText?.12:.25)*(1-strength));
        byte opacity=(byte)(205+50*strength);
        return Gradient(false,Alpha(Mix(tone,Left,.28*(1-strength)),opacity),
            Alpha(tone,opacity),Alpha(Mix(tone,Right,.24*(1-strength)),opacity));
    }
    public void Paint(Border bar,Border frame,string edge) {
        var layer=new DrawingGroup();
        var rect=new RectangleGeometry(new Rect(0,0,1,1));
        layer.Children.Add(new GeometryDrawing(Gradient(false,Alpha(Left,43),Alpha(Left,91),
            Alpha(Mid,66),Alpha(Right,81),Alpha(Right,36)),null,rect));
        layer.Children.Add(new GeometryDrawing(Gradient(true,Parse("#38FFFFFF"),Parse("#06FFFFFF"),
            Parse("#09162351"),Parse("#180F1C50")),null,rect));
        var glow=new RadialGradientBrush(Alpha(Left,97),Alpha(Left,0)) {
            Center=new Point(.29,0), GradientOrigin=new Point(.29,0), RadiusX=.19, RadiusY=1.2 };
        layer.Children.Add(new GeometryDrawing(glow,null,rect));
        var ink=((SolidColorBrush)((TextBlock)bar.FindName("Rate")).Foreground).Color;
        bool darkText=Luminance(ink)<.179;
        layer.Children.Add(new GeometryDrawing(ContrastWash(ink),null,rect));
        var surface=Surface(frame);
        var edgeShade=Alpha(Colors.Black,211);
        layer.OpacityMask=Gradient(true,edgeShade,Colors.Black,Colors.Black,Colors.Black,edgeShade);
        surface.Background=new DrawingBrush(layer);
        LayoutTint(surface,bar);
        frame.BorderBrush=edge==null?Gradient(false,Left,Mix(Left,Mid,.55),Mid,Right):new SolidColorBrush(Parse(edge));
        var orange=new SolidColorBrush(darkText?Parse("#943700"):Parse("#FFBF74"));
        ((System.Windows.Shapes.Path)bar.FindName("OfficialIcon")).Stroke=orange;
        ((TextBlock)bar.FindName("Official")).Foreground=orange;
        ((System.Windows.Shapes.Path)bar.FindName("PersonalIcon")).Stroke=
            ((System.Windows.Shapes.Path)bar.FindName("QuotaArc")).Stroke=
            ((System.Windows.Shapes.Path)bar.FindName("Bolt")).Fill=new SolidColorBrush(
            darkText?Mix(Mid,Parse("#250770"),.75):Mix(Right,Colors.White,.65));
    }
    public void Capsule(Border chip) {
        chip.CornerRadius=new CornerRadius(14);
        chip.BorderThickness=new Thickness(1);
        chip.BorderBrush=Gradient(true,Alpha(Left,68),Alpha(Mid,42),Alpha(Right,56));
        Color baseColor=Light?Parse("#FFFFFF"):Parse("#10142F");
        Color tone=Mix(baseColor,Mid,Light?.21:.26);
        chip.Background=Gradient(true,Alpha(Mix(tone,Colors.White,.14),238),Alpha(tone,223),
                Alpha(Mix(tone,Left,.12),230),Alpha(Mix(tone,Colors.White,.07),225));
    }
    public static void Preview(Func<Border> pill) {
        var rows=new StackPanel();
        foreach(var g in Themes) {
            var bar=pill();
            var frame=new Border { Width=800, Height=32 };
            var row=Row(bar);
            var badge=new Border { Width=RestBadge.BadgeWidth,Height=28,HorizontalAlignment=HorizontalAlignment.Right,Margin=new Thickness(0,0,RestBadge.EdgeGap,0) };
            var left=g==Themes[4]?0:g==Themes[3]?90:2538;
            badge.Child=new TextBlock { Text=left==0?"☕ 休息一下":left==90?"☕ 01:30":"☕ 42:18",Foreground=left<=RestBadge.WarningSeconds?Brushes.Black:new SolidColorBrush(Parse(g.Ink)),
                VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center,FontWeight=FontWeights.SemiBold };
            row.Children.Add(badge); frame.Child=row;
            ColorSettings.Apply(bar,frame,g.Ink,ColorSettings.Blue);
            Monitor.PaintQuota(bar,53);
            bar.HorizontalAlignment=HorizontalAlignment.Center;
            new Toolbar { Selected=Toolbar.Items.All, Personal="01/03 09:43", Official=g==Themes[1]?"明日 08:00前":"" }.Layout(bar,800,1,null,true);
            g.Paint(bar,frame,null); RestBadge.StyleBadge(badge,(TextBlock)badge.Child,g,left);
            frame.Measure(new Size(800,32)); frame.Arrange(new Rect(0,0,800,32));
            frame.UpdateLayout();
            LayoutTint(Surface(frame),bar);
            VerifyContrast(Surface(frame),bar,Parse(g.Ink));
            rows.Children.Add(new Border { Child=frame, Background=g==Themes[0] || g.Light?Brushes.White:new SolidColorBrush(Parse("#141620")),Padding=new Thickness(0,10,0,10) });
        }
        int height=52*Themes.Length;
        rows.Measure(new Size(800,height)); rows.Arrange(new Rect(0,0,800,height)); rows.UpdateLayout();
        var bmp=new RenderTargetBitmap(1600,height*2,192,192,PixelFormats.Pbgra32);
        bmp.Render(rows);
        var png=new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(bmp));
        using(var f=File.Create("glass-preview.png")) png.Save(f);
    }
    static void VerifyContrast(Border surface,Border bar,Color ink) {
        int width=(int)surface.ActualWidth,height=(int)surface.ActualHeight;
        int left=(int)Math.Ceiling((width-bar.Width)/2+12);
        foreach(var backdrop in new[]{Brushes.Transparent,Brushes.White,Brushes.Black}) {
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()) {
                var bounds=new Rect(0,0,width,height);
                dc.DrawRectangle(backdrop,null,bounds);
                dc.PushOpacityMask(surface.OpacityMask);
                dc.DrawRectangle(surface.Background,null,bounds);
                dc.Pop();
            }
            var bmp=new RenderTargetBitmap(width,height,96,96,PixelFormats.Pbgra32);
            bmp.Render(visual);
            var pixels=new byte[width*height*4];
            bmp.CopyPixels(pixels,width*4,0);
            if(backdrop==Brushes.Transparent) {
                int row=height/2*width*4+3;
                if(pixels[row]!=0 || pixels[row+4*(width-1)]!=0) throw new Exception("Opaque title edge");
                for(int x=1;x<left;x++) {
                    int l=row+4*x,r=row+4*(width-1-x);
                    if(Math.Abs(pixels[l]-pixels[l-4])>6 || Math.Abs(pixels[r]-pixels[r+4])>6)
                        throw new Exception("Abrupt title fade");
                }
                continue;
            }
            double a=Luminance(ink)+.05;
            for(int y=6;y<height-6;y++) for(int x=left;x<width-left;x++) {
                int i=(width*y+x)*4;
                double b=Luminance(Color.FromRgb(pixels[i+2],pixels[i+1],pixels[i]))+.05;
                if(Math.Max(a,b)/Math.Min(a,b)<7) throw new Exception("Low title contrast");
            }
        }
    }
}
