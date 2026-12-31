using Rectangle=System.Windows.Shapes.Rectangle;
namespace Manager;
public partial class Shell {
    void Put(FrameworkElement child,double gap=17){child.Margin=new(0,0,0,gap);Body.Children.Add(child);}
    readonly Dictionary<string,TextBlock> appCounters=new();
    TextBlock? totalConnections;
    string AppCount(Target app,int count){
        if(!vm.Running.Contains(app.Id))return L("未运行","Stopped");
        if(count==0)return L("未观察到目标端口连接","No target port observed");
        var p=vm.C.Resolve(app);
        string name=vm.C.Profiles.Count(x=>x.Port==p.Port)>1?p.Port.ToString():p.Name;
        return L($"{name}  ·  {count} 条连接",$"{name}  ·  {count} {(count==1?"link":"links")}");
    }
    static readonly Lazy<BitmapImage> landscape=new(()=>Asset("Summit.png"));
    void Overview(){
        appCounters.Clear();totalConnections=null;
        var info=vm.Info;
        var hero=new Grid{Height=compactHeight?153:174};
        var art=new Rectangle{RadiusX=19,RadiusY=19,Fill=new ImageBrush(landscape.Value){Stretch=Stretch.UniformToFill,AlignmentX=AlignmentX.Right}};
        hero.Children.Add(art);
        var veil=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(1,0)};
        void Stop(string color,double x)=>veil.GradientStops.Add(new(((SolidColorBrush)B(color)).Color,x));
        Stop(Dark?"#FD15243D":"#F5EFF7FF",0);Stop(Dark?"#E5193054":"#DFF4F9FF",.49);Stop(Dark?"#44142245":"#00FFFFFF",.92);
        hero.Children.Add(new Rectangle{RadiusX=19,RadiusY=19,Fill=veil});
        string col=info.Listening?(vm.Health==L("接口未响应","No API response")?"#FF991E":"#21C779"):"#F59026";
        var led=Box(Led(col,11),"#2B"+col[1..],11,4).Mid().Space(0,3,11);
        var launch=Btn(vm.Running.Contains("codex")?L("打开 Codex","Open Codex"):L("启动 Codex","Start Codex"),"Play",()=>StartTarget(vm.C.Apps.First(x=>x.Id=="codex")),true,false,38);
        var caption=H(led,T(vm.Health,small?23:26,Ink,680));
        var under=H(T(L("默认代理   ","Default   "),13,Soft),T(vm.Current.Name.Length>13?vm.Current.Name[..12]+"…":vm.Current.Name,small?12:14,Dark?"#D3DFEF":"#425672",550),Led(Dark?"#A5B3C6":"#748399",3).Space(11,2,11),T(vm.Current.Protocol+"   "+vm.Current.Address,small?12:13.5,Dark?"#D3DFEF":"#425672",450));
        var ctrl=V(caption,under.Space(t:7),H(launch.Space(r:10),Btn(L("连接诊断","Diagnostics"),"Stethoscope",()=>Go(5),false,false,38)).Space(t:compactHeight?16:21)).Mid().Space(small?17:24);
        ctrl.HorizontalAlignment=HorizontalAlignment.Left;
        hero.Children.Add(ctrl);
        Put(CenterTop(hero),14);Put(Metrics(),14);RouteCard();PaintObserved();
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new(){Width=new(1.57,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new(){Width=new(15)});
        grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var chart=Graph(false);
        grid.Children.Add(chart);
        var apps=V(Pair(T(L("受管应用","Managed apps"),17,Ink,630),Btn(L("查看全部","View all"),null,()=>Go(1),plain:true)).Space(b:5));
        var selected=vm.C.Apps.Take(4).ToArray();
        for(int j=0;j<selected.Length;j++){
            var app=selected[j];
            if(j>0)apps.Children.Add(Rule().Space(48));
            var active=vm.Running.Contains(app.Id);
            var count=vm.Counts.GetValueOrDefault(app.Id);
            var detail=T(AppCount(app,count),12.2,Soft).Space(t:2);
            appCounters[app.Id]=detail;
            var labels=V(T(app.Name,14,Ink,580),detail).Mid().Space(12);
            var row=Pair(labels,H(Led(active?Green:"#C4CAD3",8).Space(r:9),I("ChevronRight",14,Muted)));
            var dock=new DockPanel();dock.Children.Add(Logo(app.Id,vm.Demo?"":app.Id=="codex"?"":app.File,35));dock.Children.Add(row);
            var btn=Hit(dock,()=>AppDetails(app),"Transparent",9,compactHeight?49:55,0,null,app.Name);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;apps.Children.Add(btn);
        }
        if(selected.Length<4){
            apps.Children.Add(Rule().Space(t:5));
            if(selected.Length==1){
                var empty=T(L("为其他应用分别选择本地代理","Choose a local proxy for each app"),12.5,Soft,400,true);
                empty.TextAlignment=TextAlignment.Center;
                apps.Children.Add(empty.Space(t:42));
            }
            apps.Children.Add(Btn(L("添加应用","Add app"),"Add",()=>EditApp(null),plain:true).Space(t:9));
        }
        var appCard=Card(apps,0);appCard.Padding=new(small?15:21,15,small?15:21,14);Grid.SetColumn(appCard,2);grid.Children.Add(appCard);Put(grid,0);
    }
    UIElement Metric(string glyph,string label,string val,string suffix,string color,int destination){
        var value=T(val,val.Length>=3&&!char.IsDigit(val[0])?20:26,Ink,620);
        if(glyph=="PlugConnected")totalConnections=value;
        var valText=H(value,T(suffix,14,Soft,500).Space(5,7)).Space(t:2);
        var h=H(Square(glyph,color,small?35:42).Space(r:small?9:13),V(T(label,13,Soft),valText).Mid());
        return Hit(h,()=>Go(destination),White,20,compactHeight?72:84,0,Line,label);
    }
    Grid Metrics(){
        var i=vm.Info;var g=new Grid();
        UIElement[] items=[
            Metric("Pulse",L("默认代理延迟","Default latency"),vm.Last?.ToString()??"—","ms",Blue,3),
            Metric("PlugConnected",L("匹配连接","Matched links"),i.Via.ToString(),L("条",""),Purple,1),
            Metric("ShieldCheckmark",L("防直连","Protection"),vm.Protection,"",vm.Protected?Green:Orange,4),
            Metric("ArrowRepeatAll",L("15 分钟重试","Retries · 15 min"),i.Retry?.ToString()??"—",L("次",""),Orange,5)];
        for(int n=0;n<4;n++){
            if(n!=0)g.ColumnDefinitions.Add(new(){Width=new(small?8:13)});
            g.ColumnDefinitions.Add(new());Grid.SetColumn(items[n],n*2);g.Children.Add(items[n]);
        }
        return g;
    }
    static readonly int[] durations=[15,60,1440,10080];
    Border Graph(bool big,List<Sample>? history=null){
        if(!big&&span>2)span=0;
        string[] labels=big?[L("15 分钟","15 min"),L("1 小时","1 h"),L("24 小时","24 h"),L("7 天","7 days")]:[L("15 分钟","15 min"),L("1 小时","1 h"),L("24 小时","24 h")];
        var head=Pair(T(big&&codexChart?L("Codex 延迟","Codex latency"):L("默认代理延迟","Latency"),17,Ink,630),Seg(labels,span,k=>{span=k;Draw();},big?73:small?56:63));
        var minutes=durations[span];
        var now=DateTime.Now;var from=now.AddMinutes(-minutes);
        var series=(history??vm.Data).Where(d=>d.At>=from&&d.At<=now).ToArray();
        var good=series.Where(d=>d.Ms.HasValue).ToArray();
        var panel=V(head.Space(b:14));
        if(good.Length>0){
            panel.Children.Add(H(Led(Blue,8).Space(r:7),T(L("平均","Avg"),13,Soft),T($"{good.Average(d=>d.Ms):0} ms",13.5,Ink,550).Space(6,0,19),T(L("最高","Peak"),13,Soft),T($"{good.Max(d=>d.Ms)} ms",13.5,Ink,550).Space(6),T(L($"成功 {good.Length}/{series.Length}",$"Passed {good.Length}/{series.Length}"),12.5,Soft).Space(l:15)));
        }else panel.Children.Add(T(series.Length==0?L("仅记录当前代理的接口响应时间","Response times for the selected proxy only"):L($"成功 0/{series.Length} · 当前时段内没有成功响应",$"Passed 0/{series.Length} · No successful responses"),13,Soft));
        var area=new Grid{Height=big?277:compactHeight?135:164,Margin=new(0,17,0,0)};
        if(good.Length==0){
            var hint=V(I("Pulse",33,Blue),T(series.Length==0?L("还没有测速记录","No results yet"):L("当前时段内测速均未通过","No successful tests in this period"),14,Soft).Space(t:7),Btn(L("立即测速","Test now"),null,()=>_=TestNow(big?ChartRoute:null),plain:true)).Mid();
            hint.HorizontalAlignment=HorizontalAlignment.Center;area.Children.Add(hint);
        }else{
            var chart=new LatencyPlot(series,from,minutes,span==3);
            area.Children.Add(chart);
        }
        panel.Children.Add(area);var card=Card(panel,0);card.Padding=new(small?15:22,20,small?15:22,18);return card;
    }
    void Monitor(){
        RatePanel();QualityPanel();LivePanel();
        Put(Card(Pair(V(T(Failover.Enabled(vm.C)?L("故障切换 · 定时探测中","Failover · monitoring"):L("定时测速","Scheduled tests"),16,Ink,600),T(L($"每 {vm.C.Interval} 秒通过默认代理访问 Codex 接口，保存近 7 天数据。",$"Test the default proxy every {vm.C.Interval} s. Keep data for 7 days."),13,Soft,400,true).Space(t:5)),Failover.Enabled(vm.C)?Btn(L("切换设置","Configure"),null,ConfigureRoutes):Toggle(vm.C.Monitoring,ToggleMonitor,L("定时测速","Scheduled tests")))));
        if(CodexRoute!=vm.Current)Put(Card(Pair(V(T(L("Codex 单独测速","Separate Codex tests"),16,Ink,600),
            T(L("按相同间隔探测单独线路，不会自动启动节点。","Use the same interval without starting a node."),13,Soft,400,true).Space(t:5)),
            Toggle(vm.C.MonitorCodex,()=>{vm.C.MonitorCodex=!vm.C.MonitorCodex;Save(L("已更新 Codex 测速设置","Codex tests updated"));},L("Codex 单独测速","Separate Codex tests")))));
        Put(Help(L("如何读图","Reading this chart"),L("折线显示所选线路对 Codex 接口的响应。成功率按当前时间范围的测速记录计算，外部连接数不能单独用于判断直连。","Latency shows selected route responses to the Codex API. Success rates use the selected time range. Remote counts alone cannot confirm direct connections.")));
    }
}
