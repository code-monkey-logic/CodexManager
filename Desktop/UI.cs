using Button=System.Windows.Controls.Button;
using TextBlock=System.Windows.Controls.TextBlock;
using TextBox=System.Windows.Controls.TextBox;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Automation;
namespace Manager;

public static class UI
{
    public static bool Dark;
    public static string Ink => Dark?"#F5F7FF":"#17181C";
    public static string Soft => Dark?"#A7B1C5":"#565C68";
    public static string Muted => Dark?"#939EB2":"#686E7A";
    public static string White => Dark?"#1B2535":"#FFFFFF";
    public static string Line => Dark?"#303E52":"#E4E5EA";
    public static string Back => Dark?"#101722":"#F3F3F7";
    public static string Tint => Dark?"#293A56":"#E4EEFF";
    public static string Blue => Dark?"#57AAFF":"#0969DA";
    public static string Green => Dark?"#47D693":"#0E906B";
    public static string Orange => Dark?"#FFBF63":"#C5660D";
    public static string Red => Dark?"#FF807B":"#DD383C";
    public static string Purple => Dark?"#BA98FF":"#8658EC";
    static readonly System.Collections.Concurrent.ConcurrentDictionary<string,SolidColorBrush> palette=new();
    public static Brush B(string c)=>palette.GetOrAdd(c,static key=>{
        var brush=new SolidColorBrush((Color)ColorConverter.ConvertFromString(key));
        brush.Freeze();return brush;
    });
    internal static BitmapImage Asset(string file){
        var image=new BitmapImage();
        image.BeginInit();image.CacheOption=BitmapCacheOption.OnLoad;
        image.UriSource=new Uri("pack://application:,,,/Assets/"+file);
        image.EndInit();image.Freeze();return image;
    }
    public static LinearGradientBrush Grad(string c,string d,double a=90) => new(((SolidColorBrush)B(c)).Color,((SolidColorBrush)B(d)).Color,a);
    public static T Space<T>(this T e,double l=0,double t=0,double r=0,double b=0) where T:FrameworkElement {e.Margin=new(l,t,r,b);return e;}
    public static T Mid<T>(this T e) where T:FrameworkElement {e.VerticalAlignment=VerticalAlignment.Center;return e;}
    public static T Shadow<T>(this T e,double length=2,double blur=9,double opacity=.070) where T:FrameworkElement {
        e.Effect=new DropShadowEffect{Color=Color.FromRgb(30,50,85),ShadowDepth=length,BlurRadius=blur,Direction=270,Opacity=opacity};return e;
    }
    public static TextBlock T(string s,double size=14,string? color=null,int weight=400,bool wrap=false) => new TextBlock{
        Text=s,FontSize=TypeSettings.Points(size,TypeSettings.Scale),Foreground=B(color??Ink),
        FontWeight=FontWeight.FromOpenTypeWeight(TypeSettings.Scale==0?weight:weight switch{>=650=>700,>=550=>600,>=500=>500,_=>400}),
        VerticalAlignment=VerticalAlignment.Center,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,TextTrimming=TextTrimming.CharacterEllipsis};
    static readonly Lazy<Dictionary<string,Geometry>> icons=new(()=>{
        using var stream=typeof(UI).Assembly.GetManifestResourceStream("Manager.symbols")!;
        using var reader=new StreamReader(stream);
        var result=new Dictionary<string,Geometry>();
        while(reader.ReadLine() is string line){
            int split=line.IndexOf('|');
            if(split<1)continue;
            var geometry=Geometry.Parse(line[(split+1)..]);geometry.Freeze();
            result.Add(line[..split],geometry);
        }
        return result;
    });
    public static FrameworkElement I(string glyph,double size=20,string? color=null,bool filled=false) {
        var g=icons.Value[glyph+(filled?"Filled":"Regular")];
        var rect=g.Bounds;
        var panel=new Canvas{Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center,HorizontalAlignment=HorizontalAlignment.Center};
        var shape=new System.Windows.Shapes.Path{Data=g,Fill=B(color??Ink),SnapsToDevicePixels=false};
        double scale=size/24;
        shape.RenderTransform=new MatrixTransform(scale,0,0,scale,(size-rect.Width*scale)/2-rect.X*scale,(size-rect.Height*scale)/2-rect.Y*scale);
        panel.Children.Add(shape);return panel;
    }
    public static StackPanel V(params UIElement[] children) {var s=new StackPanel();foreach(var c in children)s.Children.Add(c);return s;}
    public static StackPanel H(params UIElement[] children) {var s=V(children);s.Orientation=Orientation.Horizontal;return s.Mid();}
    public static DockPanel Pair(UIElement left,UIElement right){
        DockPanel.SetDock(right,Dock.Right);var d=new DockPanel();d.Children.Add(right);d.Children.Add(left);return d.Mid();
    }
    public static Border Box(UIElement? e,string bg,double r=12,double pad=0,string? edge=null)=>new(){
        Background=B(bg),CornerRadius=new(r),Padding=new(pad),Child=e,BorderBrush=B(edge??"Transparent"),BorderThickness=new(edge==null?0:1)};
    public static LinearGradientBrush Glass()=>Dark?Grad("#F5253349","#DB192536",65):Grad("#FCFFFFFF","#CFFFFFFF",65);
    public static Border Card(UIElement e,double pad=22){
        var card=Box(e,White,22,pad,Dark?"#304F7BA7":"#FAFFFFFF");
        card.Background=Glass();return card;
    }
    public static Border Rule()=>new(){Background=B(Line),Height=1};
    public static Border Led(string c,double d=8)=>new Border{Background=B(c),Width=d,Height=d,CornerRadius=new(d)}.Mid();
    public static Button Hit(UIElement content,Action onClick,string bg="Transparent",double radius=9,double height=34,double pad=12,string? edge=null,string? tip=null){
        var btn=new Button{Content=content,Padding=new(pad,0,pad,0),Tag=new CornerRadius(radius),Background=B(bg),BorderBrush=B(edge??"Transparent"),BorderThickness=new(edge==null?0:1),ToolTip=tip};
        if(height>0)btn.Height=height;
        if(bg==White)btn.Background=Glass();
        if(height>=30&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast){
            var scale=new ScaleTransform();btn.RenderTransformOrigin=new(.5,.5);btn.RenderTransform=scale;
            void Press(double to,int ms){
                var anim=new System.Windows.Media.Animation.DoubleAnimation(to,TimeSpan.FromMilliseconds(ms));
                scale.BeginAnimation(ScaleTransform.ScaleXProperty,anim);scale.BeginAnimation(ScaleTransform.ScaleYProperty,anim);
            }
            btn.PreviewMouseLeftButtonDown+=(_,_)=>Press(.966,72);
            btn.LostMouseCapture+=(_,_)=>Press(1,145);
            btn.PreviewMouseLeftButtonUp+=(_,_)=>Press(1,145);
        }
        if(tip!=null)AutomationProperties.SetName(btn,tip);
        btn.Click+=(_,_)=>onClick();return btn;
    }
    public static Button Btn(string label,string? glyph,Action click,bool primary=false,bool plain=false,double height=35,string? color=null){
        var c=primary?"#FFFFFF":color??(plain?Blue:Ink);
        var h=H();
        if(glyph!=null)h.Children.Add(I(glyph,17,c,glyph=="Play").Space(r:label==""?0:6));
        if(label.Length>0)h.Children.Add(T(label,13.5,c,450));
        var btn=Hit(h,click,primary?"#087BFA":plain?"Transparent":White,height/2,height,plain?4:13,plain||primary?null:Line,label);
        if(primary)btn.Background=Grad("#2188FF","#0062DE",75);
        
        return btn;
    }
    public static Button Glyph(string g,Action click,string tip,bool plain=true){
        var b=Hit(I(g,18,plain?Soft:Ink),click,plain?"Transparent":White,18,35,0,plain?null:Line,tip);b.Width=35;return b;
    }
    public static Border Square(string ico,string col,double size=40) {
        var box=Box(I(ico,size*.59,"#FFFFFF"),col,size*.31);
        box.Background=Grad(col,col==Blue?"#0060DF":col==Green?"#079766":col==Purple?"#6E49D9":col==Orange?"#E77916":col,63);
        box.Width=box.Height=size;return box.Mid();
    }
    public static Border Chip(string text,string col,bool dot=true) {
        var h=H(); if(dot)h.Children.Add(Led(col,6).Space(r:6));h.Children.Add(T(text,12.5,col,500));
        var box=Box(h,(Dark?"#26":"#14")+col[1..],12);box.Padding=new(10,4,10,4);return box.Mid();
    }
    public static Border Seg(string[] names,int selected,Action<int> change,double width=66){
        var h=H();
        for(int i=0;i<names.Length;i++){
            int n=i;bool sel=i==selected;
            var label=T(names[i],12.5,sel?Ink:Soft,sel?550:400);
            label.Measure(new Size(double.PositiveInfinity,40));
            if(label.DesiredSize.Width>width-6)label.FontSize=Math.Max(11.5,label.FontSize*(width-6)/label.DesiredSize.Width);
            var btn=Hit(label,()=>change(n),sel?(Dark?"#484D58":White):"Transparent",13,27,0,null,names[i]);
            btn.Width=width;h.Children.Add(btn);
        }
        return Box(h,Dark?"#191C23":"#ECECF1",16,3).Mid();
    }
    public static Button Toggle(bool value,Action click,string title) {
        var d=Led("#FFFFFF",22).Shadow(1,3,.2); d.HorizontalAlignment=value?HorizontalAlignment.Right:HorizontalAlignment.Left;
        var b=Hit(d,click,value?"#34C759":(Dark?"#515869":"#D5D8E0"),15,26,2,null,title);
        b.Width=46;b.HorizontalContentAlignment=HorizontalAlignment.Stretch;return b.Mid();
    }
    public static TextBox Field(string text)=>new(){Text=text,Foreground=B(Ink),Background=B(Back),BorderBrush=B(Line),CaretBrush=B(Blue),Height=39};
    public static FrameworkElement Logo(string id,string path="",double dim=36){
        if(File.Exists(path)&&id!="codex")try{
            using var icon=System.Drawing.Icon.ExtractAssociatedIcon(path);
            if(icon!=null)return new System.Windows.Controls.Image{Source=System.Windows.Interop.Imaging.CreateBitmapSourceFromHIcon(icon.Handle,Int32Rect.Empty,BitmapSizeOptions.FromEmptyOptions()),Width=dim,Height=dim}.Mid();
        }catch{}
        var canvas=new Canvas{Width=40,Height=40};
        void Shape(string path,string color){canvas.Children.Add(new System.Windows.Shapes.Path{Data=Geometry.Parse(path),Fill=B(color)});}
        void Circle(double rad,string col){var c=new Ellipse{Width=rad*2,Height=rad*2,Fill=B(col)}; Canvas.SetTop(c,20-rad);Canvas.SetLeft(c,20-rad);canvas.Children.Add(c);}
        if(id=="chrome"){
            Circle(19,"#F5BC13");Shape("M3.55 10 A19 19 0 0 1 37 11.5 L20 11.5 L16 27Z","#EE4535");
            Shape("M3.55 10 L13 24 L26 25 L18 38.9 A19 19 0 0 1 3.55 10","#20A669");Circle(9.4,"#FFFFFF");Circle(7.4,"#2781F4");
        } else if(id=="vscode"){
            Shape("M2 11 L8 6 L36 27 L36 35 L28 39 L2 14Z","#0877C3");
            Shape("M2 28 L28 2 L37 6 L37 13 L8 34 L2 30Z","#159FE8");
            Shape("M27 2 L37 6 V35 L27 39 Z","#32B2F3");
        } else if(id=="claude"){
            canvas.Children.Add(Box(null,"#D87754",11));var bg=(Border)canvas.Children[0];bg.Height=bg.Width=40;
            for(int a=0;a<12;a++){var line=new System.Windows.Shapes.Path{Data=Geometry.Parse("M18 20L18.6 5L21.4 5L22 20Z"),Fill=B("#FFFFFF"),RenderTransform=new RotateTransform(a*30+9,20,20)};canvas.Children.Add(line);}
        } else if(id=="codex"){
            var baseBox=Box(null,"White",11);baseBox.Width=baseBox.Height=40;baseBox.Background=Grad("#47BBFF","#154FED",67);canvas.Children.Add(baseBox);
            Shape("M10 29 C1 24 4 14 10 13 C12 3 27 3 30 13 C39 14 39 28 30 30 Q20 34 10 29Z","#FFFFFF");
            Shape("M12 16 L14 14 L20 20 L14 26 L12 24 L16 20 Z M21 23 H28 V26 H21 Z","#137AF5");
        } else return Square("Window",Blue,dim);
        return new Viewbox{Width=dim,Height=dim,Child=canvas}.Mid();
    }
}
