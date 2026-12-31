using System.Text;
namespace Manager;
public partial class Shell {
    List<(string Title,string Detail,bool? Pass)> checks=[];
    HashSet<string> demoPaths=new() { @"Codex\app\ChatGPT.exe",@"Codex\app\Codex.exe",@"Codex\bin\codex.exe",@"Applications\Code.exe" };
    void Protection(){
        var s=vm.Info;
        var top=H(Square("ShieldCheckmark",vm.Protected?Green:Orange,54).Space(r:17),
            V(T(L("防直连","Protection · ")+vm.Protection,20,Ink,640),T(L($"已匹配 {s.Covered} / {s.Total} 条规则   ·   Windows 防火墙",$"{s.Covered} / {s.Total} rules matched   ·   Windows Firewall ")+(s.Firewall?L("已启用","Enabled"):L("状态待确认","Unconfirmed")),13.5,Soft).Space(t:6)).Mid());
        Put(Card(top));
        if(!render&&scan!=null&&(!scan.Info.Firewall||CodexPaths().Any(f=>!scan.Rules.Contains(f))))Put(Card(Pair(T(L("Codex 防直连","Codex protection"),15,Ink,600),Btn(L("配置缺失规则","Add missing rules"),null,()=>GuideRules()))));
        var box=V(T(L("出站规则","Outbound rules"),17,Ink,630).Space(b:13));
        var paths=vm.Demo?new List<string>{@"Codex\app\ChatGPT.exe",@"Codex\app\Codex.exe",@"Codex\bin\codex.exe",@"Applications\Code.exe"}:scan?.Paths??[];
        foreach(string path in paths){
            bool ok=vm.Demo?demoPaths.Contains(path):scan!.Rules.Contains(path);
            bool ours=vm.Demo?path.EndsWith("Code.exe"):ok&&OwnRule(path);
            var status=H(Chip(!ok?L("未配置","Unconfigured"):ours?L("已匹配","Matched"):L("已有规则","Existing rule"),ok?Green:Orange));
            if(!ok||ours)status.Children.Add(Btn(ok?L("移除","Remove"):L("添加","Add"),null,()=>ChangeRule(path,ok),plain:true,color:ok?Red:Blue).Space(l:14));
            var caption=V(T(Path.GetFileName(path),14.5,Ink,600),T(path,12.5,Soft).Space(t:4));caption.ToolTip=path;
            box.Children.Add(Rule());box.Children.Add(Pair(caption.Space(r:15),status).Space(t:13,b:13));
        }
        if(paths.Count==0||paths.Count<s.Total)box.Children.Add(T(L("未能完整定位 Codex 程序，请检查安装状态。","Some Codex files are missing. Check installation."),14,Orange,400,true));
        Put(Card(box));Put(Help(L("规则的作用范围","Scope"),L("规则会阻止指定程序直接访问非回环地址，包括局域网。系统规则在退出管理器后仍有效。这里只检查规则配置，不代表所有子进程都受保护。","Rules block non-loopback connections including LAN and remain active after exit. A rule check does not guarantee protection for every child process.")));
    }
    void ChangeRule(string file,bool remove){
        Confirm(remove?L("移除防直连规则","Remove protection rule"):L("添加防直连规则","Add protection rule"),file+"\n\n"+(remove?L("该程序将不再受这条规则限制。","This rule will no longer restrict the app."):L("规则会影响此路径的所有实例，禁止非回环出站连接。","All instances at this path will be blocked from making non-loopback outbound connections."))+(vm.Demo?L("\n当前仅模拟此操作。","\nSimulated in preview mode."):L("\n下一步需要 Windows 管理员权限。","\nAdministrator access required.")),L("继续","Continue"),async ()=>{
            HideForm();
            if(vm.Demo){if(remove)demoPaths.Remove(file);else demoPaths.Add(file);vm.Info=vm.Info with{Covered=demoPaths.Count};Draw();Say(L("已更新示例规则","Sample rules updated"));return;}
            try{
                var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};
                start.ArgumentList.Add(remove?"--unblock":"--block");start.ArgumentList.Add(file);
                using var proc=Process.Start(start)!;await proc.WaitForExitAsync();
                Say(proc.ExitCode==0?L("规则已更新","Rules updated"):L("未修改，请检查权限或系统策略","No changes. Check permissions and policy."));await Refresh(false);
            }catch(Exception e){Say(L("操作未完成 · ","Operation failed · ")+e.Message);}
        });
    }
    void Diagnostics(){
        var box=V(Pair(H(Square("Stethoscope",Blue,48).Space(r:14),V(T(L("连接检查","Connection check"),18,Ink,630),T(L("从本机代理到 Codex 接口","Local proxy to Codex API"),13,Soft).Space(t:4)).Mid()),H(Btn(fixing?L("处理中…","Working…"):L("智能修复","Smart repair"),null,async ()=>{if(report==null)await Diagnose();if(report!=null)ReviewRepair(report,recommendation??ChoicesFor(report)[0]);}).Space(r:8),Btn(checking?L("检测中…","Testing…"):L("开始诊断","Run tests"),"Play",()=>_=Diagnose(),true))));
        if(checks.Count==0)box.Children.Add(T(L("检查本地端口、防火墙规则和应用连接，并通过当前代理进行一次未登录的接口测试。","Check ports, firewall rules and app connections, then send an unauthenticated API probe through the proxy."),14,Soft,400,true).Space(t:20));
        foreach(var row in checks){
            string c=row.Pass==true?Green:row.Pass==false?Orange:Soft;
            var left=new DockPanel();left.Children.Add(I(row.Pass==true?"CheckmarkCircle":row.Pass==false?"Alert":"Info",22,c).Space(r:12));
            left.Children.Add(V(T(row.Title,14.5,Ink,550),T(row.Detail,13,Soft,400,true).Space(t:3)));
            box.Children.Add(Rule().Space(t:15,b:15));box.Children.Add(left);
        }
        Put(Card(box));
        ReportPanel();
        var s=report?.Stats??vm.Info;
        Put(Card(V(T(L("Codex 最近 15 分钟","Codex · Last 15 minutes"),16,Ink,600),T(English?$"Handshakes {s.Handshakes?.ToString()??"—"}    Possible disconnects {s.Disconnects?.ToString()??"—"}    Retries {s.Retry?.ToString()??"—"}    Timeouts {s.Timeouts?.ToString()??"—"}":$"握手 {s.Handshakes?.ToString()??"—"} 次    疑似中断 {s.Disconnects?.ToString()??"—"} 次    重试 {s.Retry?.ToString()??"—"} 次    超时 {s.Timeouts?.ToString()??"—"} 次",14,Soft,400,true).Space(t:12))));
        Put(Help(L("如何解读结果","Understanding results"),L("HTTP 401 等响应可以说明接口可达，不能确认账号和实际对话状态。握手为零可能是连接正在复用，破折号表示暂无记录。","HTTP 401 can indicate reachability but cannot verify login or conversations. Zero handshakes may indicate reuse. A dash means no data.")));
    }
    async Task Diagnose(bool fromRepair=false){
        if(checking||busy||routing||batching||request!=null||starting||discovering||fixing&&!fromRepair){Say(L("正在检测，请稍候","Test in progress"));return;}
        checking=true;ResetReport();Draw();
        try{
            int version=revision;
            await Refresh(false);var s=vm.Info;
            if(version!=revision||!vm.Demo&&scan==null)return;
            var app=vm.C.Apps.First(a=>a.Id=="codex");
            var p=vm.C.Resolve(app);
            var installed=render||File.Exists(app.File)&&Complete(CodexPaths());
            bool listening=render||(NodeCore.Special(p.Id)?core.Owns(p.Id):Listening(p.Port));
            int via=vm.Counts.GetValueOrDefault("codex");
            checks.Add((L("Codex 安装","Codex installation"),installed?L("已定位桌面应用和命令行组件","Desktop and CLI found"):L("安装文件缺失，请先启动一次 Codex","Missing files. Launch Codex once."),installed));
            checks.Add((L("本地代理","Local proxy"),p.Name+" · "+p.Address+(listening?L(" 正在监听"," listening"):L(" 未监听"," offline")),listening));
            checks.Add((L("防直连规则","Protection rules"),L($"已匹配 {s.Covered} / {s.Total} 条规则   ·   ",$"{s.Covered} / {s.Total} matched   ·   ")+vm.Protection,vm.Protected));
            checks.Add((L("应用连接","App connections"),L($"Codex 有 {via} 条代理连接，全部受管应用有 {s.Other} 条其他远端 TCP 443 连接",$"Codex proxy connections {via} · Other remote TCP 443 connections across managed apps {s.Other}"),via>0?true:null));
            Draw();
            (int? Ms,string Note) result=listening?await Measure(p):(null,L("代理未监听，已跳过","Skipped. Proxy offline."));
            if(version!=revision)return;
            checks.Add((L("Codex 接口","Codex API"),result.Note+(result.Ms!=null?$"  ·  {result.Ms} ms":""),listening?result.Ms!=null:null));
            int? status=RecoveryPolicy.HttpStatus(result.Note);
            report=new(s with{Listening=listening},installed,vm.Running.Contains("codex"),result.Ms,status,result.Note==L("请求超时","Timed out"),via);
            bool issues=checks.Any(c=>c.Pass==false);
            Record(L("完成连接诊断","Diagnostics complete"),issues);
            Publish(5,report.Finding(),issues);
        }finally{checking=false;Draw();}
    }
    void Logs(){
        var data=vm.Feed.Where(e=>filter==0||e.Warn).ToArray();
        var box=V(Pair(T(L($"最近 {data.Length} 条",$"Recent events · {data.Length}"),16,Ink,610),Seg([L("全部","All"),L("异常","Warnings")],filter,n=>{filter=n;Draw();})).Space(b:12));
        foreach(var entry in data){
            var row=new DockPanel();row.Children.Add(Led(entry.Warn?Orange:Blue,7).Space(r:12));
            row.Children.Add(T(entry.At.ToString("MM-dd   HH:mm:ss"),13,Soft).Space(r:25));
            row.Children.Add(T(entry.Text,14,entry.Warn?Orange:Ink,400,true));
            box.Children.Add(Rule());box.Children.Add(row.Space(t:14,b:14));
        }
        if(data.Length==0)box.Children.Add(T(L("暂无记录","No entries"),14,Soft).Space(t:12));
        Put(Card(box));Put(Help(L("数据保留","Retention"),L("本机历史记录保存在当前用户的本地目录，启动时清理 7 天以前的记录。此处最多显示最近 200 条。","Local history older than 7 days is removed on startup. Up to 200 recent events are shown.")));
    }
    void Export(string name,string text){
        var save=new Microsoft.Win32.SaveFileDialog{Filter=L("文本文件|*.txt","Text files|*.txt"),FileName=$"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.txt"};
        if(save.ShowDialog(this)==true){
            File.WriteAllText(save.FileName,$"Codex Manager {Updates.Current}  ·  {(vm.Demo?L("示例数据","Preview"):L("本机数据","Local"))}  ·  {DateTime.Now:g}\n\n"+text,Encoding.UTF8);
            Say(L("已导出到所选文件","Exported"));
        }
    }
    void ExportReport(){
        if(checking||report==null){Say(L("请先完成连接诊断","Run diagnostics first"));return;}
        Export(L("连接诊断","Diagnostics"),report.Summary()+"\n\n"+report.Finding());
    }
    void ExportLog()=>Export(L("运行日志","Activity"),string.Join("\n",vm.Feed.Where(e=>filter==0||e.Warn).Select(e=>$"{e.At:g}  {e.Text}")));
    void Settings(){
        var c=vm.C;
        void Section(string title,params (string Name,string Note,UIElement Control)[] rows){
            var box=V(T(title,16,Ink,610).Space(b:5));
            foreach(var r in rows){
                var left=V(T(r.Name,14.5,Ink,500),T(r.Note,12.8,Soft,400,true).Space(t:4)).Space(r:12);
                box.Children.Add(Pair(left,r.Control).Space(t:12,b:12));if(r!=rows.Last())box.Children.Add(Rule());
            }
            Put(Card(box,19));
        }
        var tabs=Seg([L("通用","General"),L("监控与守护","Monitoring"),L("启动与代理","Startup & proxy"),L("备份恢复","Backups"),L("关于","About")],
            settingsTab,i=>{settingsTab=i;Scroller.ScrollToHome();Draw();},small?118:136);
        tabs.HorizontalAlignment=HorizontalAlignment.Left;Put(tabs,14);
        if(settingsTab==3){BackupCenter();return;}
        if(settingsTab==4){About();return;}
        if(settingsTab==0)Section(L("通用","General"),
            (L("界面语言","Language"),L("立即生效，下次启动保留选择","Applies immediately and persists after restart"),Seg(["简体中文","English"],English?1:0,SetLanguage,88)),
            (L("外观","Appearance"),L("应用于所有页面","Apply across the app"),Seg([L("浅色","Light"),L("深色","Dark"),L("跟随系统","System")],systemTheme?2:Dark?1:0,SetTheme,78)),
            (L("字体与字号","Text style"),TypeSettings.Summary(),Btn(L("调整字体","Choose font"),null,FontDialog)),
            (L("本机配置","Local setup"),L("扫描程序、验证代理并检查防直连","Find apps and check proxy and protection"),Btn(L("一键初始化","Quick setup"),null,Wizard)),
            (L("AI 辅助分析","AI analysis"),L("管理平台、账号、模型和 API Key","Manage providers, accounts, models and keys"),Btn(L("AI 服务","AI services"),null,()=>Go(8))),
            (L("软件更新","Updates"),updateNote,Btn(updating?L("请稍候…","Please wait…"):L("检查更新","Check for updates"),null,CheckUpdate)),
            (L("关闭时收至系统托盘","Close to tray"),L("在后台继续监控，右键托盘图标可退出","Monitor in background. Right-click the tray icon to exit."),Toggle(c.Tray,()=>{c.Tray=!c.Tray;Save(L("托盘设置已更新","Tray settings updated"));},L("收至托盘","Close to tray"))));
        if(settingsTab==1)Section(L("监控与守护","Monitoring"),
            (L("故障切换","Failover"),Failover.Enabled(c)?L("已开启 · 自动探测当前代理，按优先级切换","Enabled · Test and switch in priority order"):L("连续失败后验证备用代理，保留固定配置","Try backups after repeated failures. Keep pinned profiles."),Btn(L("设置优先级","Priority"),null,ConfigureRoutes)),
            (L("定时测速","Scheduled tests"),Failover.Enabled(c)?L("故障切换已包含定时测速","Included with failover"):L("定期通过当前代理访问 Codex 接口","Probe Codex through the current proxy"),Failover.Enabled(c)?Chip(L("已包含","Included"),Green):Toggle(c.Monitoring,ToggleMonitor,L("开启定时测速","Enable scheduled tests"))),
            (L("Codex 单独测速","Separate Codex tests"),L("仅在 Codex 线路不同且端口就绪时定时探测，不启动节点","Test a separate Codex route only when online. Never starts nodes."),Toggle(c.MonitorCodex,()=>{c.MonitorCodex=!c.MonitorCodex;Save(L("已更新 Codex 测速设置","Codex tests updated"));},L("Codex 单独测速","Separate Codex tests"))),
            (L("测速间隔","Test interval"),L("本机连接状态每 15 秒检查一次","Local status refreshes every 15 seconds"),Seg([L("30 秒","30 s"),L("1 分钟","1 min"),L("5 分钟","5 min")],Array.IndexOf(new[]{30,60,300},c.Interval),i=>{c.Interval=new[]{30,60,300}[i];due=DateTime.MinValue;Save(L("已更改测速间隔","Test interval updated"));})),
            (L("桌面提醒","Desktop alerts"),L("关闭弹窗后，消息仍会保留在通知中心","Messages stay in Notifications even when pop-ups are off."),Toggle(c.Alerts,()=>{c.Alerts=!c.Alerts;Save(L("已更改通知偏好","Notifications updated"));},L("桌面提醒","Desktop alerts"))),
            (L("自动恢复代理","Auto recovery"),L("连续两次失败后尝试恢复已授权客户端和自动端口，每 5 分钟最多一次","After two failures, retry approved clients and automatic ports at most once every five minutes."),Toggle(c.Recover,()=>{c.Recover=!c.Recover;Save(L("已更新自动恢复设置","Recovery settings updated"));},L("自动恢复","Auto recovery"))));
        void Browse(){
            if(Pick() is not string file)return;
            if(!ProxyDiscovery.CanStart(file)){Say(L("请选择受支持的代理客户端 EXE","Choose a supported client EXE"));return;}
            c.Client=file;c.ApprovedClient=file;Save(L("已保存代理客户端","Proxy client saved"));
        }
        if(settingsTab==2){
            var mode=LoginSetting();
            Section(L("登录启动","Windows sign-in"),
                (L("开机启动","Start at sign-in"),mode==LoginMode.Other?L("检测到其他启动项，修改前将提示确认","Another registration exists. Changes require confirmation."):
                    L("仅当前 Windows 用户登录后生效，不会自动打开 Codex","Applies to this Windows user. Does not launch Codex."),
                    Seg([L("关闭","Off"),L("主窗口","Window"),L("仅托盘","Tray")],(int)mode,SetLogin,small?68:81)),
                (L("通知与提醒","Notifications"),L("查看连接、故障切换和更新消息","Review network, failover and update messages"),Btn(Dashboard.Pages[9],null,()=>Go(9))));
        }
        var pinnedDefault=c.Apps.Any(a=>a.ProfileId=="default");
        if(settingsTab==2)Section(L("启动与代理","Startup and proxy"),
            (L("自动识别端口","Detect port"),pinnedDefault?L("有应用固定使用内置端口，已暂停自动识别","Built-in port pinned by an app. Detection paused."):Failover.Enabled(c)?L("故障切换开启期间保留所选端口","Keep the selected port during failover"):L("仅用于内置默认配置。通过 Codex 接口验证 HTTP 或 SOCKS5。","Built-in default only. Verify HTTP or SOCKS5 using the Codex API."),pinnedDefault||Failover.Enabled(c)?Chip(L("已暂停","Paused"),Soft):Toggle(ProxyDiscovery.Automatic(c,c.Profiles.FirstOrDefault(p=>p.Id=="default")??c.Selected()),()=>{
                c.AutoProxy=!(c.AutoProxy??(c.Profiles.FirstOrDefault(p=>p.Id=="default")==new Profile("default","v2rayN",10808)));
                Save(L("已更新端口识别设置","Port detection updated"));if(c.AutoProxy==true)_=Discover();
            },L("自动识别端口","Detect port"))),
            (L("代理客户端","Proxy client"),string.IsNullOrEmpty(c.Client)?L("未找到，支持 v2rayN、Clash 和 Mihomo","Not found. Supports v2rayN, Clash and Mihomo."):c.Client,Btn(L("选择文件","Browse"),"Folder",Browse)));
    }
}
