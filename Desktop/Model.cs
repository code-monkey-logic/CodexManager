using Microsoft.Data.Sqlite;
using System.Text.Json;
namespace Manager;
public record Profile(string Id,string Name,int Port,string Protocol="HTTP") {
    public string Address => $"127.0.0.1:{Port}";
    public string Url => $"{Protocol.ToLowerInvariant()}://{Address}";
    public bool Valid()=>!string.IsNullOrWhiteSpace(Name)&&Name.Trim().Length is >0 and <=40 && Port is >=1 and <=65535 && Protocol is "HTTP" or "SOCKS5";
}
public record Target(string Id,string Name,string File,string ProfileId,bool Chromium=true,bool Block=false,string? NodeName=null,int NodePort=0);
public record Sample(DateTime At,int? Ms);
public record Entry(DateTime At,string Text,bool Warn=false);
public record State(bool Listening=false, int Via=0,int Other=0,int? Retry=null,int? Timeouts=null,int? Handshakes=null,
    int Covered=0,int Total=0,bool Firewall=false,bool V2=false,bool Recognized=false,int? Disconnects=null);
public class Config {
    public string Active {get;set;}="default";
    public List<Profile> Profiles {get;set;}=[new("default","v2rayN",10808)];
    public List<Target> Apps {get;set;}=[new("codex","Codex",Alias,"",true,true)];
    public string Client {get;set;}=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"v2rayN","v2rayN.exe");
    public bool? AutoProxy {get;set;}
    public string ApprovedClient {get;set;}="";
    public List<string> Priority {get;set;}=[];
    public bool FailoverEnabled {get;set;}
    public DateTime LastSwitchUtc {get;set;}
    public bool Monitoring {get;set;}
    public bool MonitorCodex {get;set;}
    public bool Tray {get;set;}=true;
    public bool Recover {get;set;}
    public bool Alerts {get;set;}=true;
    public int Interval {get;set;}=60;
    // Profiles and targets are immutable records. Only the lists need copying.
    internal Config Copy(){
        var copy=(Config)MemberwiseClone();
        copy.Profiles=[..Profiles];copy.Apps=[..Apps];copy.Priority=[..Priority];
        return copy;
    }
    internal bool RemoveApp(Target target)=>target.Id!="codex"&&Apps.Remove(target);
    public Profile Selected()=>Profiles.First(p=>p.Id==Active);
    internal int AllocatePort(Target a,IEnumerable<int> listening){
        if(a.Id=="codex")return NodeCore.Port;
        if(a.NodePort>0)return a.NodePort;
        var used=Apps.Select(x=>x.NodePort).Concat(Profiles.Select(p=>p.Port)).Concat(listening).ToHashSet();
        return Enumerable.Range(NodeCore.Port+1,1000).FirstOrDefault(x=>!used.Contains(x));
    }
    internal int DedicatedPort(Target a)=>AllocatePort(a,[]);
    public Profile Resolve(Target app)=>NodeCore.Special(app.ProfileId)?new(app.ProfileId,app.NodeName??"VLESS",DedicatedPort(app)):Profiles.FirstOrDefault(p=>p.Id==app.ProfileId)??Selected();
    public bool Valid(){
        if(Profiles==null||Apps==null||Priority==null||Client==null||ApprovedClient==null||Interval<30||
           Profiles.Any(p=>p==null||string.IsNullOrWhiteSpace(p.Id)||NodeCore.Special(p.Id)||!p.Valid()))return false;
        var ids=Profiles.Select(p=>p.Id).ToHashSet();
        return ids.Count==Profiles.Count&&ids.Contains(Active)&&Apps.All(a=>a!=null&&!string.IsNullOrWhiteSpace(a.Name)&&
            !string.IsNullOrWhiteSpace(a.Id)&&!string.IsNullOrWhiteSpace(a.File)&&(a.ProfileId==""||ids.Contains(a.ProfileId)||NodeCore.Special(a.ProfileId)&&NodeCore.Valid(a.ProfileId)&&(a.Id=="codex"||a.NodePort is >NodeCore.Port and <=18891)&&Resolve(a).Valid()&&Profiles.All(p=>p.Port!=DedicatedPort(a))))&&
            Apps.Where(a=>NodeCore.Special(a.ProfileId)).Select(DedicatedPort).Distinct().Count()==Apps.Count(a=>NodeCore.Special(a.ProfileId))&&
            Apps.Select(a=>a.Id).Distinct().Count()==Apps.Count&&Apps.Any(a=>a.Id=="codex")&&
            Priority.All(ids.Contains)&&Priority.Distinct().Count()==Priority.Count&&(!FailoverEnabled||Failover.Enabled(this));
    }
}
public partial class Store {
    public static readonly string Home=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"CodexManagerV2");
    readonly string folder;
    public string PathName(string name)=>Path.Combine(folder,name);
    public Store(string? testFolder=null){
        folder=testFolder??Home;
        Directory.CreateDirectory(folder);
        Log.Logger=new LoggerConfiguration().WriteTo.File(PathName("manager-.log"),rollingInterval:RollingInterval.Day,retainedFileCountLimit:7,shared:true).CreateLogger();
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="CREATE TABLE IF NOT EXISTS account_stats(id TEXT PRIMARY KEY, star INTEGER, ok INTEGER, ms INTEGER, failure INTEGER); CREATE TABLE IF NOT EXISTS samples(id TEXT, ts INTEGER, ms INTEGER); CREATE INDEX IF NOT EXISTS timeline ON samples(id,ts); CREATE TABLE IF NOT EXISTS events(ts INTEGER, message TEXT, warn INTEGER); DELETE FROM samples WHERE ts < unixepoch()-604800; DELETE FROM events WHERE ts < unixepoch()-604800;";
        q.ExecuteNonQuery();
        InitInbox();InitUsage();
    }
    SqliteConnection Open(){
        var db=new SqliteConnection(new SqliteConnectionStringBuilder{DataSource=PathName("history.db"),Pooling=false}.ToString());
        db.Open();return db;
    }
    public Config Read(){
        var path=PathName("settings.json");
        if(!File.Exists(path))return new();
        var cfg=JsonSerializer.Deserialize<Config>(File.ReadAllText(path));
        return cfg?.Valid()==true?cfg:throw new InvalidDataException(L("设置文件有误，请检查 ","Invalid settings file · ")+path);
    }
    public void Add(Profile p,Sample s)=>Insert("INSERT INTO samples VALUES($id,unixepoch(),$n)",NodeCore.Special(p.Id)?p.Id:p.Url,s.Ms);
    public void Add(Entry e){
        Log.Information("{Status} {Event}",e.Warn?"WARN":"INFO",e.Text);
        Insert("INSERT INTO events VALUES(unixepoch(),$id,$n)",e.Text,e.Warn?1:0);
    }
    void Insert(string sql,string value,int? code){
        using var db=Open();using var q=db.CreateCommand();q.CommandText=sql;
        q.Parameters.AddWithValue("$id",value);q.Parameters.AddWithValue("$n",(object?)code??DBNull.Value);q.ExecuteNonQuery();
    }
    public List<Entry> Entries(){
        using var db=Open();using var q=db.CreateCommand();q.CommandText="SELECT * FROM events ORDER BY rowid DESC LIMIT 200";using var r=q.ExecuteReader();
        var list=new List<Entry>();while(r.Read())list.Add(new(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)).LocalDateTime,r.GetString(1),r.GetBoolean(2)));return list;
    }
    public Dictionary<string,Sample> LatestSamples(){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="SELECT id,ts,ms FROM samples WHERE rowid IN (SELECT max(rowid) FROM samples GROUP BY id)";
        using var r=q.ExecuteReader();var result=new Dictionary<string,Sample>();
        while(r.Read())result[r.GetString(0)]=new(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(1)).LocalDateTime,r.IsDBNull(2)?null:r.GetInt32(2));
        return result;
    }
    public List<Sample> Samples(Profile p){
        using var db=Open();using var q=db.CreateCommand();q.CommandText="SELECT ts,ms FROM samples WHERE id=$id AND ts>=unixepoch()-604800 ORDER BY ts,rowid";q.Parameters.AddWithValue("$id",NodeCore.Special(p.Id)?p.Id:p.Url);
        using var r=q.ExecuteReader();var list=new List<Sample>();while(r.Read())list.Add(new(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)).LocalDateTime,r.IsDBNull(1)?null:r.GetInt32(1)));return list;
    }
}
public partial class Dashboard : ObservableObject {
    public static string[] Pages=>[L("控制中心","Control Center"),L("应用管理","Apps"),L("代理配置","Proxies"),L("网络监控","Network"),L("安全防护","Protection"),L("连接诊断","Diagnostics"),L("运行日志","Activity"),L("设置","Settings"),L("AI 服务","AI services"),L("通知中心","Notifications")];
    [ObservableProperty] public partial string Title {get;set;}=Pages[0];
    public bool Demo;
    public Config C=new();
    public State Info=new();
    public List<Sample> Data=[];
    public List<Entry> Feed=[];
    public HashSet<string> Running=[];
    public Dictionary<string,int> Counts=[];
    public Profile Current=>C.Selected();
    public string Protection=>Info.Total==0?L("未配置","Unconfigured"):Info.Firewall&&Info.Covered==Info.Total?L("已启用","Enabled"):Info.Covered==0||!Info.Firewall?L("未启用","Disabled"):L("部分启用","Partial");
    public bool Protected=>Info.Total>0&&Info.Firewall&&Info.Covered==Info.Total;
    public int? Last=>Data.LastOrDefault() is Sample s && s.At>DateTime.Now.AddMinutes(-5) ? s.Ms:null;
    public string Health=>!Info.Listening?L("代理未就绪","Proxy offline"):Last!=null?L("代理已连接","Proxy connected"):Data.LastOrDefault() is Sample s && s.At>DateTime.Now.AddMinutes(-5)?L("接口未响应","No API response"):L("代理已监听","Proxy listening");
    public void Preview(){
        Demo=true; C=new(){Monitoring=true,FailoverEnabled=true,Priority=["default","clash","local"]};
        C.Profiles.AddRange([new("clash","Clash Verge",7890),new("local",L("本地 SOCKS","Local SOCKS"),10809,"SOCKS5")]);
        C.Apps.AddRange([new("vscode","Visual Studio Code",@"Applications\Code.exe","",true,true),new("chrome","Google Chrome",@"Applications\Chrome.exe","clash"),new("claude","Claude",@"Applications\Claude.exe","")]);
        Running=["codex","vscode","chrome"];Counts=new(){{"codex",7},{"vscode",3},{"chrome",2}};
        Info=new(true,12,0,2,0,14,4,4,true,true,true);
        var now=DateTime.Now;Data=[];var rand=new Random(152);
        int[] values=[78,79,85,80,81,90,98,93,95,83,79,74,82,84,88,92,85,84,99,114,118,108,92,86,82,91,95,90,76,71,75,77,89,96,91,87,90,100,106,100,95,87,83,80,75,81,80,86];
        for(int i=336;i>0;i--)Data.Add(new(now.AddMinutes(-i*30),rand.Next(58,145)));
        for(int i=180;i>15;i--)Data.Add(new(now.AddMinutes(-i),rand.Next(63,130)));
        for(int i=0;i<values.Length;i++)Data.Add(new(now.AddSeconds(-900+i*900d/(values.Length-1)),values[i]));
        Feed=[new(now,L("v2rayN 接口探测成功，耗时 86 ms","v2rayN probe passed in 86 ms")),new(now.AddMinutes(-1),L("Codex 已建立 WebSocket 连接","Codex WebSocket connected")),new(now.AddMinutes(-3),L("Google Chrome 已启动","Google Chrome started")),new(now.AddMinutes(-6),L("检测到 2 次请求重试","2 retries detected"),true),new(now.AddMinutes(-7),L("Visual Studio Code 已启动","Visual Studio Code started")),new(now.AddMinutes(-12),L("防直连规则检查通过","Protection checks passed")),new(now.AddMinutes(-15),L("已切换至 v2rayN","Switched to v2rayN"))];
    }
}
