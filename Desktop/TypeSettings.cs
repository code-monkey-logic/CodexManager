namespace Manager;

internal static class TypeSettings {
    internal const string SystemFace="Segoe UI, Microsoft YaHei UI";
    internal const string DefaultFace="Auto";
    internal static readonly string[] Choices=["PingFang SC","Noto Sans SC","MiSans","Microsoft YaHei UI","DengXian"];
    static readonly Lazy<HashSet<string>> Installed=new(()=>Fonts.SystemFontFamilies.Select(x=>x.Source).ToHashSet(StringComparer.OrdinalIgnoreCase));
    internal static bool Available(string face)=>Installed.Value.Contains(face);
    internal static string Resolve(string? name,Func<string,bool> exists){
        if(name!=null&&Choices.Contains(name)&&exists(name))return name;
        return Choices.FirstOrDefault(exists)??"Microsoft YaHei UI";
    }
    internal static string FamilyFor(string? name){
        string face=Resolve(name,Available);
        return face=="Microsoft YaHei UI"?SystemFace:"Segoe UI, "+face+", Microsoft YaHei UI";
    }
    internal static string Face=DefaultFace;
    internal static int Scale=1;
    internal static void Set(string? face,int size){
        Face=Choices.Contains(face)?face!:DefaultFace;
        Scale=size is >=0 and <=2?size:1;
    }
    internal static double Points(double size,int scale){
        if(scale==0||size<11)return size;
        if(size>=24)return size+(scale==1?2:4);
        if(size>=16)return size+(scale==1?1:2);
        return size+(scale==1?.8:1.8);
    }
    internal static string ScaleName(int size)=>size switch{0=>L("紧凑","Compact"),2=>L("大号","Large"),_=>L("标准","Standard")};
    internal static string Summary()=>Resolve(Face,Available)+"  ·  "+ScaleName(Scale);
}
public partial class Shell {
    void FontDialog(){
        Modal(L("字体与字号","Text style"));
        var choices=new[]{TypeSettings.DefaultFace}.Concat(TypeSettings.Choices.Where(TypeSettings.Available)).ToList();
        var which=Math.Max(0,choices.IndexOf(TypeSettings.Face));
        var size=TypeSettings.Scale;
        var preview=V();var options=V();var sizes=new ContentControl();
        var heading=T("",12,Soft,500);
        void Update(){
            var face=choices[which];
            preview.Children.Clear();options.Children.Clear();
            preview.Children.Add(T(L("控制中心","Control Center"),25,Ink,700));
            preview.Children.Add(T(L("代理已连接","Proxy connected")+"   ·   86 ms",15,Ink,500).Space(t:7));
            preview.Children.Add(T(L("最近一次检测","Last checked")+"   09:41    ·    Codex Manager",13,Soft).Space(t:5));
            var baseSizes=new double[]{25,15,13};
            preview.SetValue(TextBlock.FontFamilyProperty,new FontFamily(TypeSettings.FamilyFor(face)));
            for(int k=0;k<3;k++)((TextBlock)preview.Children[k]).FontSize=TypeSettings.Points(baseSizes[k],size);
            heading.Text=L("中文字体","Chinese font")+"   ·   "+TypeSettings.Resolve(face,TypeSettings.Available);
            for(int k=0;k<choices.Count;k++){
                int index=k;string name=choices[k];
                var title=name switch{
                    TypeSettings.DefaultFace=>L("自动选择","Automatic"),
                    "Microsoft YaHei UI"=>L("微软雅黑 UI","Microsoft YaHei UI"),
                    "PingFang SC"=>L("苹方 SC","PingFang SC"),
                    "DengXian"=>L("等线","DengXian"),_=>name};
                var label=T(title,14,which==k?Blue:Ink,which==k?600:400);
                var sample=T(L("网络连接","连接 Aa"),14,Soft);
                sample.FontFamily=new FontFamily(TypeSettings.FamilyFor(name));
                var row=Pair(label,H(sample.Space(r:14),I("CheckmarkCircle",17,k==which?Blue:Line)));
                var b=Hit(row,()=>{which=index;Update();},k==which?Tint:"Transparent",9,36,11,null,title);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                options.Children.Add(b.Space(b:2));
            }
            sizes.Content=Seg([TypeSettings.ScaleName(0),TypeSettings.ScaleName(1),TypeSettings.ScaleName(2)],size,k=>{size=k;Update();},80);
        }
        Update();
        Form.Children.Add(Box(preview,Back,14,16,Line));
        Form.Children.Add(Pair(T(L("文字大小","Text size"),14.5,Ink,550),sizes).Space(t:15,b:15));
        Form.Children.Add(heading.Space(b:6));Form.Children.Add(options);
        Form.Children.Add(T(L("使用本机字体，缺失时自动回退。数字和英文使用 Segoe UI。","Uses available local fonts with automatic fallback. Latin text and numbers use Segoe UI."),12.5,Soft,400,true).Space(t:9));
        Footer(L("应用","Apply"),()=>{
            if(!render)store!.ChangeLook(store.Look() with{Face=choices[which],TextScale=size});
            TypeSettings.Set(choices[which],size);HideForm();Rebuild();
            Say(L("已更新字体与字号","Text style updated"));
        },Btn(L("恢复 3.0 字体","Use 3.0 style"),null,()=>{which=Math.Max(0,choices.IndexOf("Microsoft YaHei UI"));size=0;Update();},plain:true));
    }
}
