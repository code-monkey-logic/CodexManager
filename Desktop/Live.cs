using System.Net;
using System.Windows.Threading;
namespace Manager;

public record Traffic(int Configured,int OtherProxy,int External);
public static class TrafficMeter {
    public static Dictionary<string,Traffic> Read(Config cfg,Dictionary<string,HashSet<int>> processes,IEnumerable<Socket> sockets,Dictionary<string,Dictionary<int,int>>? details=null){
        var peers=sockets.Where(s=>!s.Listening).ToLookup(s=>s.Pid);
        var ports=cfg.Profiles.Select(p=>p.Port).ToHashSet();
        foreach(var a in cfg.Apps)ports.Add(cfg.Resolve(a).Port);
        var result=new Dictionary<string,Traffic>();
        foreach(var app in cfg.Apps){
            var counts=new Dictionary<int,int>();
            int matched=0,other=0,external=0;
            int expected=cfg.Resolve(app).Port;
            if(processes.TryGetValue(app.Id,out var ids))
                foreach(var id in ids)foreach(var s in peers[id]){
                    if(IPAddress.IsLoopback(s.Address)){
                        if(ports.Contains(s.Port))counts[s.Port]=counts.GetValueOrDefault(s.Port)+1;
                        if(s.Port==expected)matched++;
                        else if(ports.Contains(s.Port))other++;
                    }else if(s.Port==443)external++;
                }
            if(details!=null)details[app.Id]=counts;
            result[app.Id]=new(matched,other,external);
        }
        return result;
    }
}
public partial class Shell {
    readonly DispatcherTimer liveTimer=new(){Interval=TimeSpan.FromSeconds(3)};
    readonly Dictionary<string,TextBlock> liveRows=new();
    TextBlock? stamp,liveTotals;
    DateTime sampledAt;
    bool sampling;
    Dictionary<string,Traffic> traffic=new();
    void WatchLive(){
        liveTimer.Tick+=async (_,_)=>{
            if(!CanPaint||Overlay.IsVisible)return;
            PaintCooldown();PaintObserved();
            if(page==3&&stamp!=null&&!RouteStatus.Fresh(sampledAt,DateTime.Now,sampleFailed)){
                stamp.Text=L("数据过期 · 状态未知","Stale data · unknown");
                if(liveTotals!=null)liveTotals.Text="—";
                foreach(var cell in liveRows.Values)cell.Text="—";
            }
            if(page==3)_=SampleRate();
            await SampleTraffic();
        };
        liveTimer.Start();
    }
    async Task SampleTraffic(){
        if(render||page is not (3 or 0)||!IsVisible||WindowState==WindowState.Minimized||sampling||busy||scan==null)return;
        sampling=true;
        var current=scan;int rev=revision;
        try{
            var sockets=await Task.Run(Connections);
            if(current!=scan||rev!=revision||page is not (3 or 0))return;
            byPort=new();traffic=TrafficMeter.Read(vm.C,scan.Pids,sockets,byPort);sampledAt=DateTime.Now;sampleFailed=false;
            vm.Counts=traffic.ToDictionary(t=>t.Key,t=>t.Value.Configured);
            vm.Info=vm.Info with{Via=vm.Counts.Values.Sum(),Other=traffic.Values.Sum(t=>t.External)};
            PaintObserved();
            if(page==3)PaintTraffic();
        }catch{sampleFailed=true;PaintObserved();if(stamp!=null)stamp.Text=L("采样失败 · 保留上次数据","Sample failed · showing previous data");}
        finally{sampling=false;}
    }
    void PaintTraffic(){
        if(stamp==null||liveTotals==null)return;
        stamp.Text=sampleFailed?L("采样失败，状态未知","Sample failed · unknown"):sampledAt==default?L("等待采样","Waiting for data"):L($"{sampledAt:HH:mm:ss}  ·  每 3 秒",$"{sampledAt:HH:mm:ss}  ·  every 3 s");
        int sum=0,other=0,ext=0;
        foreach(var (id,label) in liveRows){
            if(!traffic.TryGetValue(id,out var n)){label.Text="—";continue;}
            label.Text=$"{n.Configured}    /    {n.OtherProxy}    /    {n.External}";
            label.Foreground=B(n.OtherProxy>0||n.External>0?Orange:Ink);
            sum+=n.Configured;other+=n.OtherProxy;ext+=n.External;
        }
        liveTotals.Text=L($"当前代理 {sum}    ·    其他已配置代理 {other}    ·    远端 TCP 443 {ext}",$"Current {sum}    ·    Other proxies {other}    ·    Remote TCP 443 {ext}");
    }
    void LivePanel(){
        stamp=T("",12.5,Soft);liveTotals=T("",13,Soft,450,true);
        var group=V(Pair(H(Led(Green,8).Space(r:9),T(L("实时连接","Live connections"),17,Ink,620)),stamp),liveTotals.Space(t:9));
        liveRows.Clear();
        foreach(var app in vm.C.Apps.OrderByDescending(a=>vm.Running.Contains(a.Id))){
            if(!vm.Running.Contains(app.Id)&&app.Id!="codex")continue;
            var p=vm.C.Resolve(app);
            var detail=T("",14,Ink,550);liveRows[app.Id]=detail;
            group.Children.Add(Rule().Space(t:11,b:11));
            var caption=T($"{app.Name}   ·   {p.Name}  {p.Port}"+(app.ProfileId!=""?L("   ·   固定","   ·   Pinned"):"")+(vm.Running.Contains(app.Id)?"":L("   ·   未运行","   ·   Stopped")),13.5,Ink,500);
            group.Children.Add(Pair(caption,detail));
        }
        group.Children.Add(T(L("每行按上方顺序显示连接数。进程每 15 秒刷新，端口匹配不能证明所有流量的路径。","Counts follow the order above. Processes refresh every 15 s. Port matches cannot confirm all traffic routes."),12.5,Soft,400,true).Space(t:13));
        PaintTraffic();
        if(!RouteStatus.Fresh(sampledAt,DateTime.Now,sampleFailed)){
            liveTotals.Text="—";
            foreach(var cell in liveRows.Values)cell.Text="—";
        }
        Put(Card(group,18));
    }
}
