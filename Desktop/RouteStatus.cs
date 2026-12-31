namespace Manager;

public static class RouteStatus {
    public static bool Fresh(DateTime stamp,DateTime now,bool failed)=>!failed&&stamp<=now&&stamp>now.AddSeconds(-12);
    public static string Observed(Config cfg,Dictionary<int,int>? ports){
        if(ports==null||ports.Count==0)return L("暂未观察到已配置端口的连接","No configured port observed yet");
        return string.Join("    ·    ",ports.OrderByDescending(x=>x.Value).Select(pair=>{
            var choices=cfg.Profiles.Where(p=>p.Port==pair.Key).ToArray();
            var name=choices.Length==1?choices[0].Name+" ":"";
            return name+pair.Key+" × "+pair.Value;
        }));
    }
    public static int Remaining(DateTime now,DateTime last)=>Math.Clamp((int)Math.Ceiling((last-now).TotalSeconds+300),0,300);
}
public partial class Shell {
    bool sampleFailed;
    TextBlock? observed,routeStamp,routeWarning,cooldown;
    Dictionary<string,Dictionary<int,int>> byPort=new();
    Profile? switchedFrom;
    void Switched(Profile old,Profile next,string reason){
        if(old.Url!=next.Url)switchedFrom=old;
        var pinned=vm.C.Apps.Count(a=>a.ProfileId!="");
        routeMessage=reason+" · "+old.Name+" → "+next.Name+" · "+
            L($"{vm.C.Apps.Count-pinned} 个跟随默认，{pinned} 个固定。运行中的应用可能仍使用旧连接。",$"{vm.C.Apps.Count-pinned} follow, {pinned} pinned. Running apps may keep previous connections.");
        Record("⇄ "+routeMessage);Say(routeMessage);Publish(2,routeMessage,false,routing);
    }
    void History(){
        Modal(L("代理切换记录","Proxy switches"));
        var entries=vm.Demo?vm.Feed:store!.RouteLog();
        foreach(var e in entries){
            Form.Children.Add(T(e.At.ToString("MM-dd  HH:mm:ss"),12,Blue,550).Space(t:9));
            Form.Children.Add(T(e.Text,13,Ink,400,true).Space(t:4,b:10));
            Form.Children.Add(Rule());
        }
        if(entries.Count==0)Form.Children.Add(T(L("最近 7 天没有切换记录","No switches in the past week"),14,Soft));
    }
    void PaintCooldown(){
        if(page!=2||cooldown==null)return;
        var n=RouteStatus.Remaining(DateTime.UtcNow,vm.C.LastSwitchUtc);
        var hold=(int)Math.Ceiling((backoff-DateTime.Now).TotalSeconds);
        var pause=hold>n;
        n=Math.Max(n,hold);
        cooldown.Visibility=n>0?Visibility.Visible:Visibility.Collapsed;
        cooldown.Text=(pause?L("自动探测暂停","Probes paused"):L("切换冷却","Cooldown"))+$"   {n/60:00}:{n%60:00}";
    }
    void RouteCard(){
        var a=vm.C.Apps.First(x=>x.Id=="codex");
        var p=vm.C.Resolve(a);
        bool pinned=a.ProfileId!="";
        string config=NodeCore.Special(p.Id)?L("独立节点","Dedicated")+" · "+p.Name+"  17891"+(core.Owns(p.Id)?L(" · 已监听"," · Listening"):L(" · 待启动"," · Offline")):(pinned?L("固定","Pinned"):L("跟随默认","Default"))+" · "+p.Name+"  "+p.Protocol+" "+p.Port;
        var recent=latest.GetValueOrDefault(NodeCore.Special(p.Id)?p.Id:p.Url);
        string latency=recent==null?L("尚未测速","Untested"):
            recent.At.ToString(recent.At.Date==DateTime.Today?"HH:mm:ss":"MM-dd HH:mm")+"  "+(recent.Ms is int ms?ms+" ms":L("未通过","Failed"));
        var title=H(Led(Blue,8).Space(r:8),T(L("Codex 连接","Codex connections"),16,Ink,620));
        routeStamp=T("",12,Soft);observed=T("",13,Soft,400,true);routeWarning=T("",12.5,Orange,500,true);
        var actions=H(Btn(L("重新检测","Recheck"),null,async ()=>{
            if(render||Exclusive){Say(L("请等待当前操作完成","Wait for the current operation"));return;}
            var rev=revision;await Refresh(false);
            if(rev==revision&&scan!=null)await TestNow(p);
        }).Space(r:8),Btn(L("独立节点","Codex route"),"Globe",NodeDialog,true));
        var box=V(Pair(H(title.Space(r:14),routeStamp),actions),
            Pair(T(config,13.5,Ink,500,true).Space(r:8),T(latency,12.5,Soft)).Space(t:7),
            observed.Space(t:7),routeWarning.Space(t:6));
        Put(Card(box,16),14);PaintObserved();
    }
    void PaintObserved(){
        if(page!=0||observed==null||routeStamp==null||routeWarning==null)return;
        bool fresh=RouteStatus.Fresh(sampledAt,DateTime.Now,sampleFailed);
        routeStamp.Text=sampledAt==default?L("等待采样","Pending"):sampledAt.ToString("HH:mm:ss")+"  ·  3 s";
        if(totalConnections!=null)totalConnections.Text=fresh?vm.Info.Via.ToString():"—";
        foreach(var app in vm.C.Apps)
            if(appCounters.TryGetValue(app.Id,out var cell))
                cell.Text=fresh?AppCount(app,vm.Counts.GetValueOrDefault(app.Id)):L("连接状态未知","Unknown");
        var ports=byPort.GetValueOrDefault("codex");
        var c=vm.C;var a=c.Apps.First(t=>t.Id=="codex");var p=c.Resolve(a);
        observed.Text=fresh?L("最近观察   ","Observed   ")+RouteStatus.Observed(c,ports):L("连接状态未知，请重新检测","Unknown connection state. Recheck to refresh.");
        var old=switchedFrom;
        var affected=old==null?Array.Empty<string>():c.Apps.Where(t=>t.ProfileId==""&&c.Resolve(t).Port!=old.Port&&
            byPort.GetValueOrDefault(t.Id)?.ContainsKey(old.Port)==true).Select(t=>t.Name).ToArray();
        var warn=affected.Length>0?string.Join(", ",affected)+L($" 仍连接旧端口 {old!.Port}。请保存工作后自行重启应用。",$" still connected to port {old!.Port}. Save work before restarting apps."):
            ports?.Keys.Any(k=>k!=p.Port)==true?L("观察到其他代理端口，端口匹配仅供参考。","Other proxy ports observed. Matches are indicative only."):
            c.Profiles.Count(x=>x.Port==p.Port)>1?L("多个配置共用端口，无法确认协议。","Shared port. Protocol unknown."):"";
        routeWarning.Text=fresh?warn:"";routeWarning.Visibility=routeWarning.Text==""?Visibility.Collapsed:Visibility.Visible;
    }
}
public partial class Store {
    public List<Entry> RouteLog(){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="SELECT ts,message FROM events WHERE message LIKE '⇄ %' AND ts>=unixepoch()-604800 ORDER BY rowid DESC LIMIT 50";
        using var r=q.ExecuteReader();var list=new List<Entry>();
        while(r.Read())list.Add(new(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)).LocalDateTime,r.GetString(1)));
        return list;
    }
}
