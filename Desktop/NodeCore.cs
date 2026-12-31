using Microsoft.Data.Sqlite;
using System.Text.Json;
using System.Net;

namespace Manager;

internal record NodeChoice(string Id,string Name);
internal sealed class NodeCore : IDisposable {
    internal const int Port=17891;
    internal static bool Special(string? id)=>id?.StartsWith("node:",StringComparison.Ordinal)==true;
    internal static bool Valid(string id)=>Special(id)&&id.Length is >5 and <=35&&id[5..].All(char.IsAsciiDigit);
    internal static string Root(string client){
        var roots=new[]{Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")};
        return FindRoot(client,Installed(),roots.Concat(DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed).Select(d=>d.Name)));
    }
    static IEnumerable<string> Installed(){
        var processes=Process.GetProcessesByName("v2rayN");
        try{
            foreach(var proc in processes){
                string? path=null;
                try{path=proc.MainModule?.FileName;}catch{}
                if(path!=null)yield return path;
            }
        }finally{foreach(var proc in processes)proc.Dispose();}
    }
    internal static string FindRoot(string client,IEnumerable<string> running,IEnumerable<string> roots){
        var typical=roots.SelectMany(root=>new[]{"v2rayN","v2rayN-windows-64","v2rayN-windows-64-SelfContained"}
            .Select(folder=>Path.Combine(root,folder,"v2rayN.exe")));
        foreach(var path in running.Prepend(client).Concat(typical)){
            if(!string.Equals(Path.GetFileName(path),"v2rayN.exe",StringComparison.OrdinalIgnoreCase)||!ProxyDiscovery.CanStart(path))continue;
            var root=Path.GetDirectoryName(path)!;
            if(File.Exists(Path.Combine(root,"guiConfigs","guiNDB.db")))return root;
        }
        throw new DirectoryNotFoundException();
    }
    internal static string Binary(string root)=>Path.Combine(root,"bin","xray","xray.exe");
    static SqliteConnection Open(string root){
        var db=new SqliteConnection(new SqliteConnectionStringBuilder{
            DataSource=Path.Combine(root,"guiConfigs","guiNDB.db"),Mode=SqliteOpenMode.ReadOnly,Pooling=false,DefaultTimeout=2
        }.ToString());
        db.Open();return db;
    }
    const string Filter=" FROM ProfileItem WHERE ConfigType=5 AND Network IN ('raw','tcp') AND StreamSecurity='reality' AND coalesce(Finalmask,'')='' AND coalesce(HeaderType,'') IN ('','none')";
    internal static List<NodeChoice> List(string root){
        using var db=Open(root);using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT IndexId,Remarks"+Filter+" ORDER BY Remarks";
        using var r=cmd.ExecuteReader();var result=new List<NodeChoice>();
        while(r.Read()){
            string id="node:"+r.GetString(0);
            if(!Valid(id))continue;
            string name=r.IsDBNull(1)?"":new string(r.GetString(1).Where(c=>!char.IsControl(c)).Take(36).ToArray()).Trim();
            result.Add(new(id,name.Length==0?"VLESS "+(result.Count+1):name));
        }
        return result;
    }
    internal static string ConfigText(string root,string id,int port){
        if(!Valid(id))throw new InvalidDataException();
        using var db=Open(root);using var cmd=db.CreateCommand();
        cmd.CommandText="SELECT Address,Port,Password,Sni,Fingerprint,PublicKey,ShortId,SpiderX,Mldsa65Verify,ProtoExtra"+Filter+" AND IndexId=$id";
        cmd.Parameters.AddWithValue("$id",id[5..]);
        using var r=cmd.ExecuteReader();if(!r.Read())throw new InvalidDataException();
        string Read(int i)=>r.IsDBNull(i)?"":r.GetString(i);
        using var extra=JsonDocument.Parse(Read(9));
        var flow=extra.RootElement.GetProperty("Flow").GetString();
        if(flow is not ("" or "xtls-rprx-vision")||extra.RootElement.GetProperty("VlessEncryption").GetString()!="none"||
            !Guid.TryParse(Read(2),out _)||Read(3)==""||Read(5)==""||r.GetInt32(1) is <1 or >65535)throw new InvalidDataException();
        var reality=new {serverName=Read(3),fingerprint=Read(4),publicKey=Read(5),shortId=Read(6),spiderX=Read(7),mldsa65Verify=Read(8)};
        var outbound=new {protocol="vless",settings=new {address=Read(0),port=r.GetInt32(1),id=Read(2),encryption="none",flow},
            streamSettings=new {network="raw",security="reality",realitySettings=reality}};
        return JsonSerializer.Serialize(new {log=new {loglevel="none"},inbounds=new[]{new {listen="127.0.0.1",port,protocol="http"}},outbounds=new[]{outbound}});
    }
    static readonly System.Collections.Concurrent.ConcurrentDictionary<int,int> privatePorts=new();
    internal static bool Private(Socket s)=>s.Port==Port||privatePorts.TryGetValue(s.Port,out var pid)&&pid==s.Pid;
    internal int LocalPort {get;}
    internal NodeCore(int port=Port){LocalPort=port;}
    Process? child;
    string? selected;
    internal bool Owns(string id)=>child is {HasExited:false}&&selected==id&&Connections().Any(s=>s.Listening&&s.Pid==child.Id&&s.Port==LocalPort&&s.Address.Equals(IPAddress.Loopback));
    internal bool Active=>child is {HasExited:false};
    internal async Task Start(string root,string id){
        if(Owns(id))return;
        if(Active||Listening(LocalPort))throw new IOException();
        Dispose();
        var config=ConfigText(root,id,LocalPort);
        var file=Binary(root);
        var info=new ProcessStartInfo(file,"run -config stdin:"){WorkingDirectory=Path.GetDirectoryName(file)!,UseShellExecute=false,CreateNoWindow=true,
            RedirectStandardInput=true,RedirectStandardError=true,RedirectStandardOutput=true,StandardInputEncoding=new System.Text.UTF8Encoding(false)};
        child=Process.Start(info)??throw new IOException();
        try{
            privatePorts[LocalPort]=child.Id;selected=id;
            child.BeginOutputReadLine();child.BeginErrorReadLine();
            await child.StandardInput.WriteAsync(config);child.StandardInput.Close();
            for(int i=0;i<50&&Active;i++){await Task.Delay(80);if(Owns(id))return;}
            throw new IOException();
        }catch{Dispose();throw;}
    }
    public void Dispose(){
        if(child==null)return;
        try{if(!child.HasExited){child.Kill();child.WaitForExit(1500);}}catch(InvalidOperationException){}
        privatePorts.TryRemove(new KeyValuePair<int,int>(LocalPort,child.Id));child.Dispose();child=null;selected=null;
    }
}
