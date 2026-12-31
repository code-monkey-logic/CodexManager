using Microsoft.Win32;
using Forms=System.Windows.Forms;
namespace Manager;

internal enum LoginMode { Off,Window,Tray,Other }
internal static class LoginLaunch {
    internal const string RunPath=@"Software\Microsoft\Windows\CurrentVersion\Run";
    internal const string Name="CodexManager";
    internal static string Command(string exe,LoginMode mode){
        if(!Path.IsPathFullyQualified(exe)||exe.Contains('"')||!exe.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException(nameof(exe));
        return mode switch{
            LoginMode.Window=>"\""+exe+"\" --login",
            LoginMode.Tray=>"\""+exe+"\" --login --tray",
            _=>throw new ArgumentOutOfRangeException(nameof(mode))
        };
    }
    internal static LoginMode Read(RegistryKey? run,string exe){
        var value=run?.GetValue(Name,null,RegistryValueOptions.DoNotExpandEnvironmentNames);
        if(value==null)return LoginMode.Off;
        foreach(var mode in new[]{LoginMode.Window,LoginMode.Tray})
            if(string.Equals(value as string,Command(exe,mode),StringComparison.OrdinalIgnoreCase))return mode;
        return LoginMode.Other;
    }
    internal static void Write(RegistryKey run,string exe,LoginMode mode,bool replace=false){
        if(Read(run,exe)==LoginMode.Other&&!replace)throw new InvalidOperationException();
        if(mode==LoginMode.Off)run.DeleteValue(Name,false);
        else{
            string command=Command(exe,mode);
            if(command.Length>260)throw new InvalidOperationException(L("程序路径太长，请移到更短的路径后重试","Executable path too long for login startup"));
            run.SetValue(Name,command,RegistryValueKind.String);
        }
        if(Read(run,exe)!=mode)throw new IOException();
    }
    internal static bool StartHidden(string[] args,bool configured)=>configured&&args.Contains("--tray")&&!args.Contains("--render");
}
public partial class Shell {
    LoginMode LoginSetting(){
        if(render)return LoginMode.Off;
        try{using var key=Registry.CurrentUser.OpenSubKey(LoginLaunch.RunPath);return LoginLaunch.Read(key,Environment.ProcessPath!);}
        catch{return LoginMode.Other;}
    }
    void SetLogin(int index){
        if(render)return;
        var mode=(LoginMode)index;
        void Apply(bool replace){
            HideForm();
            try{
                using var key=Registry.CurrentUser.CreateSubKey(LoginLaunch.RunPath);
                LoginLaunch.Write(key,Environment.ProcessPath!,mode,replace);
                var note=mode switch{
                    LoginMode.Off=>L("已关闭登录启动","Login startup disabled"),
                    LoginMode.Tray=>L("登录后将启动到托盘","Will start in the tray at sign-in"),
                    _=>L("登录后将打开控制中心","Will open Control Center at sign-in")
                };
                Record(note);Say(note);Draw();
            }catch(Exception e){Say(L("无法更改登录启动设置 · ","Could not change login startup · ")+e.Message);}
        }
        if(LoginSetting()==LoginMode.Other){
            Confirm(L("发现其他启动项","Another startup entry exists"),
                L("当前用户已有同名启动项，可能来自其他安装目录。是否更改？","An entry with this name already exists, possibly from another copy. Change it?"),
                L("更改","Change"),()=>Apply(true));return;
        }
        Apply(false);
    }
    void SetupTray(){
        tray=new Forms.NotifyIcon{Text="Codex Manager",Visible=true,Icon=System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!)??System.Drawing.SystemIcons.Application};
        var menu=new Forms.ContextMenuStrip();
        Forms.ToolStripMenuItem Item(string text,Action run){
            var item=new Forms.ToolStripMenuItem(text);
            item.Click+=(_,_)=>run();menu.Items.Add(item);return item;
        }
        var status=Item("Codex Manager",()=>Restore(0));
        var heading=new System.Drawing.Font(menu.Font,System.Drawing.FontStyle.Bold);
        status.Font=heading;menu.Disposed+=(_,_)=>heading.Dispose();
        var inbox=Item(Dashboard.Pages[9],()=>Restore(9));
        menu.Items.Add(new Forms.ToolStripSeparator());
        var launch=Item(L("启动 Codex","Start Codex"),()=>{Restore(0);StartTarget(vm.C.Apps.First(a=>a.Id=="codex"));});
        var routes=Item(L("切换默认代理","Switch default proxy"),()=>{});
        var speed=Item(L("立即测速","Test now"),async ()=>{
            if(Exclusive||Overlay.Visibility==Visibility.Visible)return;
            var p=vm.Current;
            var previous=latest.GetValueOrDefault(p.Url);
            await TestNow(p);
            if(latest.TryGetValue(p.Url,out var sample)&&sample!=previous)
                Publish(3,sample.Ms.HasValue?p.Name+" · "+sample.Ms+" ms":L("代理测速失败","Proxy test failed"),!sample.Ms.HasValue,true);
        });
        var inspect=Item(L("开始诊断","Run diagnostics"),()=>{Restore(5);_=Diagnose();});
        var monitor=Item("",ToggleMonitor);
        menu.Items.Add(new Forms.ToolStripSeparator());
        Item(Dashboard.Pages[3],()=>Restore(3));
        Item(Dashboard.Pages[8],()=>Restore(8));
        var mute=Item("",ToggleQuiet);
        Item(Dashboard.Pages[7],()=>Restore(7));
        menu.Items.Add(new Forms.ToolStripSeparator());
        Item(L("退出管理器","Exit Manager"),Quit);
        menu.Opening+=(_,_)=>{
            bool free=!Exclusive&&Overlay.Visibility!=Visibility.Visible;
            status.Text=Dashboard.Pages[0]+"   ·   "+vm.Health;
            inbox.Text=Dashboard.Pages[9]+"   ("+Unread+")";
            launch.Text=vm.Running.Contains("codex")?L("打开 Codex","Open Codex"):L("启动 Codex","Start Codex");
            launch.Enabled=speed.Enabled=inspect.Enabled=routes.Enabled=free;
            routes.Text=L("默认代理","Default proxy")+"   ·   "+vm.Current.Name.Replace("&","&&");
            monitor.Text=Failover.Enabled(vm.C)?L("定时测速由故障切换管理","Scheduled tests managed by failover"):L("定时测速","Scheduled tests");
            monitor.Checked=vm.C.Monitoring||Failover.Enabled(vm.C);
            monitor.Enabled=free&&!Failover.Enabled(vm.C);
            mute.Text=QuietLabel();mute.Checked=Quiet;
            foreach(var stale in routes.DropDownItems.Cast<Forms.ToolStripItem>().ToArray())stale.Dispose();
            foreach(var item in vm.C.Profiles){
                var entry=new Forms.ToolStripMenuItem(item.Name.Replace("&","&&")+"  ·  "+item.Port){Checked=item.Id==vm.C.Active};
                entry.Click+=(_,_)=>{if(item.Id==vm.C.Active||Exclusive||Overlay.Visibility==Visibility.Visible)return;
                    if(vm.C.FailoverEnabled&&!vm.C.Priority.Contains(item.Id)){Reveal();ConfirmProxyChoice(item);}
                    else SelectProfile(item);};
                routes.DropDownItems.Add(entry);
            }
        };
        tray.ContextMenuStrip=menu;
        tray.DoubleClick+=(_,_)=>Restore(0);
        tray.BalloonTipClicked+=(_,_)=>Restore(9);
    }
}
