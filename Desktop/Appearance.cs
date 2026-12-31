global using static Manager.I18n;
namespace Manager;

public static class I18n {
    public static bool English {get; internal set;}
    public static string L(string chinese,string english)=>English?english:chinese;
    public static string Plan(string plan)=>!English?plan:plan.Replace("国内","China").Replace("海外","Global")
        .Replace("按量付费","Pay as you go").Replace("编程订阅","Coding plan").Replace("企业","Enterprise");
    // Catalog keys remain identical to the imported preset data.
    public static string Category(string key)=>English?key switch{
        "全部"=>"All","账号登录"=>"Sign-in","模型厂商"=>"Vendors","第三方平台"=>"Third party",
        "云服务商"=>"Cloud","本地"=>"Local",_=>key
    }:key;
}
public partial class Shell {
    int settingsTab;
    bool systemTheme,compactHeight;
    static bool WindowsDark(){
        try{return Microsoft.Win32.Registry.GetValue(
            @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
            "AppsUseLightTheme",1) is int value && value==0;}
        catch{return false;}
    }
    void SetTheme(int mode){
        if(!render)store!.ChangeLook(store.Look() with{SystemTheme=mode==2,Dark=mode==2?store.Look().Dark:mode==1});
        systemTheme=mode==2;
        Dark=systemTheme?WindowsDark():mode==1;
        Rebuild();
    }
    void SetLanguage(int index){
        if(English==(index==1))return;
        if(checking||request!=null||fixing||updating){Say(L("请等待当前操作完成","Wait for the current operation"));return;}
        if(!render)store!.ChangeLook(store.Look() with{English=index==1});
        English=index==1;
        updateNote=L("当前版本 ","Current version ")+Updates.Current+" · GitHub Releases";
        Toast.Visibility=Visibility.Collapsed;
        if(!render){DisposeTray();SetupTray();}
        Rebuild();
    }
    void DisposeTray(){
        if(tray==null)return;
        tray.Visible=false;
        tray.ContextMenuStrip?.Dispose();
        tray.Dispose();tray=null;
    }
    void About(){
        Put(Card(H(Square("Desktop",Blue,49).Space(r:15),V(T("Codex Manager",19,Ink,610),
            T($"v{Updates.Current}   ·   Windows x64   ·   {Preset.All.Length} "+L("条 AI 预设","AI presets"),13,Soft).Space(t:4)))));
        var box=V(T(L("键盘快捷键","Keyboard shortcuts"),16,Ink,600).Space(b:8));
        foreach(var (label,keys) in new[]{
            (L("按侧栏顺序切换页面","Switch pages in sidebar order"),"Ctrl + 1 … 9"),
            (L("快速查找","Quick actions"),"Ctrl + K"),
            (L("通知中心","Notifications"),"Ctrl + N"),
            (L("打开设置","Open settings"),"Ctrl + ,"),
            (L("刷新本机状态","Refresh local status"),"F5"),
            (L("关闭对话框","Dismiss dialog"),"Esc"),
            (L("关闭窗口","Close window"),"Ctrl + W")}){
            box.Children.Add(Pair(T(label),Chip(keys,Blue,false)).Space(t:7,b:7));
        }
        Put(Card(box));
        Put(Card(Pair(V(T(L("第三方许可","Third-party licenses"),15,Ink,600),
            T("CC Switch 4.0.61   ·   Fluent UI Icons",13,Soft).Space(t:5)),
            H(Btn("CC Switch",null,()=>License(true)).Space(r:8),Btn("Fluent UI Icons",null,()=>License(false))))));
    }
    void License(bool catalog){
        Modal(catalog?"CC Switch":"Fluent UI Icons");
        using var stream=catalog?typeof(Preset).Assembly.GetManifestResourceStream("Manager.license")!:
            typeof(Preset).Assembly.GetManifestResourceStream("Manager.iconslicense")!;
        using var reader=new StreamReader(stream);
        Form.Children.Add(T(reader.ReadToEnd(),13,Soft,400,true));
    }
}
