using System.Xml.Linq;
using System.Security.Cryptography;

namespace Manager;

internal static class TerminalProxy {
    internal static void Apply(ProcessStartInfo info,Target app,Profile profile){
        if(app.Id!="codex" && !string.Equals(Path.GetFileName(app.File),"Antigravity.exe",StringComparison.OrdinalIgnoreCase))return;
        if(profile.Protocol!="HTTP")return;
        string exe=Path.Combine(Environment.SystemDirectory,@"WindowsPowerShell\v1.0\powershell.exe");
        if(!File.Exists(exe))return;
        // .NET Framework web cmdlets use application configuration even under -NoProfile.
        // Keep the system shell, user profile and machine environment unchanged.
        string key=app.Id=="codex"?"codex":"antigravity";
        var bytes=File.ReadAllBytes(exe);
        var config=XDocument.Load(exe+".config");
        var root=config.Root!;
        var net=root.Element("system.net");
        if(net==null)root.Add(net=new XElement("system.net"));
        net.Element("defaultProxy")?.Remove();
        net.Add(new XElement("defaultProxy",new XAttribute("enabled","true"),
            new XElement("proxy",new XAttribute("usesystemdefault","false"),
                new XAttribute("proxyaddress",profile.Url),new XAttribute("bypassonlocal","false")),
            new XElement("bypasslist",new XElement("add",new XAttribute("address",@"^https?://(localhost|127\.\d+\.\d+\.\d+|\[::1\])(:\d+)?(/|$)")))));
        var xml=System.Text.Encoding.UTF8.GetBytes(config.ToString());
        var dir=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "CodexManagerV2","Terminal",key,profile.Port.ToString(),Convert.ToHexString(SHA256.HashData(bytes))[..16]);
        Directory.CreateDirectory(dir);
        Write("powershell.exe.config",xml);
        Write("powershell.exe",bytes);
        info.Environment["PATH"]=dir+";"+info.Environment["PATH"];
        void Write(string name,byte[] data){
            var path=Path.Combine(dir,name);
            if(File.Exists(path)&&File.ReadAllBytes(path).AsSpan().SequenceEqual(data))return;
            string temp=path+"."+Guid.NewGuid().ToString("N");
            try{File.WriteAllBytes(temp,data);File.Move(temp,path,true);}
            finally{File.Delete(temp);}
        }
    }
}
