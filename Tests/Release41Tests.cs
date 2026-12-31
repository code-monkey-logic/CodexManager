using Manager;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;

[Collection("Language")]
public class Release41Tests {
    [Theory]
    [InlineData(Wire.Gemini,"""{"usageMetadata":{"promptTokenCount":12,"candidatesTokenCount":6,"thoughtsTokenCount":2}}""")]
    [InlineData(Wire.Claude,"""{"usage":{"input_tokens":5,"cache_read_input_tokens":4,"cache_creation_input_tokens":3,"output_tokens":8}}""")]
    [InlineData(Wire.Azure,"""{"usage":{"prompt_tokens":12,"completion_tokens":8}}""")]
    [InlineData(Wire.Chat,"""{"usage":{"prompt_tokens":12,"completion_tokens":8}}""")]
    [InlineData(Wire.Responses,"""{"usage":{"input_tokens":12,"output_tokens":8}}""")]
    public void ParseUsage(Wire wire,string json){
        using var doc=JsonDocument.Parse(json);Assert.Equal(new Tokens(12,8),Tokens.Parse(wire,doc.RootElement));
    }
    [Theory]
    [InlineData("{}")]
    [InlineData("""{"usage":{"prompt_tokens":1,"completion_tokens":-1}}""")]
    [InlineData("""{"usage":{"prompt_tokens":1}}""")]
    public void NoInventedUsage(string json){
        using var doc=JsonDocument.Parse(json);Assert.Null(Tokens.Parse(Wire.Chat,doc.RootElement));
    }
    static Store Temporary()=>new(Path.Combine(Path.GetTempPath(),"cm41-"+Guid.NewGuid().ToString("N")));
    [Fact] public void PricingAndMissingUsage(){
        var store=Temporary();var p=new Provider("one","name","https://local.invalid",Wire.Chat,"m","never-persist-this-token",false);
        store.Track(p,true,new(100,20));store.Track(p,false,null);store.Track(p with{Model="n"},false,new(1,2));
        store.SetPrice(p.Id,p.Model,new(2.50m,10m));
        var rows=store.Usage(DateTimeOffset.UnixEpoch,[p]);
        Assert.Equal(2,rows.Count);
        var row=rows.Single(x=>x.Model=="m");Assert.Equal(2,row.Calls);Assert.Equal(1,row.Tests);Assert.Equal(1,row.Missing);
        Assert.Equal(.00045m,row.Rate!.Cost(row.Total));
        Assert.Null(rows.Single(x=>x.Model=="n").Rate);
        Assert.Empty(store.Usage(DateTimeOffset.Now.AddDays(1),[]));
        Assert.DoesNotContain(p.Token,System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(store.PathName("history.db"))));
        store.SetPrice(p.Id,p.Model,null);Assert.All(store.Usage(DateTimeOffset.UnixEpoch,[]),x=>Assert.Null(x.Rate));
        Assert.False(Price.Parse("-1",out _));Assert.False(Price.Parse("NaN",out _));
    }
    [Fact] public void IndependentPortsAndHistory(){
        var c=new Config();c.Apps[0]=c.Apps[0] with{ProfileId="node:1"};c.Profiles.Add(new("other","other",17892));
        var a=new Target("one","One","one.exe","node:2",false);
        Assert.Equal(17894,c.AllocatePort(a,[17893]));
        c.Apps.Add(a=a with{NodePort=c.DedicatedPort(a)});
        var b=new Target("two","Two","two.exe","node:3");
        c.Apps.Add(b=b with{NodePort=c.DedicatedPort(b)});
        Assert.True(c.Valid());Assert.Equal(17893,c.Resolve(a).Port);Assert.Equal(17894,c.Resolve(b).Port);
        Assert.Equal(17891,c.Resolve(c.Apps[0]).Port);
        Assert.Equal(c.Resolve(a).Url,Native.LaunchInfo(a,c.Resolve(a)).Environment["HTTP_PROXY"]);
        Assert.Empty(Native.LaunchInfo(a,c.Resolve(a)).ArgumentList);
        var store=Temporary();store.Save(c);Assert.Equal(b,store.Read().Apps[2]);
        store.Add(c.Resolve(a),new(DateTime.Now,33));
        Assert.Empty(store.Samples(c.Resolve(b)));Assert.Equal(33,Assert.Single(store.Samples(c.Resolve(a))).Ms);
        c.Apps[2]=b with{NodePort=a.NodePort};Assert.False(c.Valid());
    }
    [Fact] public void RealLocalScanOnlyListsExistingPrograms(){
        if(Environment.GetEnvironmentVariable("CM_SCAN_BENCH")!="1")return;
        var apps=LocalPrograms.Scan([]);
        Assert.NotEmpty(apps);Assert.All(apps,a=>Assert.True(File.Exists(a.File)));
        Assert.Equal(apps.Count,apps.Select(a=>a.File).Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.NotEmpty(Bandwidth.Read());
    }
    [Fact] public void RemoveOnlyChosenAppAndKeepExecutable(){
        var store=Temporary();var cfg=new Config();
        var path=store.PathName("dummy.exe");File.WriteAllText(path,"test");
        var chosen=new Target("test","Test",path,"node:12",NodePort:17892);
        cfg.Apps.Add(chosen);cfg.Apps.Add(new Target("keep","Keep","keep.exe",""));
        store.Save(cfg);
        Assert.False(cfg.RemoveApp(cfg.Apps[0]));
        Assert.False(cfg.RemoveApp(chosen with{Name="stale"}));
        Assert.True(cfg.RemoveApp(chosen));Assert.False(cfg.RemoveApp(chosen));
        store.Save(cfg);
        Assert.Equal(new[]{"codex","keep"},store.Read().Apps.Select(a=>a.Id));
        Assert.Equal("test",File.ReadAllText(path));Assert.Single(store.Read().Profiles);
    }
    [Fact] public void NoDuplicateApps(){
        var path=Path.Combine(Environment.SystemDirectory,"notepad.exe");
        Assert.True(File.Exists(path));
        var p=new LocalProgram("Editor",path);
        Assert.Single(LocalPrograms.Collect([p,p with{File=path.ToUpperInvariant()},new("web","https://invalid/a.exe"),new("unc",@"\\host\folder\foo.exe")],[]));
        Assert.Empty(LocalPrograms.Collect([p],[new("one","x",path,"")]));
    }
    [Fact] public void ThroughputAccountsForResetAndSleep(){
        var meter=new Bandwidth();Assert.Null(meter.Update([new("a","A",100,100)],1,null));
        Assert.Equal(new Rate(20,50),meter.Update([new("a","A",160,250),new("b","B",300,300)],4,"a"));
        Assert.Null(meter.Update([new("a","A",1,1)],7,null));
        Assert.Null(meter.Update([new("a","A",800,900)],40,null));
        Assert.Null(meter.Update([],43,null));
    }
    [Fact] public void QualitySkipsGaps(){
        var stats=Quality.Analyze(new int?[]{10,20,null,100,102}.Select(n=>new Sample(DateTime.Now,n)));
        Assert.Equal(5,stats.Count);Assert.Equal(4,stats.Success);Assert.Equal(102,stats.P95);Assert.Equal(6,stats.Jitter);
        Assert.Null(Quality.Analyze([]).Jitter);
    }
    [Fact] public void AiCannotAuthorizeAnAction(){
        var r=new Report(new State(false),true,true,null,null,false,0);
        var allowed=RepairPlan.Allowed(r,true,false,false);
        Assert.Equal(Remedy.StartNode,allowed[0]);
        Assert.Equal(Remedy.StartNode,RepairPlan.Read("offline\nACTION=StartNode",allowed).Action);
        Assert.Null(RepairPlan.Read("ACTION=ReviewRules",allowed).Action);
        Assert.Null(RepairPlan.Read("ACTION=StartNode extra",allowed).Action);
        Assert.Null(RepairPlan.Read("ACTION=StartNode",RepairPlan.Allowed(r,false,true,true)).Action);
        Assert.Equal(Remedy.Wait,Assert.Single(RepairPlan.Allowed(r with{Http=429},true,true,true)));
    }
}
