using Manager;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Xunit;
using Windows.Management.Deployment;

[Collection("Language")]
public class TypeTests {
    [Fact]public void PackageDetectionMatchesV3(){
        const string family="OpenAI.Codex_2p2nqsd0c76g0";
        var legacy=new PackageManager().FindPackagesForUser("",family).Select(p=>p.InstalledLocation.Path).Where(d=>Directory.Exists(Path.Combine(d,"app"))).Order().ToArray();
        var direct=Native.PackageDirectories(family).Where(d=>Directory.Exists(Path.Combine(d,"app"))).Order().ToArray();
        Assert.Equal(legacy,direct);
        foreach(var path in legacy.SelectMany(d=>new[]{"ChatGPT.exe","Codex.exe"}.Select(name=>Path.Combine(d,"app",name))).Where(File.Exists))
            Assert.Contains(path,Native.CodexPaths());
        Assert.Empty(Native.PackageDirectories("Missing.Example_2p2nqsd0c76g0"));
    }
    [Fact]public void LocalFontsOnly(){
        Assert.Equal("Microsoft YaHei UI",TypeSettings.Resolve("Auto",_=>false));
        Assert.Equal("MiSans",TypeSettings.Resolve("Auto",f=>f=="MiSans"));
        Assert.Equal("Noto Sans SC",TypeSettings.Resolve("MiSans",f=>f=="Noto Sans SC"));
        Assert.Equal("PingFang SC",TypeSettings.Resolve("Auto",_=>true));
        Assert.Equal("DengXian",TypeSettings.Resolve("DengXian",_=>true));
        Assert.Equal("Microsoft YaHei UI",TypeSettings.Resolve("https://invalid.example/font",_=>false));
    }
    [Fact]public void StylesAreMonotone(){
        foreach(var d in new[]{12.5,14,16,26}){
            Assert.Equal(d,TypeSettings.Points(d,0));
            Assert.True(TypeSettings.Points(d,1)>d);
            Assert.True(TypeSettings.Points(d,2)>TypeSettings.Points(d,1));
        }
    }
    [Fact]public void RestoringSnapshotRestoresTypeface(){
        var dir=Path.Combine(Path.GetTempPath(),"type-"+Guid.NewGuid().ToString("N"));
        var s=new Store(dir);s.Save(new Config());
        var before=File.ReadAllBytes(s.PathName("settings.json"));
        s.ChangeLook(s.Look() with{Face="MiSans",TextScale=2});
        Assert.Equal("MiSans",new Store(dir).Look().Face);
        Assert.Equal(2,s.Look().TextScale);
        s.ChangeLook(s.Look() with{Face="Microsoft YaHei UI",TextScale=0});
        var recent=s.Copies().First();
        Assert.Contains("MiSans",recent.Diff(s.Read(),s.Look()));
        s.Restore(recent);
        Assert.Equal("MiSans",s.Look().Face);
        Assert.Equal(2,s.Look().TextScale);
        Assert.Equal(before,File.ReadAllBytes(s.PathName("settings.json")));
        File.WriteAllText(s.PathName("typography.txt"),"invalid\n-1");
        Assert.Equal("Auto",s.Look().Face);
        Assert.Equal(1,s.Look().TextScale);
    }
    [Fact]public void LegacyPreferencesHaveDefaults(){
        var prefs=JsonSerializer.Deserialize<Preferences>("""{"English":true,"Dark":false,"SystemTheme":true}""")!;
        Assert.True(prefs.English);Assert.True(prefs.SystemTheme);
        Assert.Equal("Auto",prefs.Face);Assert.Equal(1,prefs.TextScale);
    }
    [Fact] public void LatencyExtremesAndGaps(){
        var t=DateTime.Now;var values=new int?[]{82,10,870,null,48,91,null,45};
        var samples=values.Select((ms,i)=>new Sample(t.AddMilliseconds(i),ms)).ToArray();
        var reduced=LatencyPlot.Reduce(samples,t,15).ToList();
        Assert.Equal(values,reduced.Select(s=>s.Ms));
        var bounds=LatencyPlot.Range(reduced);
        Assert.True(bounds.Min<=10&&bounds.Max>=870);
        Assert.Equal((0d,30d),LatencyPlot.Range([]));
        var good=samples.Where(s=>s.Ms!=null).ToArray();
        var line=LatencyPlot.Reduce(good,t,60).ToList();
        Assert.Contains(good[0],line);Assert.Contains(good[^1],line);
        Assert.Equal(870,line.Max(p=>p.Ms));Assert.Equal(10,line.Min(p=>p.Ms));
    }
    [Fact] public void NoLargeGraphicsDependencies(){
        var assembly=typeof(UI).Assembly;
        Assert.DoesNotContain(assembly.GetReferencedAssemblies(),a=>a.Name is "Wpf.Ui" or "Microsoft.Windows.SDK.NET" or "SkiaSharp" or "LiveChartsCore");
        using var stream=assembly.GetManifestResourceStream("Manager.symbols")!;
        using var r=new StreamReader(stream);
        var text=r.ReadToEnd();
        Assert.Contains("GridFilled|",text);Assert.Contains("GlobeRegular|",text);
    }
}
