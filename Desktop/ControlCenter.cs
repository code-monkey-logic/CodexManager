namespace Manager;

public partial class Shell {
    void SwitchProxy(){
        if(Exclusive){Say(L("请等待当前操作完成","Wait for the current action"));return;}
        Modal(L("切换默认代理","Switch default proxy"));
        Form.Children.Add(T(L("仅影响跟随默认的应用。已运行的应用需重新启动才能应用新设置。","Only affects apps following the default. Restart running apps to apply changes."),13,Soft,400,true).Space(b:15));
        foreach(var p in vm.C.Profiles){
            bool active=p.Id==vm.C.Active;
            var sample=latest.GetValueOrDefault(p.Url);
            string metric=sample?.Ms is int ms?"  ·  "+ms+" ms":"";
            var label=V(T(p.Name,14.5,Ink,600),T(p.Protocol+"   "+p.Address+metric,12,Soft).Space(t:3));
            var right=active?(UIElement)Chip(L("使用中","Active"),Green):I("ChevronRight",17,Soft);
            var b=Hit(Pair(label.Space(r:8),right),()=>{
                if(!vm.C.Profiles.Contains(p)||active){HideForm();return;}
                ConfirmProxyChoice(p);
            },active?Tint:Back,12,62,13,null,p.Name);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;Form.Children.Add(b.Space(b:7));
        }
        Form.Children.Add(Pair(Btn(L("管理代理","Manage proxies"),null,()=>Go(2),plain:true),Btn(L("新建代理","New proxy"),"Add",()=>EditProxy(null),true)).Space(t:10));
    }
    void ConfirmProxyChoice(Profile p){
        if(vm.C.FailoverEnabled&&!vm.C.Priority.Contains(p.Id)){
            Confirm(L("切换默认代理","Switch default proxy"),
                L("此配置未加入备用列表，切换将关闭自动故障切换。","This proxy is outside your priority list. Switching will disable automatic failover."),
                L("继续","Continue"),()=>SelectProfile(p));return;
        }
        SelectProfile(p);
    }
    void JumpSettings(int tab){settingsTab=tab;Go(7);}
    Grid CenterTop(Grid hero){
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new(){Width=new(1.57,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new(){Width=new(15)});
        grid.ColumnDefinitions.Add(new());
        grid.Children.Add(hero);
        var shortcuts=new UniformGrid{Columns=2,Rows=2};
        void Tile(string label,string glyph,string color,Action call){
            var icon=Square(glyph,color,small?25:29);
            var b=Hit(H(icon.Space(r:small?6:10),T(label,small?12.5:13.5,Ink,550)),call,
                Dark?"#702B405D":"#A9E7F1FF",17,compactHeight?42:49,2,null,label);
            shortcuts.Children.Add(b.Space(4,4,4,4));
        }
        Tile(L("切换代理","Switch"),"Globe",Blue,SwitchProxy);
        Tile(L("立即测速","Test now"),"Flash",Orange,()=>_=TestNow());
        Tile(L("AI 服务","AI profiles"),"Sparkle",Purple,()=>Go(8));
        Tile(L("备份恢复","Backups"),"History",Green,()=>JumpSettings(3));
        var header=Pair(T(L("快捷操作","Quick actions"),15,Ink,620),Btn("Ctrl + K",null,CommandMenu,plain:true,height:24,color:Soft));
        var box=Card(V(header.Space(5,0,5,5),shortcuts).Mid(),compactHeight?10:13);
        Grid.SetColumn(box,2);grid.Children.Add(box);return grid;
    }
    void CommandMenu(){
        Modal(L("快速查找","Quick actions"));
        var field=Field("");
        System.Windows.Automation.AutomationProperties.SetName(field,L("搜索页面和操作","Find pages or actions"));
        var hint=T(L("输入页面或功能名称，按 Enter 打开","Find a page or action and press Enter"),13,Soft).Space(l:11);hint.IsHitTestVisible=false;
        var searchBar=new Grid();searchBar.Children.Add(field);searchBar.Children.Add(hint);
        Form.Children.Add(searchBar);var list=V();Form.Children.Add(list.Space(t:10));
        var actions=new List<(string Name,string Icon,Action Run,string Tags)>{
            (L("用量与费用","Usage and cost"),"Sparkle",UsageDialog,"Token 费用 统计"),
            (L("扫描本地应用","Scan local apps"),"Apps",ScanApps,"添加 app"),
            (L("Codex 独立节点","Codex route"),"Globe",NodeDialog,"v2rayN 系统代理 分流 node"),
            (L("切换默认代理","Switch default proxy"),"Globe",SwitchProxy,"proxy 切换"),
            (L("立即测速","Test now"),"Flash",()=>{HideForm();_=TestNow();},"speed 延迟"),
            (L("开机启动","Start at sign-in"),"Desktop",()=>JumpSettings(2),"startup 登录 托盘"),
            (L("备份恢复","Backup and restore"),"History",()=>JumpSettings(3),"snapshot 快照"),
            (L("字体与字号","Text style"),"Settings",FontDialog,"font 字体 大小 字号"),
            (L("外观与语言","Theme and language"),"WeatherMoon",()=>JumpSettings(0),"主题 English"),
            (L("故障切换","Failover"),"ArrowRepeatAll",()=>{HideForm();ConfigureRoutes();},"priority 优先级")};
        for(int i=0;i<Dashboard.Pages.Length;i++){int n=i;actions.Add((Dashboard.Pages[n],symbols[n],()=>Go(n),""));}
        var results=new List<(Button Button,Action Run)>();
        int chosen=0;
        void SelectAction(int index){
            if(results.Count==0)return;
            chosen=Math.Clamp(index,0,results.Count-1);
            for(int i=0;i<results.Count;i++)results[i].Button.Background=B(i==chosen?Tint:"Transparent");
            results[chosen].Button.BringIntoView();
        }
        void FilterActions(){
            list.Children.Clear();results.Clear();chosen=0;
            var term=field.Text.Trim();hint.Visibility=field.Text.Length==0?Visibility.Visible:Visibility.Collapsed;
            var matches=actions.Where(a=>(a.Name+" "+a.Tags).Contains(term,StringComparison.OrdinalIgnoreCase));
            foreach(var action in matches){
                var b=Hit(H(I(action.Icon,18,Blue).Space(r:12),T(action.Name)),action.Run,results.Count==0?Tint:"Transparent",9,39,12,null,action.Name);
                b.HorizontalContentAlignment=HorizontalAlignment.Left;list.Children.Add(b.Space(b:2));results.Add((b,action.Run));
            }
            if(results.Count==0)list.Children.Add(T(L("没有找到匹配项","No matches"),13,Soft).Space(t:9));
        }
        field.TextChanged+=(_,_)=>FilterActions();FilterActions();
        field.PreviewKeyDown+=(_,e)=>{
            if(e.Key==Key.Enter){e.Handled=true;if(results.Count>0)results[chosen].Run();}
            if(e.Key==Key.Up||e.Key==Key.Down){e.Handled=true;SelectAction(chosen+(e.Key==Key.Up?-1:1));}
        };
        Dispatcher.BeginInvoke(()=>field.Focus());
    }
}
