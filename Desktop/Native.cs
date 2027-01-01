using System.Net;
using System.Net.Http;
using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
namespace Manager;
public record Socket(int Pid,bool Listening,IPAddress Address,int Port);
public record Scan(State Info,HashSet<string> Running,Dictionary<string,int> Counts,List<int> Ports,List<string> Paths,HashSet<string> Rules){
    public HashSet<int> Listeners {get;init;}=[];
    public Dictionary<string,HashSet<int>> Pids {get;init;}=new();
    public Dictionary<string,Dictionary<int,int>> ByPort {get;init;}=new();
    public Dictionary<string,Traffic> Details {get;init;}=new();
}
public static class Native {
    public static readonly string Alias=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"Microsoft\WindowsApps\chatgpt-desktop.exe");
    public const string Range="0.0.0.0-126.255.255.255,128.0.0.0-255.255.255.255,::2-ffff:ffff:ffff:ffff:ffff:ffff:ffff:ffff";
    public const string Prefix="Codex Manager v2: ";
    public const string Legacy="Codex-v2rayN prevent direct: ";
    [DllImport("iphlpapi.dll")] static extern uint GetExtendedTcpTable(IntPtr buffer,ref int size,bool sort,int family,int kind,int reserved);
    public static int Port(int value)=>((value&255)<<8)|((value>>8)&255);
    public static List<Socket> Connections(){
        var result=new List<Socket>();
        foreach(bool v6 in new[]{false,true}){
            int n=0;int family=v6?23:2;
            GetExtendedTcpTable(IntPtr.Zero,ref n,false,family,5,0);
            for(int retry=0;retry<3;retry++){
                n+=8192;
                var mem=Marshal.AllocHGlobal(n);
                try{
                    uint code=GetExtendedTcpTable(mem,ref n,false,family,5,0);
                    if(code==122)continue;
                    if(code!=0)throw new IOException(L("无法读取本机 TCP 表。","Cannot read the local TCP table."));
                    int count=Marshal.ReadInt32(mem);
                    for(int j=0;j<count;j++){
                        var ptr=IntPtr.Add(mem,4+j*(v6?56:24));
                        int Read(int offset)=>Marshal.ReadInt32(ptr,offset);
                        int state=Read(v6?48:0);
                        if(state!=2&&state!=5)continue;
                        bool listener=state==2;
                        var data=new byte[v6?16:4];
                        Marshal.Copy(IntPtr.Add(ptr,v6?(listener?0:24):(listener?4:12)),data,0,data.Length);
                        var addr=new IPAddress(data);
                        result.Add(new(Read(v6?52:20),listener,addr.IsIPv4MappedToIPv6?addr.MapToIPv4():addr,
                            Port(Read(v6?(listener?20:44):(listener?8:16)))));
                    }
                    break;
                }finally{Marshal.FreeHGlobal(mem);}
            }
        }
        return result;
    }
    static (int?,int?,int?,int?) Events(){
        try{
            var dir=Environment.GetEnvironmentVariable("CODEX_HOME")??Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".codex");
            var file=Directory.GetFiles(dir,"logs_*.sqlite").OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
            if(file==null)return (null,null,null,null);
            using var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=file,Mode=SqliteOpenMode.ReadOnly,Pooling=false,DefaultTimeout=1}.ToString());
            db.Open();using var q=db.CreateCommand();
            q.CommandText=@"SELECT COALESCE(sum(target='codex_core::responses_retry' AND level IN ('WARN','ERROR')),0),
                COALESCE(sum(target='codex_core::responses_retry' AND level IN ('WARN','ERROR') AND feedback_log_body LIKE '%request_timeout%'),0),
                COALESCE(sum(target='codex_api::endpoint::responses_websocket' AND feedback_log_body LIKE '%successfully connected%status=101%'),0),
                COALESCE(sum(target='codex_api::endpoint::responses_websocket' AND level IN ('WARN','ERROR') AND
                    (feedback_log_body LIKE '%disconnect%' OR feedback_log_body LIKE '%connection closed%' OR feedback_log_body LIKE '%reset by peer%')),0)
                FROM logs WHERE ts>=unixepoch()-900 AND target IN ('codex_api::endpoint::responses_websocket','codex_core::responses_retry')";
            using var r=q.ExecuteReader();if(r.Read())return (r.GetInt32(0),r.GetInt32(1),r.GetInt32(2),r.GetInt32(3));
        }catch(Exception e){Log.Debug("Statistics unavailable {Type}",e.GetType().Name);}
        return (null,null,null,null);
    }
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagesByPackageFamily(string family,ref uint count,[Out] IntPtr[]? names,ref uint length,IntPtr buffer);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern int GetPackagePathByFullName(string name,ref uint size,System.Text.StringBuilder? path);
    internal static List<string> PackageDirectories(string family){
        const int MoreData=122;
        var result=new List<string>();
        for(int attempt=0;attempt<3;attempt++){
            uint count=0,length=0;
            if(GetPackagesByPackageFamily(family,ref count,null,ref length,IntPtr.Zero)!=MoreData||count==0||length==0)break;
            var names=new IntPtr[count];
            var buffer=Marshal.AllocHGlobal(checked((int)length*2));
            try{
                int status=GetPackagesByPackageFamily(family,ref count,names,ref length,buffer);
                if(status==MoreData)continue;
                if(status!=0)break;
                for(int i=0;i<count;i++){
                    var name=Marshal.PtrToStringUni(names[i]);uint size=0;
                    if(string.IsNullOrEmpty(name)||GetPackagePathByFullName(name,ref size,null)!=MoreData)continue;
                    var dir=new System.Text.StringBuilder(checked((int)size));
                    if(GetPackagePathByFullName(name,ref size,dir)==0&&Path.IsPathFullyQualified(dir.ToString()))result.Add(dir.ToString());
                }
                break;
            }finally{Marshal.FreeHGlobal(buffer);}
        }
        return result;
    }
    public static IEnumerable<string> ProtectedFiles(string file){
        yield return file;
        if(!Path.GetFileName(file).Equals("Antigravity.exe",StringComparison.OrdinalIgnoreCase))yield break;
        foreach(var name in new[]{"language_server.exe","agy-desktop-helper.exe","agy-desktop-rtc.exe"}){
            var helper=Path.Combine(Path.GetDirectoryName(file)!, "resources","bin",name);
            if(File.Exists(helper))yield return helper;
        }
    }
    public static List<string> CodexPaths(){
        var result=new List<string>();
        try{
            foreach(var package in PackageDirectories("OpenAI.Codex_2p2nqsd0c76g0")){
                var dir=Path.Combine(package,"app");
                foreach(string name in new[]{"ChatGPT.exe","Codex.exe"})if(File.Exists(Path.Combine(dir,name)))result.Add(Path.Combine(dir,name));
            }
        }catch{}
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),@"OpenAI\Codex\bin");
        if(Directory.Exists(root))result.AddRange(Directory.GetFiles(root,"codex.exe",SearchOption.AllDirectories));
        return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    static dynamic Policy()=>Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FwPolicy2")!)!;
    static bool CheckRule(dynamic policy,string name,string path){
        try{
            dynamic r=policy.Rules.Item(name+path);
            return r.Enabled&&r.Action==0&&r.Direction==2&&(r.Profiles&7)==7&&r.Protocol==256&&r.InterfaceTypes=="All"
                &&string.Equals((string)r.ApplicationName,path,StringComparison.OrdinalIgnoreCase)
                &&new HashSet<string>(((string)r.RemoteAddresses).Split(','),StringComparer.OrdinalIgnoreCase).SetEquals(Range.Split(','));
        }catch{return false;}
    }
    public static bool Ready(string path) {
        dynamic p=Policy();return Enabled(p)&&(CheckRule(p,Prefix,path)||CheckRule(p,Legacy,path));
    }
    static bool Enabled(dynamic p)=>p.LocalPolicyModifyState==0&&p.FirewallEnabled[1]&&p.FirewallEnabled[2]&&p.FirewallEnabled[4];
    public static int InstallCodexRules(){
        var files=CodexPaths();
        if(!Complete(files)||!Enabled(Policy()))return 5;
        var missing=files.Where(f=>!Ready(f)).ToArray();
        if(missing.Length==0)return 0;
        if(MessageBox.Show(L("为以下程序阻止非回环出站连接（含局域网），退出管理器后仍生效。只能通过本机代理联网。是否继续？\n\n","Block non-loopback outbound connections including LAN for these apps? Rules stay active after Manager exits. Apps will need a local proxy.\n\n")+string.Join("\n",missing),L("Codex Manager · Windows 防火墙","Codex Manager · Windows Firewall"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 3;
        foreach(var file in missing)if(RuleTool(file,false,true)!=0)return 6;
        return files.All(Ready)?0:6;
    }
    public static bool Complete(IEnumerable<string> files)=>new[]{"ChatGPT.exe","Codex.exe"}.All(name=>files.Any(f=>Path.GetFileName(f).Equals(name,StringComparison.OrdinalIgnoreCase)));
    public static int RuleTool(string path,bool remove,bool batch=false){
        if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase)||(!remove&&!File.Exists(path)))return 2;
        var verb=remove?L("移除本管理器创建的阻止规则","Remove blocking rules created by Manager"):L("阻止下列程序直连外网，仅保留本机回环连接","Only allow loopback traffic for the following apps");
        if(!batch&&MessageBox.Show(verb+"？\n\n"+path+L("\n\n这将影响该路径下程序的所有实例。","\n\nAll instances at this path will be affected."),L("Codex Manager · Windows 防火墙","Codex Manager · Windows Firewall"),MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No)!=MessageBoxResult.Yes)return 3;
        dynamic p=Policy();
        if(remove){
            dynamic current=p.Rules.Item(Prefix+path);
            if(current.Grouping!="CodexManagerV2"||!string.Equals((string)current.ApplicationName,path,StringComparison.OrdinalIgnoreCase))return 4;
            p.Rules.Remove(Prefix+path);return 0;
        }
        if(!Enabled(p))return 5;
        if(Ready(path))return 0;
        dynamic rule=Activator.CreateInstance(Type.GetTypeFromProgID("HNetCfg.FWRule")!)!;
        rule.Name=Prefix+path;rule.Grouping="CodexManagerV2";rule.ApplicationName=path;rule.Direction=2;rule.Action=0;rule.Protocol=256;
        rule.RemoteAddresses=Range;rule.InterfaceTypes="All";rule.Profiles=7;rule.Enabled=true;
        p.Rules.Add(rule);return Ready(path)?0:6;
    }
    public static Scan Inspect(Config cfg){
        var rows=Connections();
        var procs=ProcessSnapshot.Read(cfg,out var owners);
        var parents=procs.Where(p=>p.Name=="v2rayn.exe").Select(p=>p.Id).ToHashSet();
        var listen=rows.Where(s=>s.Listening&&(s.Address.Equals(IPAddress.Loopback)||s.Address.Equals(IPAddress.Any))).ToList();
        var ports=ProxyDiscovery.Candidates(listen.Where(s=>!NodeCore.Private(s)),owners,cfg.Selected().Port).Select(s=>s.Port).Distinct().ToList();
        var running=new HashSet<string>();
        var pids=new Dictionary<string,HashSet<int>>();
        var paths=CodexPaths();var applied=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var app in cfg.Apps){
            var ids=procs.Where(p=>app.Id=="codex"?p.Name=="chatgpt.exe":p.Path.Length>0&&p.Path.Equals(app.File,StringComparison.OrdinalIgnoreCase)).Select(p=>p.Id).ToHashSet();
            if(ids.Count>0)running.Add(app.Id);
            if(app.Id=="codex")ids.UnionWith(procs.Where(p=>p.Name=="codex.exe"&&ids.Contains(p.Parent)).Select(p=>p.Id).ToArray());
            pids[app.Id]=ids;
            if(app.Block&&app.Id!="codex")paths.AddRange(ProtectedFiles(app.File));
        }
        var observed=new Dictionary<string,Dictionary<int,int>>();
        var details=TrafficMeter.Read(cfg,pids,rows,observed);
        var counts=details.ToDictionary(t=>t.Key,t=>t.Value.Configured);
        var outside=details.Values.Sum(x=>x.External);
        bool enabled=false;
        try{
            dynamic policy=Policy();enabled=Enabled(policy);
            foreach(var file in paths)if(CheckRule(policy,Prefix,file)||CheckRule(policy,Legacy,file))applied.Add(file);
        }catch{}
        var (retry,timeout,ws,drops)=Events();int port=cfg.Selected().Port;
        bool missing=!paths.Any(s=>s.EndsWith(@"\ChatGPT.exe",StringComparison.OrdinalIgnoreCase))||!paths.Any(s=>s.EndsWith(@"\codex.exe",StringComparison.OrdinalIgnoreCase));
        return new(new(listen.Any(r=>r.Port==port),counts.Values.Sum(),outside,retry,timeout,ws,applied.Count,paths.Count+(missing?1:0),enabled,parents.Count>0,ports.Contains(port),drops),running,counts,ports,paths,applied){Pids=pids,Listeners=listen.Select(x=>x.Port).ToHashSet(),Details=details,ByPort=observed};
    }
    public static bool OwnRule(string file){try{return CheckRule(Policy(),Prefix,file);}catch{return false;}}
    public static bool Listening(int port)=>Connections().Any(r=>r.Listening&&r.Port==port&&(r.Address.Equals(IPAddress.Loopback)||r.Address.Equals(IPAddress.Any)));
    public static async Task<(int? Ms,string Note)> Probe(Profile p,CancellationToken cancel=default){
        try{
            using var client=new HttpClient(new SocketsHttpHandler{Proxy=new WebProxy(p.Url,false),UseProxy=true,AllowAutoRedirect=false}){Timeout=TimeSpan.FromSeconds(7)};
            var sw=Stopwatch.StartNew();using var res=await client.GetAsync("https://chatgpt.com/backend-api/codex/responses",HttpCompletionOption.ResponseHeadersRead,cancel);
            int status=(int)res.StatusCode;
            return status is 200 or 400 or 401 or 405 ? ((int)sw.ElapsedMilliseconds,L($"HTTP {status} · 接口可达",$"HTTP {status} · API reachable")): (null,L($"HTTP {status} · 未确认接口可达",$"HTTP {status} · API unconfirmed"));
        }catch(OperationCanceledException){return (null,L("请求超时","Timed out"));}catch(HttpRequestException ex){return (null,L("连接失败 · ","Connection failed · ")+ex.HttpRequestError);}
    }
    public static ProcessStartInfo LaunchInfo(Target app,Profile p){
        if(!p.Valid())throw new ArgumentException(L("配置无效","Invalid settings"));
        var info=new ProcessStartInfo(app.File){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(app.File)??AppContext.BaseDirectory};
        if(app.Chromium)info.ArgumentList.Add("--proxy-server="+p.Url);
        foreach(var name in new[]{"HTTP_PROXY","HTTPS_PROXY","ALL_PROXY"}) info.Environment[name]=p.Url;
        info.Environment["NO_PROXY"]="localhost,127.0.0.1,::1";
        TerminalProxy.Apply(info,app,p);
        return info;
    }
}
