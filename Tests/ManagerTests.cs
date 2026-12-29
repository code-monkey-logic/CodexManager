using Xunit;
using Manager;
using System;
using System.Linq;
using System.IO;
using System.Text.Json;
public class ManagerTests {
    [Theory]
    [InlineData(0,"HTTP",false)]
    [InlineData(-1,"SOCKS5",false)]
    [InlineData(10808,"HTTP",true)]
    [InlineData(7890,"SOCKS5",true)]
    [InlineData(65536,"HTTP",false)]
    [InlineData(1080,"tcp",false)]
    public void ValidEndpoints(int port,string protocol,bool expected)=>Assert.Equal(expected,new Profile("id","代理",port,protocol).Valid());
    [Fact]
    public void ScopeIsOnlyChild(){
        var old=Environment.GetEnvironmentVariable("ALL_PROXY");
        var cfg=new Config();var si=Native.LaunchInfo(cfg.Apps[0],cfg.Selected());
        Assert.Single(si.ArgumentList);Assert.Equal("--proxy-server=http://127.0.0.1:10808",si.ArgumentList[0]);
        Assert.Equal("http://127.0.0.1:10808",si.Environment["HTTPS_PROXY"]);
        Assert.Equal(old,Environment.GetEnvironmentVariable("ALL_PROXY"));
        Assert.False(si.UseShellExecute);
    }
    [Fact]
    public void OverridesAndPersistence(){
        var c=new Config();c.Profiles.Add(new("b","备用",23456,"SOCKS5"));c.Active="b";
        var other=new Target("t","App",@"C:\test.exe","default",false,true);c.Apps.Add(other);
        var clone=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(c))!;
        Assert.Equal(10808,clone.Resolve(other).Port); Assert.Equal(23456,clone.Resolve(clone.Apps[0]).Port);
        Assert.Empty(Native.LaunchInfo(other,clone.Resolve(other)).ArgumentList);
        Assert.True(clone.Valid());Assert.False(clone.Monitoring);Assert.False(clone.Recover);
    }
    [Fact]
    public void SampleIsSeparate(){
        var model=new Dashboard();model.Preview();Assert.True(model.Demo);Assert.Equal(4,model.C.Apps.Count);
        Assert.True(model.Protected);Assert.Equal(86,model.Last);Assert.Single(new Config().Apps);
        model.Info=model.Info with{Firewall=false};Assert.False(model.Protected);
    }
    [Fact]
    public void ReadPort()=>Assert.Equal(10808,Native.Port(0x382a));
    [Fact]
    public void StorageKeepsProfilesSeparate(){
        var folder=Path.Combine(Path.GetTempPath(),"CodexManager.test."+Guid.NewGuid().ToString("N"));
        var store=new Store(folder);
        var cfg=new Config{Interval=300,Active="default"};
        store.Save(cfg);var current=store.Read();
        Assert.Equal(300,current.Interval);
        store.Add(current.Selected(),new Sample(DateTime.Now,129));
        store.Add(current.Selected(),new Sample(DateTime.Now,null));
        store.Add(new Entry(DateTime.Now,"test",true));
        Assert.Equal(2,store.Samples(current.Selected()).Count);
        Assert.Empty(store.Samples(new Profile("b","Other",10809)));
        Assert.True(Assert.Single(store.Entries()).Warn);
        Serilog.Log.CloseAndFlush();
        foreach(var path in Directory.GetFiles(folder))File.Delete(path);
        Directory.Delete(folder);
    }
    [Fact]
    public void ReadOnlyWindowsInspection(){
        var result=Native.Inspect(new Config());
        Assert.True(result.Info.Total>=result.Info.Covered);
        Assert.True(result.Counts.ContainsKey("codex"));
        Assert.All(result.Ports,p=>Assert.InRange(p,1,65535));
    }
}
