using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Manager;
using Xunit;

public class FailoverTests {
    static Config Pool(){
        var c=new Config{FailoverEnabled=true,Priority=["default","b","c"]};
        c.Profiles.AddRange([new("a","excluded",7891),new("b","second",7892),new("c","third",7893,"SOCKS5")]);
        c.Apps.Add(new("fixed","fixed","test.exe","default"));
        return c;
    }
    static readonly RouteCheck Ok=new(132,"HTTP 405");
    static readonly RouteCheck Down=new(null,"连接失败");
    [Fact]public void MigratesDisabled(){
        var cfg=JsonSerializer.Deserialize<Config>("""{"Monitoring":false,"Active":"default"}""")!;
        Assert.True(cfg.Valid());Assert.False(Failover.Enabled(cfg));Assert.Empty(cfg.Priority);
        Assert.True(ProxyDiscovery.Automatic(cfg,cfg.Selected()));
    }
    [Fact]public void OnlySelectedProfiles(){
        var c=Pool();
        c.Priority=["missing","c","b","b","default"];
        Assert.Equal(new[]{"c","b"},Failover.Candidates(c).Select(p=>p.Id));
        Assert.False(ProxyDiscovery.Automatic(c,c.Selected()));
        c.Active="a";Assert.False(Failover.Enabled(c));
        Assert.Throws<InvalidOperationException>(()=>Failover.Apply(c,c.Profiles[2],DateTime.UtcNow));
    }
    [Fact]public void CooldownAndBackoff(){
        var c=Pool();var t=DateTime.UtcNow;
        Assert.False(Failover.Due(c,1,t,t));
        Assert.True(Failover.Due(c,2,t,t));
        Assert.False(Failover.Due(c,4,t,t.AddMinutes(1)));
        c.LastSwitchUtc=t;
        Assert.False(Failover.Due(c,2,t.AddSeconds(299),t));
        Assert.True(Failover.Due(c,2,t.AddMinutes(5),t));
        c.FailoverEnabled=false;Assert.False(Failover.Due(c,9,t.AddDays(1),t));
    }
    [Fact]public async Task FirstVerifiedWins(){
        var c=Pool();var seen=new List<string>();
        var r=await Failover.Choose(c,p=>{seen.Add(p.Id);return Task.FromResult(p.Id=="default"?Down:Ok);},()=>true);
        Assert.Equal(new[]{"default","b"},seen);Assert.Equal("b",r.Winner!.Id);
        Assert.Equal("default",c.Active);
    }
    [Fact]public async Task SkipMissingPreservePinned(){
        var c=Pool();var time=DateTime.UtcNow;
        var result=await Failover.Choose(c,p=>Task.FromResult(p.Id=="c"?Ok:Down),()=>true);
        Failover.Apply(c,result.Winner!,time);
        var saved=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(c))!;
        Assert.Equal(time,saved.LastSwitchUtc);Assert.Equal("c",saved.Active);
        Assert.Equal("default",saved.Resolve(saved.Apps[1]).Id);
        Assert.Equal("SOCKS5",saved.Resolve(saved.Apps[0]).Protocol);
        Assert.Equal("socks5://127.0.0.1:7893",Native.LaunchInfo(saved.Apps[0],saved.Selected()).Environment["HTTPS_PROXY"]);
    }
    [Theory]
    [InlineData(401,false)]
    [InlineData(403,false)]
    [InlineData(429,true)]
    [InlineData(503,true)]
    public async Task NoSwitchOnServerResponse(int status,bool pause){
        int calls=0;
        var r=await Failover.Choose(Pool(),_=>{calls++;return Task.FromResult(new RouteCheck(status==401?45:null,"HTTP "+status));},()=>true);
        Assert.Equal(1,calls);Assert.Null(r.Winner);Assert.Equal(pause,r.Pause);
    }
    [Fact]public async Task NoSwitchWhenAllFail(){
        var c=Pool();
        Assert.Null((await Failover.Choose(c,_=>Task.FromResult(Down),()=>true)).Winner);
        Assert.Equal("default",c.Active);
    }
    [Fact]public async Task CancelOnEdit(){
        var active=true;
        var r=await Failover.Choose(Pool(),p=>{if(p.Id=="b")active=false;return Task.FromResult(active?Down:Ok);},()=>active);
        Assert.Null(r.Winner);
    }
    [Fact]public async Task StopOnRateLimitedBackup(){
        var r=await Failover.Choose(Pool(),p=>Task.FromResult(p.Id switch{"default"=>Down,"b"=>new(null,"HTTP 429"),_=>Ok}),()=>true);
        Assert.True(r.Pause);Assert.Null(r.Winner);
    }
    [Fact]public void CountConnectionsByProcessAndPort(){
        var c=Pool();c.Active="c";
        var local=IPAddress.Loopback;
        var ext=IPAddress.Parse("192.0.2.10");
        var data=TrafficMeter.Read(c,new(){{"codex",[1,2]},{"fixed",[3]}},[
            new(1,false,local,7893),new(2,false,IPAddress.IPv6Loopback,10808),new(1,true,local,7893),
            new(3,false,local,10808),new(4,false,local,10808),new(3,false,local,12000),
            new(3,false,ext,443),new(3,false,ext,80),new(1,false,ext,7893)]);
        Assert.Equal(new Traffic(1,1,0),data["codex"]);Assert.Equal(new Traffic(1,0,1),data["fixed"]);
    }
}
