using Xunit;
using Manager;
using System;
using System.Net;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Text.Json;

public class DiscoveryTests {
    [Theory]
    [InlineData("clash-verge.exe","Clash")]
    [InlineData("Clash for Windows.exe","Clash")]
    [InlineData("verge-mihomo.exe","Mihomo")]
    [InlineData("mihomo.exe","Mihomo")]
    [InlineData("V2RayN.exe","v2rayN")]
    [InlineData("chrome.exe",null)]
    public void KnownClients(string file,string? family)=>Assert.Equal(family,ProxyDiscovery.Family(file));
    [Fact]public void ManualProfileSurvives(){
        var c=new Config();
        Assert.True(ProxyDiscovery.Automatic(c,c.Selected()));
        Assert.False(ProxyDiscovery.Automatic(c,c.Selected() with {Port=8080}));
        c.AutoProxy=false;Assert.False(ProxyDiscovery.Automatic(c,c.Selected()));
        c.AutoProxy=true;Assert.False(ProxyDiscovery.Automatic(c,new("custom","Manual",10808)));
    }
    [Fact]public void NoLauncherRequired(){
        var c=JsonSerializer.Deserialize<Config>("""{"Original":"missing.exe","Client":"custom.exe","Interval":300}""")!;
        Assert.True(c.Valid());Assert.Equal(300,c.Interval);
        Assert.DoesNotContain("missing.exe",JsonSerializer.Serialize(c));
    }
    [Fact]public void FilterSockets(){
        var result=ProxyDiscovery.Candidates([
            new(1,true,IPAddress.Any,7897),new(2,true,IPAddress.Loopback,7890),
            new(1,false,IPAddress.Loopback,1234),new(1,true,IPAddress.Parse("192.168.1.2"),8080),
            new(1,true,IPAddress.Loopback,9090)],new(){{1,"Clash"}},7897);
        Assert.Equal(2,result.Count);Assert.Equal(7897,result[0].Port);
    }
    [Fact]public async Task SkipControlPortAndTrySocks(){
        var p=await ProxyDiscovery.Select(new("default","v2rayN",10808),[new("Clash",9090),new("Mihomo",7897)],
            (p,_)=>Task.FromResult(p.Port==7897&&p.Protocol=="SOCKS5"),default);
        Assert.Equal(new Profile("default","Mihomo",7897,"SOCKS5"),p);
    }
    [Fact]public async Task RejectUnverified(){
        Assert.Null(await ProxyDiscovery.Select(new("default","v2rayN",10808),[new("Clash",9090)],(_,_)=>Task.FromResult(false),default));
    }
    [Fact]public void RequireBothExecutables(){
        Assert.False(Native.Complete(["Codex.exe"]));
        Assert.True(Native.Complete(["ChatGPT.exe","codex.exe"]));
    }
}
