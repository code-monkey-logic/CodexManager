using System;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Linq;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Manager;
using Xunit;

[Collection("Language")]
public class Release26Tests {
    static Store Temp()=>new(Path.Combine(Path.GetTempPath(),"Manager26-"+Guid.NewGuid().ToString("N")));
    static Provider Account(string id="a")=>new(id,"Local "+id,"http://127.0.0.1:1/v1",Wire.Chat,"demo","secret-DO-NOT-COPY",false);
    [Fact]public void FiveSnapshotsAndDedup(){
        var store=Temp();var cfg=new Config();
        store.Save(cfg);
        for(int n=1;n<=7;n++){cfg.Interval=60+n;store.Save(cfg);}
        Assert.Equal(new[]{66,65,64,63,62},store.Copies().Select(x=>x.Settings.Interval));
        Assert.True(store.Backup());Assert.False(store.Backup());Assert.Equal(5,store.Copies().Count);
        Assert.Equal(67,store.Read().Interval);
    }
    [Fact]public void RestoreCorruptAndKeepVault(){
        var store=Temp();var cfg=new Config{ApprovedClient="client.exe",Client="client.exe"};
        store.Save(cfg);store.ChangeLook(new(true,true,false));
        var vault=store.PathName("providers.dat");File.WriteAllText(vault,"unrelated-vault");
        var copy=store.Copies().First();
        Assert.False(copy.Look.English);
        File.WriteAllText(store.PathName("settings.json"),"{broken");
        File.WriteAllText(store.PathName("snapshots/bad.json"),"null");
        Assert.Single(store.Copies());store.Restore(copy);
        Assert.True(store.Read().Valid());Assert.Empty(store.Read().ApprovedClient);
        Assert.False(store.Look().English);Assert.False(store.Look().Dark);
        Assert.Equal("{broken",File.ReadAllText(Directory.GetFiles(store.PathName("."),"settings-corrupt-*.json").Single()));
        Assert.Equal("unrelated-vault",File.ReadAllText(vault));
        Assert.All(Directory.GetFiles(store.PathName("snapshots")),p=>Assert.DoesNotContain("unrelated-vault",File.ReadAllText(p)));
    }
    [Fact]public void PreviewAndRestorePreserveCurrent(){
        var store=Temp();var c=new Config();store.Save(c);
        c.Profiles.Add(new("b","Other",7990));c.Active="b";c.Monitoring=true;store.Save(c);
        var item=store.Copies().First();
        Assert.Contains("Other",item.Diff(store.Read(),store.Look()));
        store.Restore(item);
        Assert.Equal("default",store.Read().Active);
        Assert.Equal("b",store.Copies().First().Settings.Active);
    }
    [Theory]
    [InlineData(0)][InlineData(1)][InlineData(2)][InlineData(3)][InlineData(4)]
    public void BadConfigNeverReplacesWorkingFile(int fault){
        var store=Temp();var c=new Config();store.Save(c);
        switch(fault){
            case 0:c.Apps.Add(c.Apps[0]);break;
            case 1:c.Apps[0]=c.Apps[0] with{ProfileId="gone"};break;
            case 2:c.Priority.Add("missing");break;
            case 3:c.Profiles.Add(c.Selected());break;
            case 4:c.FailoverEnabled=true;break;
        }
        Assert.Throws<InvalidDataException>(()=>store.Save(c));Assert.True(store.Read().Valid());
    }
    [Fact]public void BackupWriteFailureLeavesCurrentSettings(){
        var store=Temp();var c=new Config();store.Save(c);
        File.WriteAllText(store.PathName("snapshots"),"blocked");
        c.Interval=600;
        Assert.ThrowsAny<IOException>(()=>store.Save(c));Assert.Equal(60,store.Read().Interval);
    }
    [Fact]public void ActualPortsAndPinnedApp(){
        var cfg=new Config();cfg.Profiles.Add(new("b","Fixed",7890));cfg.Apps[0]=cfg.Apps[0] with{ProfileId="b"};
        var ports=new Dictionary<string,Dictionary<int,int>>();
        var traffic=TrafficMeter.Read(cfg,new(){{"codex",[1]}},[
            new(1,false,IPAddress.Loopback,7890),new(1,false,IPAddress.Loopback,10808),new(1,false,IPAddress.Loopback,10808),
            new(1,false,IPAddress.Loopback,12345),new(3,false,IPAddress.Loopback,10808)],ports);
        Assert.Equal(new Traffic(1,2,0),traffic["codex"]);
        Assert.Equal(2,ports["codex"][10808]);Assert.DoesNotContain(12345,ports["codex"].Keys);
        Assert.Contains("Fixed",RouteStatus.Observed(cfg,ports["codex"]));
        cfg.Profiles.Add(new("c","Shared",7890,"SOCKS5"));
        Assert.DoesNotContain("Fixed",RouteStatus.Observed(cfg,ports["codex"]));
        Assert.DoesNotContain("Shared",RouteStatus.Observed(cfg,ports["codex"]));
        Assert.Contains("暂未观察",RouteStatus.Observed(cfg,new()));
    }
    [Fact]public void StaleAndCooldown(){
        var now=DateTime.Now;
        Assert.False(RouteStatus.Fresh(now,now,true));Assert.True(RouteStatus.Fresh(now.AddSeconds(-6),now,false));
        Assert.False(RouteStatus.Fresh(now.AddSeconds(-30),now,false));
        Assert.Equal(120,RouteStatus.Remaining(now,now.AddMinutes(-3)));
        Assert.Equal(0,RouteStatus.Remaining(now,now.AddMinutes(-6)));
    }
    [Fact]public void HistoryAndStatisticsAreSeparate(){
        var store=Temp();
        var info=new AccountInfo(true).Result(TestFailure.None,47).Result(TestFailure.Network,9);
        store.SaveStat("a",info);store.Add(new Entry(DateTime.Now,"⇄ switched"));
        store.Add(new Entry(DateTime.Now,"ordinary"));
        Assert.Equal(info,store.LoadStats()["a"]);Assert.Equal(47,info.Ms);
        Assert.Equal("⇄ switched",Assert.Single(store.RouteLog()).Text);
        store.SaveStat("a",null);Assert.Empty(store.LoadStats());
    }
    [Fact]public void CloneWithoutSecrets(){
        var p=Account();var copy=AccountChecks.Copy(p);
        Assert.NotEqual(p.Id,copy.Id);Assert.Empty(copy.Token);
        Assert.Equal(p.Api,copy.Api);Assert.Equal(p.Model,copy.Model);Assert.Equal(p.Base,copy.Base);
        Assert.Equal(p.Proxy,copy.Proxy);
    }
    [Fact]public async Task CancelStopsQueue(){
        using var cancel=new CancellationTokenSource();int attempts=0;
        var result=await AccountChecks.Run([Account(),Account("b")],(_,ct)=>{
            attempts++;cancel.Cancel();return Task.FromCanceled(ct);
        },(_,_,_)=>throw new Exception("Must not write a cancelled result"),cancel.Token);
        Assert.Equal(TestFailure.Cancelled,result);Assert.Equal(1,attempts);
    }
    [Fact]public async Task TimeoutContinuesWithoutRetry(){
        var errors=new List<TestFailure>();
        await AccountChecks.Run([Account(),Account("b")],(p,_)=>p.Id=="a"?Task.FromException(new TaskCanceledException()):Task.CompletedTask,
            (_,error,_)=>errors.Add(error),CancellationToken.None);
        Assert.Equal(new[]{TestFailure.Timeout,TestFailure.None},errors);
    }
    [Fact]public async Task LoopbackBatchStopsAtLimit(){
        using var server=new TcpListener(IPAddress.Loopback,0);server.Start();
        using var cts=new CancellationTokenSource(TimeSpan.FromSeconds(12));var ct=cts.Token;
        var items=Enumerable.Range(1,7).Select(i=>Account(i.ToString()) with{
            Base="http://127.0.0.1:"+((IPEndPoint)server.LocalEndpoint).Port+"/v1"}).ToList();
        var vault=new Vault("3",items);var errors=new List<TestFailure>();int sent=0;
        var run=AccountChecks.Run(items,async (p,token)=>{
            sent++;await Ai.Send(p,new Profile("p","proxy",1),AccountChecks.Prompt,token);
        },(_,error,_)=>errors.Add(error),ct);
        foreach(int status in new[]{200,401,403,408,429}){
            using var socket=await server.AcceptTcpClientAsync(ct);using var stream=socket.GetStream();
            using var reader=new StreamReader(stream);
            while(!string.IsNullOrEmpty(await reader.ReadLineAsync(ct))){}
            const string body="{\"choices\":[{\"message\":{\"content\":\"OK\"}}]}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status} test\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"),ct);
        }
        Assert.Equal(TestFailure.Limit,await run);Assert.Equal(5,sent);Assert.Equal("3",vault.Current!.Id);
        Assert.Equal(new[]{TestFailure.None,TestFailure.Key,TestFailure.Permission,TestFailure.Timeout,TestFailure.Limit},errors);
    }
    [Theory]
    [InlineData("v2.5.0",-1)][InlineData("v2.6.0",0)]
    public void PublicBuildStatus(string tag,int cmp){
        var current=new Version(2,6,0);
        var value=Updates.Compare("{\"tag_name\":\""+tag+"\",\"draft\":false,\"prerelease\":false}",current);
        Assert.Equal(cmp,Math.Sign(value.Public.CompareTo(current)));Assert.Null(value.Upgrade);
        Assert.NotNull(typeof(Updates).Assembly.GetManifestResourceStream("Manager.updater"));
    }
}
