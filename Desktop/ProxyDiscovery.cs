using System.Net;
namespace Manager;

public record Candidate(string Family,int Port);
public static class ProxyDiscovery {
    public static string? Family(string file)=>Path.GetFileNameWithoutExtension(file).ToLowerInvariant() switch {
        "v2rayn" or "xray" or "v2ray" or "sing-box"=>"v2rayN",
        "clash" or "clash-win64" or "clash-verge" or "clash for windows" or "clashmeta" or "clash-meta" or "clash-nyanpasu"=>"Clash",
        "mihomo" or "verge-mihomo" or "mihomo-windows-amd64" or "mihomo-party"=>"Mihomo",
        _=>null
    };
    static readonly string[] Programs=["v2rayN","clash-verge","Clash for Windows","clash-nyanpasu","mihomo-party","mihomo","clash"];
    public static bool CanStart(string path)=>File.Exists(path)&&Path.IsPathFullyQualified(path)&&!path.StartsWith(@"\\")&&
        Programs.Any(n=>Path.GetFileName(path).Equals(n+".exe",StringComparison.OrdinalIgnoreCase));
    public static string Client(string current,string[] roots){
        if(CanStart(current))return current;
        foreach(var name in Programs)
            foreach(var proc in Process.GetProcessesByName(name))using(proc){
                try{if(proc.MainModule?.FileName is string file&&CanStart(file))return file;}catch{}
            }
        foreach(var root in roots.Concat(DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed).Select(d=>d.Name)))
            foreach(var path in new[]{@"v2rayN\v2rayN.exe",@"v2rayN-windows-64\v2rayN.exe",@"v2rayN-windows-64-SelfContained\v2rayN.exe",
                @"Clash Verge\clash-verge.exe",@"Clash Verge Rev\clash-verge.exe",@"Clash for Windows\Clash for Windows.exe",
                @"Clash Nyanpasu\clash-nyanpasu.exe",@"Mihomo Party\mihomo-party.exe",@"mihomo\mihomo.exe",@"Clash\clash.exe"})
                if(File.Exists(Path.Combine(root,path)))return Path.Combine(root,path);
        return "";
    }
    public static List<Candidate> Candidates(IEnumerable<Socket> sockets,Dictionary<int,string> owners,int preferred){
        return sockets.Where(s=>s.Listening&&(s.Address.Equals(IPAddress.Loopback)||s.Address.Equals(IPAddress.Any))&&owners.ContainsKey(s.Pid))
            .Select(s=>new Candidate(owners[s.Pid],s.Port)).Distinct()
            .OrderBy(x=>x.Port==preferred?0:x.Port is 10808 or 7890 or 7897 or 7891 or 10809?1:2).ThenBy(x=>x.Port).Take(12).ToList();
    }
    public static List<Candidate> Running(int preferred){
        var owners=new Dictionary<int,string>();
        foreach(var proc in Process.GetProcesses())using(proc){
            try{if(Family(proc.ProcessName+".exe") is string name)owners[proc.Id]=name;}catch{}
        }
        return Candidates(Connections().Where(s=>!NodeCore.Private(s)),owners,preferred);
    }
    public static bool Automatic(Config c,Profile p)=>!c.Apps.Any(a=>a.ProfileId==p.Id)&&!Failover.Enabled(c)&&p.Id=="default"&&(c.AutoProxy??(p==new Profile("default","v2rayN",10808)));
    public static async Task<Profile?> Select(Profile current,List<Candidate> candidates,Func<Profile,CancellationToken,Task<bool>> test,CancellationToken ct){
        using var stop=CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var gate=new SemaphoreSlim(3);
        async Task<Profile?> Try(Candidate item){
            try{
                await gate.WaitAsync(stop.Token);
                try{
                    foreach(var protocol in new[]{current.Protocol,current.Protocol=="HTTP"?"SOCKS5":"HTTP"}){
                        var p=new Profile(current.Id,item.Family,item.Port,protocol);
                        using var attempt=CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
                        attempt.CancelAfter(TimeSpan.FromSeconds(3));
                        if(await test(p,attempt.Token))return p;
                    }
                }finally{gate.Release();}
            }catch(OperationCanceledException){}
            return null;
        }
        if(candidates.Count>0&&candidates[0].Port==current.Port){
            var preferred=await Try(candidates[0]);
            if(preferred!=null)return preferred;
            candidates=candidates.Skip(1).ToList();
        }
        var pending=candidates.Select(Try).ToList();
        while(pending.Count>0){
            var task=await Task.WhenAny(pending);
            pending.Remove(task);
            if(await task is Profile found){
                stop.Cancel();await Task.WhenAll(pending);return found;
            }
        }
        return null;
    }
    public static async Task<Profile?> Detect(Profile p){
        var ports=await Task.Run(()=>Running(p.Port));
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(13));
        return await Select(p,ports,async (profile,ct)=>(await Probe(profile,ct)).Ms!=null,timeout.Token);
    }
}
