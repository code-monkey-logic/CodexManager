using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Manager;
public record Release(Version Version,string Url,string Hash,long Size);
public static class Updates {
    const string Repo="code-monkey-logic/CodexManager";
    public static Version Current=>Version.Parse(typeof(Updates).Assembly.GetName().Version!.ToString(3));

    public static Release? Parse(string json,Version current){
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var tag=root.GetProperty("tag_name").GetString()??"";
        if(!Regex.IsMatch(tag,@"\Av[0-9]+\.[0-9]+\.[0-9]+\z")||root.GetProperty("draft").GetBoolean()||root.GetProperty("prerelease").GetBoolean())
            throw new InvalidDataException(L("发布版本无效","Invalid release"));
        var v=Version.Parse(tag[1..]);
        if(v<=current)return null;
        var url=$"https://github.com/{Repo}/releases/download/{tag}/CodexManager.exe";
        foreach(var a in root.GetProperty("assets").EnumerateArray()){
            if(a.GetProperty("browser_download_url").GetString()!=url)continue;
            long size=a.GetProperty("size").GetInt64();
            string hash=a.GetProperty("digest").GetString()??"";
            if(size is >0 and <300000000 && Regex.IsMatch(hash,@"\Asha256:[a-fA-F0-9]{64}\z"))
                return new(v,url,hash[7..],size);
        }
        throw new InvalidDataException(L("未找到含有效校验值的 Windows 版本","No Windows build with a valid checksum"));
    }
    static HttpClient Client(Profile p){
        var handler=new SocketsHttpHandler{ConnectTimeout=TimeSpan.FromSeconds(12)};
        if(Listening(p.Port))handler.Proxy=new WebProxy(p.Url);
        var client=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(10),MaxResponseContentBufferSize=2000000};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CodexManager/"+Current);
        return client;
    }
    public static (Version Public,Release? Upgrade) Compare(string json,Version current){
        var upgrade=Parse(json,current);
        using var doc=JsonDocument.Parse(json);
        return (Version.Parse(doc.RootElement.GetProperty("tag_name").GetString()![1..]),upgrade);
    }
    public static async Task<(Version Public,Release? Upgrade)> Latest(Profile p,Version current){
        using var client=Client(p);
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return Compare(await client.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest",timer.Token),current);
    }
    public static async Task<string> Download(Profile p,Release r,string target,IProgress<int> progress){
        using var client=Client(p);
        using var timer=new CancellationTokenSource(TimeSpan.FromMinutes(10));
        var ct=timer.Token;
        using var response=await client.GetAsync(r.Url,HttpCompletionOption.ResponseHeadersRead,ct);
        response.EnsureSuccessStatusCode();
        using var input=await response.Content.ReadAsStreamAsync(ct);
        string file=target+"."+Guid.NewGuid().ToString("N")+".download";
        try{
            await using var output=new FileStream(file,FileMode.CreateNew,FileAccess.Write,FileShare.None,81920,true);
            using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer=new byte[81920];long total=0;int last=-1;
            while(true){
                int n=await input.ReadAsync(buffer,ct);
                if(n==0)break;
                total+=n;
                if(total>r.Size)throw new InvalidDataException(L("文件超出发布大小","Download exceeds release size"));
                hash.AppendData(buffer,0,n);
                await output.WriteAsync(buffer.AsMemory(0,n),ct);
                int percent=(int)(total*100/r.Size);
                if(last!=percent)progress.Report(last=percent);
            }
            if(total!=r.Size||!Convert.ToHexString(hash.GetHashAndReset()).Equals(r.Hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(L("下载校验失败，已取消安装","Checksum mismatch. Installation canceled."));
            return file;
        }catch{File.Delete(file);throw;}
    }
    internal static string? ReadyEvent;
    internal static void Ready(){
        if(!string.IsNullOrEmpty(ReadyEvent)){
            try{using var signal=EventWaitHandle.OpenExisting(ReadyEvent);signal.Set();}
            catch(Exception e){Log.Warning("Update signal {Type}",e.GetType().Name);}
            ReadyEvent=null;
        }
        try{
            using var key=Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\CodexManager",true);
            if(key?.GetValue("InstallLocation") is string folder&&
                string.Equals(Path.Combine(folder,"CodexManager.exe"),Environment.ProcessPath,StringComparison.OrdinalIgnoreCase)&&
                (string?)key.GetValue("DisplayVersion")!=Current.ToString())key.SetValue("DisplayVersion",Current.ToString());
        }catch(Exception e){Log.Warning("Install metadata {Type}",e.GetType().Name);}
    }
    public static Process ReplaceAfterExit(string target,string file,string hash,int pid){
        using var stream=typeof(Updates).Assembly.GetManifestResourceStream("Manager.updater")!;
        using var reader=new StreamReader(stream);
        var script=reader.ReadToEnd();
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
            UseShellExecute=false,CreateNoWindow=true};
        info.Environment.Remove("PSModulePath");
        info.ArgumentList.Add("-NoProfile");info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-EncodedCommand");info.ArgumentList.Add(Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
        info.Environment["CM_SETTINGS"]=Path.Combine(Store.Home,"settings.json");
        info.Environment["CM_PENDING"]=L("启动确认超时，程序仍在运行。已保留备份，请检查窗口。","Startup confirmation timed out. The app is still running. A backup has been kept.");
        info.Environment["CM_RESTORED"]=L("新版未能启动，已回退至原版本。","Startup failed. The previous build has been restored.");
        info.Environment["CM_FAILURE"]=L("Codex Manager 更新失败","Codex Manager update failed");
        info.Environment["CM_TARGET"]=target;info.Environment["CM_SRC"]=file;
        info.Environment["CM_HASH"]=hash;info.Environment["CM_PID"]=pid.ToString();
        return Process.Start(info)??throw new IOException(L("无法启动更新程序","Cannot start updater"));
    }
}
public partial class Shell {
    string updateNote=L("当前版本 ","Current version ")+Updates.Current+" · GitHub Releases";
    bool updating;
    void Status(string note){updateNote=note;if(page==7)Draw();}
    async void CheckUpdate(){
        if(updating||render)return;
        updating=true;
        try{
            Status(L("正在检查 GitHub Releases…","Checking GitHub Releases…"));
            var (published,release)=await Updates.Latest(vm.Current,Updates.Current);
            if(release==null){
                Status(published<Updates.Current?L($"本机 {Updates.Current} 高于公开版 {published}",$"Local {Updates.Current} is ahead of public {published}"):
                    L("已是最新公开版 ","Latest public build · ")+published);
                return;
            }
            Status(L("发现新版本 ","New version ")+release.Version);
            Publish(7,updateNote);
            Confirm(L("更新至 ","Update to ")+release.Version,L($"下载 CodexManager.exe（{release.Size/1048576.0:F1} MB），校验后替换当前程序并重启。设置将保留。",$"Download CodexManager.exe ({release.Size/1048576.0:F1} MB), verify and replace the app, then restart. Settings will be kept."),L("下载并安装","Download and install"),()=>Install(release));
        }catch(Exception ex){Status(L("检查失败 · ","Check failed · ")+ex.Message);Publish(7,L("检查更新失败，请检查网络后重试","Update check failed. Check the network."),true);}
        finally{updating=false;if(page==7)Draw();}
    }
    async void Install(Release r){
        if(updating)return;
        HideForm();updating=true;
        try{
            string target=Environment.ProcessPath!;
#pragma warning disable IL3000 // Empty Location identifies the bundled assembly.
            if(!Path.GetFileName(target).Equals("CodexManager.exe",StringComparison.OrdinalIgnoreCase)||typeof(Shell).Assembly.Location.Length>0)
                throw new IOException(L("请使用发布版 CodexManager.exe","Use a published CodexManager.exe"));
#pragma warning restore IL3000
            Status(L("准备下载…","Preparing download…"));
            var file=await Updates.Download(vm.Current,r,target,new Progress<int>(n=>{if(updating)Status(L($"正在下载 {n}%",$"Downloading {n}%"));}));
            store!.Backup();
            using var helper=Updates.ReplaceAfterExit(target,file,r.Hash,Environment.ProcessId);
            Quit();
        }catch(Exception ex){updating=false;Publish(7,L("更新失败，请在设置中重试","Update failed. Retry from Settings."),true);Status(L("更新失败 · ","Update failed · ")+ex.Message);}
    }
}
