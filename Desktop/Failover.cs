namespace Manager;

public record RouteCheck(int? Ms,string Note){
    public bool Pause=>RecoveryPolicy.BackOff(Note);
    public bool Available=>Ms.HasValue;
    public bool NetworkFailure=>!Available&&!Pause&&RecoveryPolicy.HttpStatus(Note)==null;
}
public record RouteDecision(Profile? Winner,string Note,bool Pause=false);
public static class Failover {
    public static List<Profile> Candidates(Config cfg)=>cfg.Priority.Distinct()
        .Select(id=>cfg.Profiles.FirstOrDefault(p=>p.Id==id))
        .OfType<Profile>().Where(p=>p.Id!=cfg.Active&&p.Url!=cfg.Selected().Url&&p.Valid()).ToList();
    public static bool Enabled(Config cfg)=>cfg.FailoverEnabled&&cfg.Priority.Contains(cfg.Active)&&Candidates(cfg).Count>0;
    public static bool Due(Config cfg,int failures,DateTime now,DateTime pausedUntil)=>
        Enabled(cfg)&&failures>=2&&now>=pausedUntil&&now>=cfg.LastSwitchUtc.AddMinutes(5);
    public static void Apply(Config cfg,Profile next,DateTime now){
        if(!Enabled(cfg)||!Candidates(cfg).Contains(next))throw new InvalidOperationException(L("备用配置不可用","Backup unavailable"));
        cfg.Active=next.Id;cfg.LastSwitchUtc=now;
    }
    public static async Task<RouteDecision> Choose(Config cfg,Func<Profile,Task<RouteCheck>> test,Func<bool> current){
        if(!Enabled(cfg))return new(null,L("未启用故障切换","Failover disabled"));
        var options=Candidates(cfg);
        if(!current())return new(null,L("配置已变更","Settings changed"));
        var primary=await test(cfg.Selected());
        if(!current())return new(null,L("配置已变更","Settings changed"));
        if(primary.Available)return new(null,L("当前代理复测通过，保留原配置","Retest passed. Keeping current proxy."));
        if(!primary.NetworkFailure)return new(null,L("接口返回错误，暂停切换","API error. Switching paused."),primary.Pause);
        foreach(var p in options){
            if(!current())break;
            var result=await test(p);
            if(!current())break;
            if(result.Pause)return new(null,L("上游错误或限流，暂停切换","Upstream error or rate limit. Switching paused."),true);
            if(result.Available)return new(p,L($"{p.Name} 验证通过 · {result.Ms} ms",$"{p.Name} passed · {result.Ms} ms"));
        }
        return new(null,L("没有可用的备用代理，保留原配置","No working backup. Keeping current proxy."));
    }
}
public partial class Shell {
    bool batching,routing;
    int progress;
    DateTime routeRetryUtc;
    string? routeMessage;
    readonly Dictionary<string,Sample> latest=new();
    bool Exclusive=>busy||starting||fixing||discovering||checking||probing||batching||routing||updating||request!=null;
    void ConfigureRoutes(){
        if(Exclusive&&!render){Say(L("请等待当前操作完成","Wait for the current operation"));return;}
        var cfg=vm.C;
        var order=cfg.Priority.Append(cfg.Active).Distinct().Where(id=>cfg.Profiles.Any(p=>p.Id==id)).ToList();
        bool enabled=cfg.FailoverEnabled;
        var app=cfg.Apps.First(a=>a.Id=="codex");
        bool follow=app.ProfileId=="";
        int rev=revision;
        Modal(L("故障切换","Failover"));
        var content=V();
        Form.Children.Add(content);
        void Show(){
            content.Children.Clear();
            content.Children.Add(Pair(T(L("自动切换默认代理","Switch default proxy automatically"),15,Ink,600),Toggle(enabled,()=>{enabled=!enabled;Show();},L("自动切换默认代理","Switch default proxy automatically"))));
            content.Children.Add(T(L("连续两次端口异常或接口网络失败后复测，按顺序选择首个验证通过的备用代理。切换后冷却 5 分钟，不自动切回。","After two consecutive failures, retest and use the first healthy backup. Wait five minutes before switching again. No automatic switch back."),13,Soft,400,true).Space(t:9,b:14));
            content.Children.Add(T(L("参与切换的代理 · 按优先级排序","Proxy priority"),13,Blue,550).Space(b:6));
            void Move(int i,int j){(order[i],order[j])=(order[j],order[i]);Show();}
            foreach(var id in order.ToArray()){
                var p=cfg.Profiles.First(p=>p.Id==id);int i=order.IndexOf(id);
                var actions=H();
                if(i>0)actions.Children.Add(Btn(L("上移","Move up"),null,()=>Move(i,i-1),plain:true));
                if(i<order.Count-1)actions.Children.Add(Btn(L("下移","Move down"),null,()=>Move(i,i+1),plain:true));
                if(id!=cfg.Active)actions.Children.Add(Btn(L("移除","Remove"),null,()=>{order.Remove(id);Show();},plain:true,color:Red));
                content.Children.Add(Pair(V(T($"{i+1}. {p.Name}"+(id==cfg.Active?L(" · 当前"," · Current"):""),14,Ink,550),T($"{p.Protocol}  {p.Port}",12,Soft)),actions).Space(t:6,b:6));
            }
            foreach(var p in cfg.Profiles.Where(p=>!order.Contains(p.Id)))
                content.Children.Add(Pair(T(p.Name,14,Soft),Btn(L("加入备用","Add backup"),null,()=>{order.Add(p.Id);Show();})).Space(t:8));
            if(cfg.Profiles.Count<2)content.Children.Add(Btn(L("新建备用代理","Create backup"),"Add",()=>EditProxy(null)).Space(t:10));
            content.Children.Add(Rule().Space(t:15,b:12));
            content.Children.Add(Pair(T(L("Codex 跟随默认代理","Use default for Codex"),14,Ink,550),Toggle(follow,()=>{follow=!follow;Show();},L("Codex 跟随默认代理","Use default for Codex"))));
            if(!follow)content.Children.Add(T(L("Codex 将固定使用 ","Codex stays on ")+cfg.Resolve(app).Name,13,Soft,400,true).Space(t:5));
            content.Children.Add(T(L("开启后按测速间隔探测当前代理，保留所选端口。固定代理不参与切换。运行中的应用需要重新启动才能使用新配置。","Tests run at the selected interval and keep the chosen port. Pinned apps are excluded. Restart running apps to apply changes."),12.5,Soft,400,true).Space(t:15));
        }
        Show();
        Footer(L("保存","Save"),()=>{
            if(enabled&&order.Count<2){Say(L("请先加入至少一个备用代理","Add at least one backup first"));return;}
            if(rev!=revision||cfg!=vm.C){HideForm();Say(L("配置已变化，请重试","Settings changed. Try again."));return;}
            if(follow&&core.Active){Say(L("请先在控制中心停止独立节点","Stop the node in Control Center first"));return;}
            cfg.Apps[cfg.Apps.IndexOf(app)]=app with{ProfileId=follow?"":cfg.Resolve(app).Id,NodeName=follow?null:app.NodeName};
            cfg.Priority=order;cfg.FailoverEnabled=enabled;due=DateTime.MinValue;routeMessage=null;
            Save(enabled?L("故障切换已开启","Failover enabled"):L("故障切换已关闭","Failover disabled"));
        });
    }
    async Task<RouteCheck> CheckRoute(Profile p){
        if(!Listening(p.Port)){
            var sample=new Sample(DateTime.Now,null);
            latest[p.Url]=sample;
            store!.Add(p,sample);
            if(vm.Current==p)vm.Data.Add(sample);
            return new(null,L("端口未监听","Port offline"));
        }
        var r=await Measure(p);
        return new(r.Ms,r.Note);
    }
    async Task TestAll(){
        if(render||Exclusive){Say(L("已有操作正在进行","Operation in progress"));return;}
        batching=true;progress=0;routeMessage=null;int rev=revision;var list=vm.C.Profiles.ToArray();Draw();
        var good=new List<(Profile p,int ms)>();
        try{
            foreach(var p in list){
                if(rev!=revision||quitting)return;
                var r=await CheckRoute(p);
                if(rev!=revision)return;
                progress++;if(r.Ms is int ms)good.Add((p,ms));
                if(r.Pause){backoff=DateTime.Now.AddMinutes(5);routeMessage=L("限流或上游错误，已停止批量测速","Rate limit or upstream error. Batch stopped.");return;}
                if(page==2)Draw();
            }
            routeMessage=good.Count==0?L("没有代理通过接口测试","No proxy passed the API test"):L($"已测 {list.Length} 个 · {good.Count} 个可用 · 最快 {good.MinBy(x=>x.ms).p.Name} {good.Min(x=>x.ms)} ms",$"Tested {list.Length} · {good.Count} passed · fastest {good.MinBy(x=>x.ms).p.Name} {good.Min(x=>x.ms)} ms");
        }catch(Exception ex){routeMessage=L("测速未完成 · ","Test failed · ")+ex.GetType().Name;}
        finally{batching=false;if(page==2)Draw();if(routeMessage!=null)Say(routeMessage);}
    }
    async Task CheckFailover(){
        if(Exclusive||render||Overlay.Visibility==Visibility.Visible||DateTime.UtcNow<routeRetryUtc||
            !Failover.Due(vm.C,Math.Max(outages,failedTests),DateTime.UtcNow,backoff.ToUniversalTime()))return;
        routing=true;
        var old=vm.Current;int rev=revision;
        bool Current()=>revision==rev&&!quitting&&Overlay.Visibility!=Visibility.Visible&&vm.Current==old&&!starting&&!updating;
        try{
            routeRetryUtc=DateTime.UtcNow.AddMinutes(1);
            var reason=outages>=2?L("连续端口异常","Repeated port failures"):L("连续网络失败","Repeated network failures");
            var trace=new List<string>();
            async Task<RouteCheck> ProbeRoute(Profile p){
                var check=await CheckRoute(p);
                trace.Add(p.Name+" "+p.Port+" · "+check.Note+(check.Ms is int ms?" "+ms+" ms":""));
                return check;
            }
            var result=await Failover.Choose(vm.C,ProbeRoute,Current);
            Record("⇄ "+reason+" · "+string.Join(" / ",trace)+" · "+result.Note);
            if(!Current())return;
            outages=failedTests=0;
            if(result.Pause)backoff=DateTime.Now.AddMinutes(5);
            if(result.Winner is not Profile target){
                routeMessage=result.Note;Record(result.Note);Publish(2,result.Note,result.Pause||!vm.Info.Listening);return;
            }
            if(!Listening(target.Port)){routeMessage=L("备用代理已离线，保留原配置","Backup offline. Keeping current proxy.");return;}
            var next=vm.C.Copy();
            Failover.Apply(next,target,DateTime.UtcNow);
            store!.Save(next);InitLocal();revision++;ResetReport();
            Switched(old,target,L("故障切换","Failover")+" · "+reason);
            due=DateTime.Now.AddSeconds(next.Interval);await Refresh(false);
        }catch(Exception ex){Record(L("故障切换未完成 · ","Failover failed · ")+ex.GetType().Name,true);}
        finally{routing=false;Draw();}
    }
    void ProfilePanel(){
        var c=vm.C;bool on=Failover.Enabled(c);
        var options=Failover.Candidates(c);
        string line=options.Count==0?L("设置备用代理和切换顺序","Set backup order"):L("备用顺序  ","Priority  ")+string.Join(" → ",options.Select(p=>p.Name));
        var title=H(T(L("故障切换","Failover"),17,Ink,620).Space(r:10),Chip(on?L("自动","Auto"):L("关闭","Off"),on?Green:Soft));
        var wrap=V(Pair(V(title,T(line,13,Soft).Space(t:6)),H(Btn(L("设置优先级","Priority"),null,ConfigureRoutes).Space(r:9),Btn(batching?$"{progress}/{c.Profiles.Count}":L("全部测速","Test all"),"Flash",()=>_=TestAll(),true))));
        if(on&&c.Apps.Any(a=>a.Id=="codex"&&a.ProfileId!=""))
            wrap.Children.Add(T(L("Codex 已固定代理，不跟随切换。可在设置优先级中更改。","Codex is pinned. Change this under Priority."),12.5,Orange,400,true).Space(t:8));
        if(routeMessage!=null)wrap.Children.Add(T(routeMessage,13,Soft,400,true).Space(t:10));
        cooldown=T("",13,Orange,550);PaintCooldown();
        wrap.Children.Add(Pair(cooldown,Btn(L("切换记录","Switch history"),null,History,plain:true)).Space(t:5));
        Put(Card(wrap,18));
        foreach(var p in c.Profiles){
            bool active=vm.Current.Id==p.Id;
            int count=c.Apps.Count(x=>c.Resolve(x).Id==p.Id);
            var group=H(Glyph("Flash",()=>_=TestNow(p),L("测试 ","Test ")+p.Name),Glyph("Edit",()=>EditProxy(p),L("编辑 ","Edit ")+p.Name).Space(r:10));
            if(active)group.Children.Add(Chip(L("默认代理","Default"),Blue));else group.Children.Add(Btn(L("设为默认","Set default"),null,()=>SelectProfile(p)));
            var row=new DockPanel();row.Children.Add(Square("Globe",active?Blue:Purple,42).Space(r:13));
            var sample=latest.GetValueOrDefault(p.Url);
            var metric=sample==null?L("尚未测速","Untested"):$"{sample.At:HH:mm:ss}  ·  "+(sample.Ms.HasValue?$"{sample.Ms} ms":L("未通过","Failed"));
            bool listening=render?p.Id!="local":scan?.Listeners.Contains(p.Port)==true;
            var header=H(T(p.Name,15,Ink,600).Space(r:11),Chip(listening?L("监听中","Listening"):!render&&scan==null?L("待检测","Pending"):L("未监听","Offline"),listening?Green:Soft));
            ((TextBlock)header.Children[0]).MaxWidth=small?145:255;
            var desc=V(header,T(L($"{p.Protocol}  {p.Address}  ·  {count} 个应用  ·  {metric}",$"{p.Protocol}  {p.Address}  ·  {count} apps  ·  {metric}"),12.5,Soft).Space(t:6));
            row.Children.Add(Pair(desc,group));Put(Card(row,16),11);
        }
    }
}
