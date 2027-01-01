using Manager;
using System;
using System.IO;
using System.Diagnostics;
using System.Linq;
using Xunit;
public class TerminalTests {
    [Fact] public void ScopedTerminals(){
        string? old=Environment.GetEnvironmentVariable("PATH");
        var c=new Config();
        var a=new Target("ag","Antigravity",@"C:\Apps\Antigravity.exe","node:1");
        var codex=Native.LaunchInfo(c.Apps.First(x=>x.Id=="codex"),new Profile("node:2","sg",17891));
        var ag=Native.LaunchInfo(a,new Profile("node:1","us",17894));
        Assert.Contains(@"\codex\17891\",codex.Environment["PATH"]!.Split(';')[0]);
        Assert.Contains(@"\antigravity\17894\",ag.Environment["PATH"]!.Split(';')[0]);
        Assert.Equal(old,Native.LaunchInfo(a with {File=@"C:\Apps\chrome.exe"},new Profile("node:1","x",17892)).Environment["PATH"]);
        Assert.Equal(old,Environment.GetEnvironmentVariable("PATH"));
    }
    [Theory]
    [InlineData("codex","Codex.exe",17891)]
    [InlineData("ag","Antigravity.exe",17894)]
    public void WindowsPowerShellUsesDedicatedProxy(string id,string file,int port){
        var p=new Profile("node:1","test",port);
        var info=Native.LaunchInfo(new Target(id,id,Path.Combine(Environment.SystemDirectory,file),p.Id),p);
        info.FileName=Path.Combine(Environment.SystemDirectory,"cmd.exe");
        info.WorkingDirectory=Path.GetTempPath(); info.ArgumentList.Clear();
        foreach(var arg in new[]{"/d","/c","powershell.exe","-NoProfile","-NonInteractive","-Command",
            "[Net.WebRequest]::DefaultWebProxy.GetProxy('https://example.org').AbsoluteUri; [Net.WebRequest]::DefaultWebProxy.IsBypassed('http://127.0.0.1:9000')"})info.ArgumentList.Add(arg);
        info.RedirectStandardOutput=true;
        info.CreateNoWindow=true;
        using var child=Process.Start(info)!;
        Assert.True(child.WaitForExit(15000));
        Assert.Equal(0,child.ExitCode);
        Assert.Equal(new[]{p.Url+"/","True"},child.StandardOutput.ReadToEnd().Split(new[]{'\r','\n'},StringSplitOptions.RemoveEmptyEntries));
    }
}
