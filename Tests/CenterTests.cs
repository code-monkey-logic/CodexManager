using Manager;
using Microsoft.Win32;
using System;
using System.IO;
using System.Linq;
using Xunit;

[Collection("Language")]
public class CenterTests {
    const string Exe=@"C:\Program Files\测试\CodexManager.exe";
    static Store Temp()=>new(Path.Combine(Path.GetTempPath(),"Manager30-"+Guid.NewGuid().ToString("N")));
    [Fact]public void OnlyChangesOwnRegistration(){
        var path=@"Software\CodexManagerTests-"+Guid.NewGuid().ToString("N");
        try{
            using var run=Registry.CurrentUser.CreateSubKey(path);
            run.SetValue("Other","keep");
            Assert.Equal(LoginMode.Off,LoginLaunch.Read(run,Exe));
            LoginLaunch.Write(run,Exe,LoginMode.Window);
            Assert.Equal("\""+Exe+"\" --login",run.GetValue(LoginLaunch.Name));
            Assert.Equal(LoginMode.Window,LoginLaunch.Read(run,Exe));
            LoginLaunch.Write(run,Exe,LoginMode.Tray);
            Assert.Equal("\""+Exe+"\" --login --tray",run.GetValue(LoginLaunch.Name));
            Assert.Equal(LoginMode.Tray,LoginLaunch.Read(run,Exe));
            Assert.Equal(LoginMode.Other,LoginLaunch.Read(run,@"D:\App\CodexManager.exe"));
            Assert.Throws<InvalidOperationException>(()=>LoginLaunch.Write(run,@"D:\App\CodexManager.exe",LoginMode.Off));
            LoginLaunch.Write(run,Exe,LoginMode.Off);
            Assert.Null(run.GetValue(LoginLaunch.Name));Assert.Equal("keep",run.GetValue("Other"));
            run.SetValue(LoginLaunch.Name,"unrelated");
            Assert.Throws<InvalidOperationException>(()=>LoginLaunch.Write(run,Exe,LoginMode.Tray));
            Assert.Equal("unrelated",run.GetValue(LoginLaunch.Name));
        }finally{Registry.CurrentUser.DeleteSubKey(path,false);}
    }
    [Theory]
    [InlineData("app.exe")][InlineData("C:\\test.txt")][InlineData("C:\\bad\"name.exe")]
    public void RejectAmbiguousLaunchTarget(string app)=>Assert.Throws<ArgumentException>(()=>LoginLaunch.Command(app,LoginMode.Tray));
    [Fact]public void NeverHideInitialSetup(){
        Assert.False(LoginLaunch.StartHidden(["--login","--tray"],false));
        Assert.False(LoginLaunch.StartHidden(["--login"],true));
        Assert.True(LoginLaunch.StartHidden(["--login","--tray"],true));
        Assert.False(LoginLaunch.StartHidden(["--tray","--render"],true));
    }
    [Fact]public void UnreadDeduplicatesUntilSeen(){
        var s=Temp();var time=DateTimeOffset.Now;
        Assert.True(s.Post(2,"offline",true,time));
        Assert.False(s.Post(2,"offline",true,time.AddSeconds(30)));
        var one=Assert.Single(s.Inbox());Assert.Equal(2,one.Count);Assert.False(one.Seen);
        s.MarkSeen(one.Id);Assert.True(s.Post(2,"offline",true,time.AddSeconds(40)));
        Assert.Equal(2,s.Inbox().Count);
        s.ClearSeen();Assert.False(Assert.Single(s.Inbox()).Seen);
        s.MarkSeen();Assert.True(Assert.Single(s.Inbox()).Seen);
        Assert.Empty(s.Entries());
    }
    [Fact]public void NotificationTimeAndCategory(){
        var s=Temp();var now=DateTimeOffset.Now;
        s.Post(2,"check",true,now);
        Assert.True(s.Post(3,"check",true,now.AddSeconds(4)));
        Assert.True(s.Post(2,"check",true,now.AddMinutes(6)));
        s.Post(5,"expired",true,now.AddDays(-8));Assert.Equal(3,s.Inbox().Count);
        Assert.Throws<ArgumentException>(()=>s.Post(10,"invalid",true,now));
    }
    [Fact]public void NotificationLimitAndRestore(){
        var store=Temp();var time=DateTimeOffset.Now;
        for(int i=0;i<105;i++)store.Post(5,"event-"+i,true,time);
        store.MarkSeen(store.Inbox()[0].Id);
        var reloaded=new Store(store.PathName("."));
        var rows=reloaded.Inbox();
        Assert.Equal(100,rows.Count);Assert.Equal("event-104",rows[0].Text);
        Assert.True(rows[0].Seen);Assert.Equal("event-5",rows[^1].Text);
    }
    [Fact]public void MutingKeepsMessages(){
        var s=Temp();
        var until=DateTimeOffset.UtcNow.AddHours(1);s.SetQuiet(until);
        Assert.Equal(until.ToUnixTimeSeconds(),s.QuietUntil().ToUnixTimeSeconds());
        s.Post(5,"diagnostic",true,DateTimeOffset.Now);
        Assert.Single(s.Inbox());s.SetQuiet(DateTimeOffset.UnixEpoch);
        Assert.Equal(DateTimeOffset.UnixEpoch,s.QuietUntil());
    }
    [Fact]public void BilingualCenter(){
        try{
            I18n.English=true;Assert.Equal(9,Dashboard.Pages.Length);Assert.Equal("Notifications",Dashboard.Pages[8]);
            I18n.English=false;Assert.Equal("控制中心",Dashboard.Pages[0]);Assert.Equal("通知中心",Dashboard.Pages[8]);
        }finally{I18n.English=false;}
    }
}
