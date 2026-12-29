using System.Text.Json;
namespace Manager;

public static class Discovery {
    static string[] Roots()=>[Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
        Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"Programs")];

    static IEnumerable<string> Launchers(){
        var root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),"Codex");
        if(!Directory.Exists(root))yield break;
        var options=new EnumerationOptions{IgnoreInaccessible=true,AttributesToSkip=FileAttributes.ReparsePoint};
        foreach(var day in Directory.EnumerateDirectories(root,"????-??-??",options).OrderDescending())
            foreach(var project in Directory.EnumerateDirectories(day,"*",options))
                yield return Path.Combine(project,"outputs","Codex-v2rayN.exe");
    }

    public static Config Find(Config c){
        var roots=Roots();
        if(!File.Exists(c.Client)){
            var paths=new List<string>();
            foreach(var proc in Process.GetProcessesByName("v2rayN"))using(proc){
                try{if(proc.MainModule?.FileName is string name)paths.Add(name);}catch{}
            }
            foreach(var drive in DriveInfo.GetDrives().Where(d=>d.DriveType==DriveType.Fixed))
                foreach(var dir in new[]{"v2rayN-windows-64","v2rayN","v2rayN-windows-64-SelfContained"})
                    paths.Add(Path.Combine(drive.Name,dir,"v2rayN.exe"));
            paths.AddRange(roots.Select(r=>Path.Combine(r,"v2rayN","v2rayN.exe")));
            c.Client=paths.FirstOrDefault(File.Exists)??c.Client;
        }
        if(!File.Exists(c.Original))c.Original=Launchers().FirstOrDefault(File.Exists)??c.Original;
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
        if(profile.Id=="default"&&profile.Name=="v2rayN"&&!Listening(profile.Port)){
            try{
                var json=Path.Combine(Path.GetDirectoryName(c.Client)!,"guiConfigs","guiNConfig.json");
                using var doc=JsonDocument.Parse(File.ReadAllText(json));
                int port=doc.RootElement.GetProperty("Inbound")[0].GetProperty("LocalPort").GetInt32();
                if(port is >0 and <=65535 && Inspect(c).Ports.Contains(port))
                    c.Profiles[c.Profiles.IndexOf(profile)]=profile with{Port=port};
            }catch(Exception ex){Log.Debug("Port discovery: {Type}",ex.GetType().Name);}
        }
        return c;
    }
    public static Config Configure(Store store){
        var c=Find(store.Read());
        store.Save(c);
        return c;
    }
}

public partial class Shell {
    bool discovering;
    async Task Discover(){
        if(discovering||busy||starting||checking||probing){Say("检测中，请稍后再试");return;}
        discovering=true;
        try{
            int current=revision;
            var copy=System.Text.Json.JsonSerializer.Deserialize<Config>(System.Text.Json.JsonSerializer.Serialize(vm.C))!;
            var c=await Task.Run(()=>Discovery.Find(copy));
            if(current!=revision){Say("配置已变更，请重新扫描");return;}
            store!.Save(c);InitLocal();revision++;checks.Clear();Rebuild();
            await Refresh(false);
            Say($"已保存 · 找到 {c.Apps.Count(a=>File.Exists(a.File))} 个应用 · {c.Selected().Address} "+(vm.Info.Listening?"已监听":"未监听"));
        }catch(Exception ex){Say("扫描失败 · "+ex.Message);}
        finally{discovering=false;}
    }
}
