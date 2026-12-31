using Manager;
using Xunit;
using System.Linq;
using System.Text.Json;

[CollectionDefinition("Language", DisableParallelization=true)]
public class LanguageCollection {}

[Collection("Language")]
public class LanguageTests {
    [Fact] public void LiveLanguageSwitchPreservesDataAndState(){
        var dashboard=new Dashboard{Info=new State(true,Covered:4,Total:4,Firewall:true)};
        var cfg=JsonSerializer.Serialize(dashboard.C);
        var report=new Report(dashboard.Info,true,true,88,401,false,3);
        var keys=Preset.All.Select(p=>(p.Key,p.Id,p.Base,p.Group,p.Model)).ToArray();
        try{
            I18n.English=true;
            Assert.Equal("Control Center",Dashboard.Pages[0]);
            Assert.Equal("Settings",Dashboard.Pages[7]);
            Assert.Equal("Enabled",dashboard.Protection);
            Assert.True(dashboard.Protected);
            Assert.Contains("English",report.Prompt());
            Assert.Contains("HTTP 401",report.Summary());
            Assert.Contains("API reachable",report.Finding());
            Assert.Equal(401,RecoveryPolicy.HttpStatus("HTTP 401 · API reachable"));
            Assert.All(Preset.All,p=>{
                Assert.DoesNotMatch("[一-龥]",p.Display);
                Assert.DoesNotMatch("[一-龥]",I18n.Category(p.Group));
                Assert.True(p.Matches(p.Display));
            });
            Assert.Equal(keys,Preset.All.Select(p=>(p.Key,p.Id,p.Base,p.Group,p.Model)).ToArray());
        }finally{I18n.English=false;}
        Assert.Equal("设置",Dashboard.Pages[7]);
        Assert.Equal("已启用",dashboard.Protection);
        Assert.Contains("中文",report.Prompt());
        Assert.Equal(cfg,JsonSerializer.Serialize(dashboard.C));
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompleteProtectionStaysIncomplete(bool english){
        try{
            I18n.English=english;
            var dashboard=new Dashboard{Info=new State(true,Covered:1,Total:2,Firewall:true)};
            Assert.False(dashboard.Protected);
            dashboard.Info=new State(true,Covered:2,Total:2,Firewall:false);
            Assert.False(dashboard.Protected);
            dashboard.Info=new State(true,Firewall:true);
            Assert.False(dashboard.Protected);
        }finally{I18n.English=false;}
    }
}
