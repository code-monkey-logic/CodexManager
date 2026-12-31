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
    readonly string[] symbols=["Grid","Apps","Globe","Pulse","ShieldCheckmark","Stethoscope","DocumentText","Settings","Globe","Alert"];
    public Shell(string[] args){
        InitializeComponent();DataContext=vm;
        render=args.Contains("--render");
        bool hidden=LoginLaunch.StartHidden(args,File.Exists(Path.Combine(Store.Home,"settings.json")));
        if(hidden){ShowInTaskbar=false;ShowActivated=false;Opacity=0;}
        if(render){
            WindowStartupLocation=WindowStartupLocation.Manual;Left=-19000;Top=-19000;ShowInTaskbar=false;ShowActivated=false;
            output=args[Array.IndexOf(args,"--render")+1];
        } else {
            var rect=SystemParameters.WorkArea;
            Width=Math.Min(Width,rect.Width-18);Height=Math.Min(Height,rect.Height-16);
            MinWidth=Math.Min(920,rect.Width);MinHeight=Math.Min(615,rect.Height);
        }
        Loaded+=async (_,_)=>{
            systemTheme=!render&&File.Exists(Path.Combine(Store.Home,"system-theme.flag"));
            Dark=systemTheme?WindowsDark():args.Contains("--dark")||!render&&File.Exists(Path.Combine(Store.Home,"dark.flag"));
            if(render)vm.Preview();
            else try{
                try{InitLocal();}
                catch(Exception e) when(e is System.Text.Json.JsonException or InvalidDataException){
                    if(!string.IsNullOrEmpty(Updates.ReadyEvent)||!RecoverStartup())throw;
                }
                if(store!.Copies().Count==0)store.Backup();
            }catch(Exception ex){if(string.IsNullOrEmpty(Updates.ReadyEvent))MessageBox.Show(L("无法读取本机配置 · ","Cannot read local settings · ")+ex.Message);Quit();return;}
            loaded=true;Rebuild();
            if(render){await RenderSet(args.Contains("--inspect"));return;}
            SetupTray();WatchLive();
            if(hidden){Hide();ShowInTaskbar=true;Opacity=1;}
            watcher=new Watcher(()=>Dispatcher.InvokeAsync(Tick).Task.Unwrap());_=watcher.Run();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
            bool upgraded=!string.IsNullOrEmpty(Updates.ReadyEvent);
            Updates.Ready();
            if(upgraded)Publish(7,L("已更新至 ","Updated to ")+Updates.Current+L(" · 已载入本机配置。"," · Local settings loaded."));
            await Refresh(false);if(!File.Exists(store!.PathName("settings.json")))Wizard();
        };
        SizeChanged+=(_,_)=>{Dialog.MaxHeight=Math.Max(350,ActualHeight-54);if(loaded&&(small!=(ActualWidth<1030)||compactHeight!=(ActualHeight<670)))Rebuild();};
        PreviewKeyDown+=(_,a)=>{
            if(a.Key==Key.Escape)HideForm();
            if(Overlay.Visibility!=Visibility.Visible&&a.Key==Key.F5)_=Refresh(true);
            if(Overlay.Visibility!=Visibility.Visible&&Keyboard.Modifiers==ModifierKeys.Control){
                if(a.Key>=Key.D1&&a.Key<=Key.D9){
                    int n=a.Key-Key.D1;Go(n==7?8:n==8?7:n);a.Handled=true;
                }else if(a.Key==Key.K){CommandMenu();a.Handled=true;}
                else if(a.Key==Key.N){Go(9);a.Handled=true;}
                else if(a.Key==Key.OemComma){settingsTab=0;Go(7);a.Handled=true;}
            }
            if(a.Key==Key.W&&Keyboard.Modifiers==ModifierKeys.Control)Close();
        };
        IsVisibleChanged+=(_,_)=>ResumeDrawing();StateChanged+=(_,_)=>ResumeDrawing();
        Closing+=(_,a)=>{
            if(!render&&!quitting&&vm.C.Tray&&tray!=null){a.Cancel=true;Hide();if(vm.C.Alerts&&!Quiet)tray.ShowBalloonTip(1500,"Codex Manager",L("已收至托盘。右键托盘图标可退出。","Minimized to tray. Right-click the tray icon to exit."),Forms.ToolTipIcon.Info);}
        };
        Closed+=(_,_)=>{quitting=true;foreach(var instance in cores.Values)instance.Dispose();liveTimer.Stop();request?.Cancel();watcher?.Dispose();DisposeTray();};
    }
    void InitLocal(){
        store??=new();var type=store.Look();TypeSettings.Set(type.Face,type.TextScale);messages=store.Inbox();quietUntil=store.QuietUntil();var cfg=store.Read();var samples=store.Samples(cfg.Selected());var feed=store.Entries();
        latest.Clear();foreach(var pair in store.LatestSamples())latest[pair.Key]=pair.Value;
        traffic.Clear();byPort.Clear();sampledAt=default;switchedFrom=null;
        vm=new(){C=cfg,Data=samples,Feed=feed};DataContext=vm;scan=null;due=DateTime.MinValue;
    }
    internal void Reveal(){Show();if(WindowState==WindowState.Minimized)WindowState=WindowState.Normal;Activate();}
    void Restore(int p){Reveal();if(Overlay.Visibility!=Visibility.Visible)Go(p);}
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
    static readonly Lazy<BitmapImage> brandIcon=new(()=>Asset("Brand.png"));
    bool pendingDraw;
    bool CanPaint=>render||IsVisible&&WindowState!=WindowState.Minimized;
    void ResumeDrawing(){
        if(!loaded||render)return;
        if(!CanPaint){liveTimer.Stop();return;}
        liveTimer.Start();
        if(pendingDraw)Draw();
    }
    void Rebuild(){
        FontFamily=new FontFamily(TypeSettings.FamilyFor(TypeSettings.Face));
        PageTitle.FontSize=TypeSettings.Scale switch{0=>25,2=>31,_=>29};
        PageTitle.FontWeight=FontWeights.Bold;
        FontSize=TypeSettings.Points(13,TypeSettings.Scale);
        compactHeight=ActualHeight<670;
        Brand.Height=compactHeight?39:53;
        small=ActualWidth<1030; RailWidth.Width=new(small?185:212);
        Pane.Margin=new(small?19:30,0,small?19:30,0);
        CanvasBg.Background=Dark?Grad("#192F49","#101522",57):Grad("#D9EBFF","#F3F1FB",55);CanvasBg.BorderBrush=B(Dark?"#404550":"#CCD1DA");
        Rail.Background=Dark?Grad("#AA102339","#CA161B29"):Grad("#CCFFFFFF","#88F9FBFF",72);
        Rail.BorderBrush=B(Dark?"#343A45":"#DCE1EB");PageTitle.Foreground=B(Ink);
        Lights.Children.Clear();Brand.Children.Clear();
        foreach(var (col,tip,action,sign) in new (string,string,Action,string)[]{("#FF605B",L("关闭","Close"),Close,"×"),("#FFBD44",L("最小化","Minimize"),()=>WindowState=WindowState.Minimized,"−"),("#28C940",L("缩放","Maximize or restore"),Maximize,"+")}){
            var txt=T(sign,10,"#70312D",700);txt.Opacity=0;var dot=Hit(txt,action,col,7,13,0,null,tip);dot.Width=13;
            dot.MouseEnter+=(_,_)=>txt.Opacity=1;dot.MouseLeave+=(_,_)=>txt.Opacity=0;Lights.Children.Add(dot.Space(r:8));
        }
        Brand.Children.Add(new Image{Source=brandIcon.Value,Width=small?32:38,Height=small?32:38}.Space(r:9).Shadow());
        var brand=T("Codex Manager",small?14:17,Ink,650);
        brand.FontFamily=new FontFamily("Segoe UI");brand.FontSize=small?14:17;Brand.Children.Add(brand);
        Draw();
    }
    void Go(int p){
        HideForm();page=p;Scroller.ScrollToHome();Draw();
        if(p==3){lastRate=null;PaintRate();_=SampleRate();}Arrive(Body,10);
    }
    bool Motion=>!render&&SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
    void Arrive(FrameworkElement target,double offset){
        if(!Motion)return;
        var slide=new TranslateTransform();target.RenderTransform=slide;
        var time=TimeSpan.FromMilliseconds(185);
        slide.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(offset,0,time){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        target.BeginAnimation(OpacityProperty,new DoubleAnimation(.35,1,time){FillBehavior=FillBehavior.Stop});
    }
    Button Nav(int n){
        bool on=n==page;string c=on?Blue:Ink;
        var navText=T(Dashboard.Pages[n],14.5,c,on?600:400);
        if(small&&English)navText.FontSize=Math.Min(navText.FontSize,14.5);
        var b=Hit(H(I(symbols[n],20,on?c:Soft,on).Space(r:small?9:12),navText),
            ()=>Go(n),on?Tint:"Transparent",19,compactHeight?33:39,13,null,Dashboard.Pages[n]);
        b.HorizontalContentAlignment=HorizontalAlignment.Left;
        b.ToolTip=Dashboard.Pages[n]+"   Ctrl+"+(n==8?8:n==7?9:n+1);
        if(on)b.Background=Dark?Grad("#423E96FF","#353E79EC"):Grad("#FAFFFFFF","#AFFFFFFF");
        return b.Space(b:2);
    }
    void Draw(){
        if(!CanPaint){pendingDraw=true;return;}
        pendingDraw=false;
        if(page!=0){appCounters.Clear();totalConnections=observed=routeWarning=routeStamp=null;}
        if(page!=3){liveRows.Clear();stamp=liveTotals=null;}
        vm.Title=Dashboard.Pages[page];MenuPanel.Children.Clear();RailBottom.Children.Clear();Body.Children.Clear();Actions.Children.Clear();
        for(int i=0;i<7;i++){
            if(i==0||i==3)MenuPanel.Children.Add(T(i==0?L("工作区","Workspace"):L("工具与服务","Tools & services"),12,Muted,500).Space(13,i==0?4:16,0,9));
            MenuPanel.Children.Add(Nav(i));
        }
        MenuPanel.Children.Add(Nav(8));
        RailBottom.Children.Add(Nav(7));RailBottom.Children.Add(Rule().Space(9,7,9,11));
        RailBottom.Children.Add(Pair(T(L("版本  ","Version  ")+Updates.Current,12.5,Soft),Glyph(Dark?"WeatherSunny":"WeatherMoon",Theme,L("切换外观","Toggle theme"))).Space(13,0,3));
        Mode.Content=Hit(H(I(vm.Demo?"Eye":"Desktop",15,Soft).Space(r:5),T(vm.Demo?L("示例预览","Preview"):L("本机模式","Local"),12,Soft,500)),()=>{settingsTab=0;Go(7);},Dark?"#2E3440":"#E9EDF3",12,25,9,null,L("本机设置","Local settings"));
        if(page!=0&&!small)Actions.Children.Add(Btn("Ctrl + K","Search",CommandMenu,plain:true,height:32,color:Soft).Space(r:15));
        bell=new ContentControl{VerticalAlignment=VerticalAlignment.Center};
        Actions.Children.Add(bell.Space(r:12));RefreshBell();
        Actions.Children.Add(Glyph("ArrowClockwise",()=>_=Refresh(true),L("刷新状态  F5","Refresh  F5"),false).Space(r:10));
        switch(page){
            case 0:Actions.Children.Add(Btn(L("一键初始化","Quick setup"),"Desktop",Wizard));break;
            case 1:Actions.Children.Add(Btn(L("添加应用","Add app"),"Add",ScanApps,page==1));break;
            case 2:Actions.Children.Add(Btn(L("新建代理","New proxy"),"Add",()=>EditProxy(null),true));break;
            case 3:Actions.Children.Add(Btn(L("代理配置","Proxies"),null,()=>Go(2)).Space(r:8));Actions.Children.Add(Btn(L("立即测速","Test now"),"Flash",()=>_=TestNow(ChartRoute),true));break;
            case 4:Actions.Children.Add(Btn(L("检查规则","Check rules"),"ShieldCheckmark",()=>_=Refresh(true)));break;
            case 5:Actions.Children.Add(Btn(L("导出报告","Export report"),"ArrowDownload",ExportReport));break;
            case 6:Actions.Children.Add(Btn(L("导出日志","Export log"),"ArrowDownload",ExportLog));break;
            case 8:Actions.Children.Add(Btn(L("自定义配置","Custom profile"),"Add",()=>EditProvider(),true));break;
            case 9:
                var markAll=Btn(L("全部已读","Mark all read"),null,()=>{MarkMessages();Draw();});
                markAll.IsEnabled=Unread>0;Actions.Children.Add(markAll);break;
            case 7:Actions.Children.Add(Btn(L("退出管理器","Exit Manager"),null,Quit));break;
        }
        switch(page){case 0:Overview();break;case 1:Applications();break;case 2:Profiles();break;case 3:Monitor();break;case 4:Protection();break;case 5:Diagnostics();break;case 6:Logs();break;case 7:Settings();break;case 8:Providers();break;case 9:NotificationCenter();break;}
    }
    void Theme()=>SetTheme(Dark?0:1);
    async void Say(string message){
        int id=++toastId;Notice.Text=message;Toast.Visibility=Visibility.Visible;Arrive(Toast,12);
        await Task.Delay(3100);if(id==toastId)Toast.Visibility=Visibility.Collapsed;
    }
    void Record(string message,bool warn=false){
        var e=new Entry(DateTime.Now,message,warn);vm.Feed.Insert(0,e);if(vm.Feed.Count>200)vm.Feed.RemoveAt(200);if(!vm.Demo)store!.Add(e);
    }
    void Save(string text){
        revision++;ResetReport();outages=failedTests=0;if(!vm.Demo)try{store!.Save(vm.C);}catch{
            InitLocal();HideForm();Draw();Say(L("保存失败，已重新载入原配置","Save failed. Reloaded prior settings."));return;
        }
        Record(text);HideForm();Draw();Say(text);
    }
    void Modal(string title){
        Rail.IsHitTestVisible=Pane.IsHitTestVisible=false;DialogScroll.ScrollToTop();Keyboard.ClearFocus();KeyboardNavigation.SetTabNavigation(Overlay,KeyboardNavigationMode.Cycle);Dispatcher.BeginInvoke(()=>Overlay.MoveFocus(new TraversalRequest(FocusNavigationDirection.First)));Form.Children.Clear();Dialog.Background=Glass();Overlay.Visibility=Visibility.Visible;
        if(!SystemParameters.HighContrast&&RenderCapability.Tier>0){
            Pane.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=9};
            Rail.Effect=new System.Windows.Media.Effects.BlurEffect{Radius=9};
        }
        Arrive(Dialog,18);
        Form.Children.Add(Pair(T(title,21,Ink,650),Glyph("Dismiss",HideForm,L("关闭","Close"))).Space(b:16));
    }
    void HideForm(){Pane.Effect=Rail.Effect=null;Form.Children.Clear();Rail.IsHitTestVisible=Pane.IsHitTestVisible=true;Overlay.Visibility=Visibility.Collapsed;if(pendingDraw&&CanPaint)Draw();}
    void Footer(string label,Action click,UIElement? left=null){
        var h=H(Btn(L("取消","Cancel"),null,HideForm).Space(r:10),Btn(label,null,click,true));
        Form.Children.Add(Pair(left??T(""),h).Space(t:22));
    }
}
