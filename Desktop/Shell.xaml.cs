using Forms=System.Windows.Forms;
using System.Windows.Threading;
using System.Windows.Media.Animation;
using System.Windows.Automation;
namespace Manager;

public partial class Shell : Window {
    Dashboard vm=new();
    Store? store;
    Scan? scan;
    int page,span,filter,toastId,revision;
    bool quitting,busy,checking,render,loaded,small;
    string? output;
    Forms.NotifyIcon? tray;
    Watcher? watcher;
    DateTime due,lastRecovery;
    readonly string[] symbols=["Grid","Apps","Globe","Pulse","ShieldCheckmark","Stethoscope","DocumentText","Settings","Globe"];
    public Shell(string[] args){
        InitializeComponent();DataContext=vm;
        render=args.Contains("--render");
        if(render){
            WindowStartupLocation=WindowStartupLocation.Manual;Left=-19000;Top=-19000;ShowInTaskbar=false;ShowActivated=false;
            output=args[Array.IndexOf(args,"--render")+1];
        } else {
            var rect=SystemParameters.WorkArea;
            Width=Math.Min(Width,rect.Width-18);Height=Math.Min(Height,rect.Height-16);
            MinWidth=Math.Min(920,rect.Width);MinHeight=Math.Min(615,rect.Height);
        }
        Loaded+=async (_,_)=>{
            Dark=args.Contains("--dark")||!render&&File.Exists(Path.Combine(Store.Home,"dark.flag"));
            if(render)vm.Preview();
            else try{InitLocal();}catch(Exception ex){MessageBox.Show("无法读取本机配置 · "+ex.Message);Quit();return;}
            loaded=true;Rebuild();
            if(render){await RenderSet(args.Contains("--inspect"));return;}
            SetupTray();
            watcher=new Watcher(()=>Dispatcher.InvokeAsync(Tick).Task.Unwrap());await watcher.StartAsync(default);
            await Refresh(false);if(!File.Exists(store!.PathName("settings.json")))Wizard();
        };
        SizeChanged+=(_,_)=>{Dialog.MaxHeight=Math.Max(350,ActualHeight-54);if(loaded&&small!=(ActualWidth<1030))Rebuild();};
        PreviewKeyDown+=(_,a)=>{
            if(a.Key==Key.Escape)HideForm();
            if(Overlay.Visibility!=Visibility.Visible&&a.Key==Key.F5)_=Refresh(true);
            if(a.Key==Key.W&&Keyboard.Modifiers==ModifierKeys.Control)Close();
        };
        Closing+=(_,a)=>{
            if(!render&&!quitting&&vm.C.Tray&&tray!=null){a.Cancel=true;Hide();tray.ShowBalloonTip(1500,"Codex Manager","已收至托盘。右键托盘图标可退出。",Forms.ToolTipIcon.Info);}
        };
        Closed+=(_,_)=>{request?.Cancel();watcher?.Dispose();tray?.Dispose();};
    }
    void InitLocal(){
        store??=new();var cfg=store.Read();var samples=store.Samples(cfg.Selected());var feed=store.Entries();
        vm=new(){C=cfg,Data=samples,Feed=feed};DataContext=vm;scan=null;due=DateTime.MinValue;
    }
    void Flag(string name,bool on){
        Directory.CreateDirectory(Store.Home);var path=Path.Combine(Store.Home,name+".flag");if(on)File.WriteAllText(path,"1");else if(File.Exists(path))File.Delete(path);
    }
    void SetupTray(){
        tray=new Forms.NotifyIcon{Text="Codex Manager",Visible=true,Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application};
        var menu=new Forms.ContextMenuStrip();
        menu.Items.Add("打开总览",null,(_,_)=>Restore(0));
        menu.Items.Add("启动 Codex",null,(_,_)=>{Restore(0);StartTarget(vm.C.Apps.First(a=>a.Id=="codex"));});
        menu.Items.Add("连接诊断",null,(_,_)=>Restore(5));
        menu.Items.Add("AI 服务",null,(_,_)=>Restore(8));
        menu.Items.Add("设置",null,(_,_)=>Restore(7));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出管理器",null,(_,_)=>Quit());
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(_,_)=>Restore(0);
    }
    internal void Reveal(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
    void Restore(int p){Show();WindowState=WindowState.Normal;Activate();Go(p);}
    void Quit(){quitting=true;Close();}
    void DragTitle(object s, MouseButtonEventArgs e){
        if(e.ChangedButton!=MouseButton.Left||e.ButtonState!=MouseButtonState.Pressed)return;
        if(e.ClickCount==2)Maximize();else if(WindowState==WindowState.Normal)DragMove();
    }
    void Maximize(){
        if(WindowState==WindowState.Maximized){WindowState=WindowState.Normal;return;}
        var work=SystemParameters.WorkArea;MaxHeight=work.Height;MaxWidth=work.Width;WindowState=WindowState.Maximized;
    }
    void DismissOverlay(object s,MouseButtonEventArgs e){if(e.OriginalSource==Overlay)HideForm();}
    void Rebuild(){
        small=ActualWidth<1030; RailWidth.Width=new(small?185:212);
        Pane.Margin=new(small?19:30,0,small?19:30,0);
        CanvasBg.Background=B(Back);CanvasBg.BorderBrush=B(Dark?"#404550":"#CCD1DA");
        Rail.Background=Dark?Grad("#242C39","#1B1D25"):Grad("#E6EEFA","#F0F1F6",72);
        Rail.BorderBrush=B(Dark?"#343A45":"#DCE1EB");PageTitle.Foreground=B(Ink);
        Lights.Children.Clear();Brand.Children.Clear();
        foreach(var (col,tip,action,sign) in new (string,string,Action,string)[]{("#FF605B","关闭",Close,"×"),("#FFBD44","最小化",()=>WindowState=WindowState.Minimized,"−"),("#28C940","缩放",Maximize,"+")}){
            var txt=T(sign,10,"#70312D",700);txt.Opacity=0;var dot=Hit(txt,action,col,7,13,0,null,tip);dot.Width=13;
            dot.MouseEnter+=(_,_)=>txt.Opacity=1;dot.MouseLeave+=(_,_)=>txt.Opacity=0;Lights.Children.Add(dot.Space(r:8));
        }
        Brand.Children.Add(new Image{Source=new BitmapImage(new Uri("pack://application:,,,/Assets/Brand.png")),Width=small?32:38,Height=small?32:38}.Space(r:9).Shadow());
        Brand.Children.Add(T("Codex Manager",small?14:17,Ink,650));
        Draw();
    }
    void Go(int p){
        HideForm();page=p;Scroller.ScrollToHome();Draw();
        if(!render)Body.BeginAnimation(OpacityProperty,new DoubleAnimation(.5,1,TimeSpan.FromMilliseconds(135)));
    }
    Button Nav(int n){
        bool on=n==page;string c=on?"#FFFFFF":Ink;
        var b=Hit(H(I(symbols[n],20,on?c:Blue,on).Space(r:12),T(Dashboard.Pages[n],14.5,c,on?500:400)),
            ()=>Go(n),on?"#0A7FFF":"Transparent",10,36,13,null,Dashboard.Pages[n]);
        b.HorizontalContentAlignment=HorizontalAlignment.Left;
        if(on){b.Background=Grad("#258BFF","#0876F6");}
        return b.Space(b:2);
    }
    void Draw(){
        vm.Title=Dashboard.Pages[page];MenuPanel.Children.Clear();RailBottom.Children.Clear();Body.Children.Clear();Actions.Children.Clear();
        for(int i=0;i<7;i++){
            if(i==0||i==3)MenuPanel.Children.Add(T(i==0?"管理":"工具",12,Muted,500).Space(13,i==0?4:16,0,9));
            MenuPanel.Children.Add(Nav(i));
        }
        MenuPanel.Children.Add(Nav(8));
        RailBottom.Children.Add(Nav(7));RailBottom.Children.Add(Rule().Space(9,7,9,11));
        RailBottom.Children.Add(Pair(T("版本  "+Updates.Current,12.5,Soft),Glyph(Dark?"WeatherSunny":"WeatherMoon",Theme,"切换外观")).Space(13,0,3));
        Mode.Content=Hit(H(I(vm.Demo?"Eye":"Desktop",15,Soft).Space(r:5),T(vm.Demo?"示例预览":"本机模式",12,Soft,500)),()=>Go(7),Dark?"#2E3440":"#E9EDF3",12,25,9,null,"本机设置");
        Actions.Children.Add(Glyph("ArrowClockwise",()=>_=Refresh(true),"刷新状态  F5",false).Space(r:10));
        switch(page){
            case 0:Actions.Children.Add(Btn("一键初始化",null,Wizard));break;
            case 1:Actions.Children.Add(Btn("添加应用","Add",()=>EditApp(null),page==1));break;
            case 2:Actions.Children.Add(Btn("新建代理","Add",()=>EditProxy(null),true));break;
            case 3:Actions.Children.Add(Btn("立即测速","Flash",()=>_=TestNow(),true));break;
            case 4:Actions.Children.Add(Btn("检查规则","ShieldCheckmark",()=>_=Refresh(true)));break;
            case 5:Actions.Children.Add(Btn("导出报告","ArrowDownload",ExportReport));break;
            case 6:Actions.Children.Add(Btn("导出日志","ArrowDownload",ExportLog));break;
            case 8:Actions.Children.Add(Btn("添加配置","Add",()=>EditProvider(),true));break;
            case 7:Actions.Children.Add(Btn("退出管理器",null,Quit));break;
        }
        switch(page){case 0:Overview();break;case 1:Applications();break;case 2:Profiles();break;case 3:Monitor();break;case 4:Protection();break;case 5:Diagnostics();break;case 6:Logs();break;case 7:Settings();break;case 8:Providers();break;}
    }
    void Theme(){Dark=!Dark;if(!render)Flag("dark",Dark);Rebuild();}
    async void Say(string message){
        int id=++toastId;Notice.Text=message;Toast.Visibility=Visibility.Visible;
        await Task.Delay(3100);if(id==toastId)Toast.Visibility=Visibility.Collapsed;
    }
    void Record(string message,bool warn=false){
        var e=new Entry(DateTime.Now,message,warn);vm.Feed.Insert(0,e);if(vm.Feed.Count>200)vm.Feed.RemoveAt(200);if(!vm.Demo)store!.Add(e);
    }
    void Save(string text){
        revision++;ResetReport();outages=failedTests=0;if(!vm.Demo)store!.Save(vm.C);Record(text);HideForm();Draw();Say(text);
    }
    void Modal(string title){
        Rail.IsHitTestVisible=Pane.IsHitTestVisible=false;Keyboard.ClearFocus();KeyboardNavigation.SetTabNavigation(Overlay,KeyboardNavigationMode.Cycle);Dispatcher.BeginInvoke(()=>Overlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));Form.Children.Clear();Dialog.Background=B(White);Overlay.Visibility=Visibility.Visible;
        Form.Children.Add(Pair(T(title,21,Ink,650),Glyph("Dismiss",HideForm,"关闭")).Space(b:16));
    }
    void HideForm(){Form.Children.Clear();Rail.IsHitTestVisible=Pane.IsHitTestVisible=true;Overlay.Visibility=Visibility.Collapsed;}
    void Footer(string label,Action click,UIElement? left=null){
        var h=H(Btn("取消",null,HideForm).Space(r:10),Btn(label,null,click,true));
        Form.Children.Add(Pair(left??T(""),h).Space(t:22));
    }
}
