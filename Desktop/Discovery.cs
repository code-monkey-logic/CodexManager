using System.Text.Json;
namespace Manager;

public static class Discovery {
    static string[] Roots()=>[Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")];

    public static Config Find(Config c){
        var roots=Roots();
        c.Client=ProxyDiscovery.Client(c.Client,roots);
        int index=c.Apps.FindIndex(a=>a.Id=="codex");
        if(!File.Exists(c.Apps[index].File)){
            var desktop=File.Exists(Alias)?Alias:CodexPaths().FirstOrDefault(x=>Path.GetFileName(x).Equals("ChatGPT.exe",StringComparison.OrdinalIgnoreCase));
            if(desktop!=null)c.Apps[index]=c.Apps[index] with{File=desktop};
        }
        foreach(var (id,name,file) in new[]{
            ("vscode","Visual Studio Code",@"Microsoft VS Code\Code.exe"),
            ("chrome","Google Chrome",@"Google\Chrome\Application\chrome.exe"),
            ("claude","Claude",@"Claude\Claude.exe"),
            ("trae","Trae CN",@"Trae CN\Trae CN.exe"),
            ("cursor","Cursor",@"cursor\Cursor.exe")}){
            var path=roots.Select(r=>Path.Combine(r,file)).FirstOrDefault(File.Exists);
            if(path!=null&&!c.Apps.Any(a=>a.Id==id||a.File.Equals(path,StringComparison.OrdinalIgnoreCase)))
                c.Apps.Add(new(id,name,path,""));
        }
        var profile=c.Selected();
        if(ProxyDiscovery.Automatic(c,profile)){
            var found=ProxyDiscovery.Detect(profile).GetAwaiter().GetResult();
            if(found!=null&&RecoveryPolicy.CanReplace(c,profile,found)){
                c.AutoProxy=true;
                c.Profiles[c.Profiles.IndexOf(profile)]=found;
            }
        }
        return c;
    }
    public static Config Configure(Store store){
        var c=Task.Run(()=>Find(store.Read())).GetAwaiter().GetResult();
        store.Save(c);
        return c;
    }
}

public partial class Shell {
    bool discovering;
    async Task Discover(bool initial=false){
        if(discovering||fixing||busy||starting||checking||probing){Say("检测中，请稍后再试");return;}
        discovering=true;
        try{
            Say("正在扫描本机应用并验证代理…");
            int current=revision;
            var copy=System.Text.Json.JsonSerializer.Deserialize<Config>(System.Text.Json.JsonSerializer.Serialize(vm.C))!;
            var c=await Task.Run(()=>Discovery.Find(copy));
            if(current!=revision){Say("配置已变更，请重新扫描");return;}
            store!.Save(c);InitLocal();revision++;ResetReport();outages=failedTests=0;Rebuild();
            await Refresh(false);
            if(initial&&vm.C.Apps.Any(a=>a.Id=="codex"&&a.Block)&&!vm.Protected&&scan!=null){
                GuideRules();return;
            }
            Say($"已保存 · 找到 {c.Apps.Count(a=>File.Exists(a.File))} 个应用 · {c.Selected().Address} "+(vm.Info.Listening?"已监听":"未监听"));
        }catch(Exception ex){Say("扫描失败 · "+ex.Message);}
        finally{discovering=false;}
    }
}
