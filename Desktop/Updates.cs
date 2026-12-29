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
            throw new InvalidDataException("发布版本无效");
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
        throw new InvalidDataException("未找到含有效校验值的 Windows 版本");
    }
    static HttpClient Client(Profile p){
        var handler=new SocketsHttpHandler{ConnectTimeout=TimeSpan.FromSeconds(12)};
        if(Listening(p.Port))handler.Proxy=new WebProxy(p.Url);
        var client=new HttpClient(handler){Timeout=TimeSpan.FromMinutes(10),MaxResponseContentBufferSize=2000000};
        client.DefaultRequestHeaders.UserAgent.ParseAdd("CodexManager/"+Current);
        return client;
    }
    public static async Task<Release?> Latest(Profile p,Version current){
        using var client=Client(p);
        using var timer=new CancellationTokenSource(TimeSpan.FromSeconds(30));
        return Parse(await client.GetStringAsync($"https://api.github.com/repos/{Repo}/releases/latest",timer.Token),current);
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
                if(total>r.Size)throw new InvalidDataException("文件超出发布大小");
                hash.AppendData(buffer,0,n);
                await output.WriteAsync(buffer.AsMemory(0,n),ct);
                int percent=(int)(total*100/r.Size);
                if(last!=percent)progress.Report(last=percent);
            }
            if(total!=r.Size||!Convert.ToHexString(hash.GetHashAndReset()).Equals(r.Hash,StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("下载校验失败，已取消安装");
            return file;
        }catch{File.Delete(file);throw;}
    }
    public static Process ReplaceAfterExit(string target,string file,string hash,int pid){
        const string script="""
            $ErrorActionPreference='Stop'
            $target=$env:CM_TARGET
            $src=$env:CM_SRC
            $bak=$target+'.bak'
            try {
                $old=Get-Process -Id $env:CM_PID -ErrorAction SilentlyContinue
                if($old -and !$old.WaitForExit(30000)){throw 'Exit timeout'}
                $sha=[Security.Cryptography.SHA256]::Create()
                $stream=[IO.File]::OpenRead($src)
                try { $actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
                finally { $stream.Dispose(); $sha.Dispose() }
                if($actual -ne $env:CM_HASH){throw 'Checksum mismatch'}
                [IO.File]::Replace($src,$target,$bak)
                try { Start-Process -FilePath $target -WorkingDirectory ([IO.Path]::GetDirectoryName($target)) }
                catch { [IO.File]::Replace($bak,$target,$null); throw }
            } catch {
                Add-Type -AssemblyName PresentationFramework
                [System.Windows.MessageBox]::Show($_.Exception.Message,'Codex Manager 更新失败')
                exit 1
            }
            """;
        var info=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe")){
            UseShellExecute=false,CreateNoWindow=true};
        info.Environment.Remove("PSModulePath");
        info.ArgumentList.Add("-NoProfile");info.ArgumentList.Add("-NonInteractive");
        info.ArgumentList.Add("-Command");info.ArgumentList.Add(script);
        info.Environment["CM_TARGET"]=target;info.Environment["CM_SRC"]=file;
        info.Environment["CM_HASH"]=hash;info.Environment["CM_PID"]=pid.ToString();
        return Process.Start(info)??throw new IOException("无法启动更新程序");
    }
}
public partial class Shell {
    string updateNote="当前版本 "+Updates.Current+" · GitHub Releases";
    bool updating;
    void Status(string note){updateNote=note;if(page==7)Draw();}
    async void CheckUpdate(){
        if(updating||render)return;
        updating=true;
        try{
            Status("正在检查 GitHub Releases…");
            var release=await Updates.Latest(vm.Current,Updates.Current);
            if(release==null){Status("已是最新版本 "+Updates.Current);return;}
            Status("发现新版本 "+release.Version);
            Confirm("更新至 "+release.Version,$"下载 CodexManager.exe（{release.Size/1048576.0:F1} MB），校验后替换当前程序并重启。设置将保留。","下载并安装",()=>Install(release));
        }catch(Exception ex){Status("检查失败 · "+ex.Message);}
        finally{updating=false;if(page==7)Draw();}
    }
    async void Install(Release r){
        if(updating)return;
        HideForm();updating=true;
        try{
            string target=Environment.ProcessPath!;
#pragma warning disable IL3000 // Empty Location identifies the bundled assembly.
            if(!Path.GetFileName(target).Equals("CodexManager.exe",StringComparison.OrdinalIgnoreCase)||typeof(Shell).Assembly.Location.Length>0)
                throw new IOException("请使用发布版 CodexManager.exe");
#pragma warning restore IL3000
            Status("准备下载…");
            var file=await Updates.Download(vm.Current,r,target,new Progress<int>(n=>{if(updating)Status($"正在下载 {n}%");}));
            using var helper=Updates.ReplaceAfterExit(target,file,r.Hash,Environment.ProcessId);
            Quit();
        }catch(Exception ex){updating=false;Status("更新失败 · "+ex.Message);}
    }
}
