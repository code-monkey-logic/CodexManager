using System.Text;
namespace Manager;
public partial class Shell {
    List<(string Title,string Detail,bool? Pass)> checks=[];
    HashSet<string> demoPaths=new() { @"Codex\app\ChatGPT.exe",@"Codex\app\Codex.exe",@"Codex\bin\codex.exe",@"Applications\Code.exe" };
    void Protection(){
        var s=vm.Info;
        var top=H(Square("ShieldCheckmark",vm.Protected?Green:Orange,54).Space(r:17),
            V(T("防直连"+vm.Protection,20,Ink,640),T($"已匹配 {s.Covered} / {s.Total} 条规则   ·   Windows 防火墙"+(s.Firewall?"已启用":"状态待确认"),13.5,Soft).Space(t:6)).Mid());
        Put(Card(top));
        if(!render&&scan!=null&&(!scan.Info.Firewall||CodexPaths().Any(f=>!scan.Rules.Contains(f))))Put(Card(Pair(T("Codex 防直连",15,Ink,600),Btn("配置缺失规则",null,()=>GuideRules()))));
        var box=V(T("出站规则",17,Ink,630).Space(b:13));
        var paths=vm.Demo?new List<string>{@"Codex\app\ChatGPT.exe",@"Codex\app\Codex.exe",@"Codex\bin\codex.exe",@"Applications\Code.exe"}:scan?.Paths??[];
        foreach(string path in paths){
            bool ok=vm.Demo?demoPaths.Contains(path):scan!.Rules.Contains(path);
            bool ours=vm.Demo?path.EndsWith("Code.exe"):ok&&OwnRule(path);
            var status=H(Chip(!ok?"未配置":ours?"已匹配":"已有规则",ok?Green:Orange));
            if(!ok||ours)status.Children.Add(Btn(ok?"移除":"添加",null,()=>ChangeRule(path,ok),plain:true,color:ok?Red:Blue).Space(l:14));
            var caption=V(T(Path.GetFileName(path),14.5,Ink,600),T(path,12.5,Soft).Space(t:4));caption.ToolTip=path;
            box.Children.Add(Rule());box.Children.Add(Pair(caption.Space(r:15),status).Space(t:13,b:13));
        }
        if(paths.Count==0||paths.Count<s.Total)box.Children.Add(T("未能完整定位 Codex 程序，请检查安装状态。",14,Orange,400,true));
        Put(Card(box));Put(Help("规则的作用范围","规则会阻止指定程序直接访问非回环地址，包括局域网。系统规则在退出管理器后仍有效。这里只检查规则配置，不代表所有子进程都受保护。"));
    }
    void ChangeRule(string file,bool remove){
        Confirm(remove?"移除防直连规则":"添加防直连规则",file+"\n\n"+(remove?"该程序将不再受这条规则限制。":"规则会影响此路径的所有实例，禁止非回环出站连接。")+(vm.Demo?"\n当前仅模拟此操作。":"\n下一步需要 Windows 管理员权限。"),"继续",async ()=>{
            HideForm();
            if(vm.Demo){if(remove)demoPaths.Remove(file);else demoPaths.Add(file);vm.Info=vm.Info with{Covered=demoPaths.Count};Draw();Say("已更新示例规则");return;}
            try{
                var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};
                start.ArgumentList.Add(remove?"--unblock":"--block");start.ArgumentList.Add(file);
                using var proc=Process.Start(start)!;await proc.WaitForExitAsync();
                Say(proc.ExitCode==0?"规则已更新":"未修改，请检查权限或系统策略");await Refresh(false);
            }catch(Exception e){Say("操作未完成 · "+e.Message);}
        });
    }
    void Diagnostics(){
        var box=V(Pair(H(Square("Stethoscope",Blue,48).Space(r:14),V(T("连接检查",18,Ink,630),T("从本机代理到 Codex 接口",13,Soft).Space(t:4)).Mid()),H(Btn(fixing?"处理中…":"一键修复",null,()=>_=Repair()).Space(r:8),Btn(checking?"检测中…":"开始诊断","Play",()=>_=Diagnose(),true))));
        if(checks.Count==0)box.Children.Add(T("检查本地端口、防火墙规则和应用连接，并通过当前代理进行一次未登录的接口测试。",14,Soft,400,true).Space(t:20));
        foreach(var row in checks){
            string c=row.Pass==true?Green:row.Pass==false?Orange:Soft;
            var left=new DockPanel();left.Children.Add(I(row.Pass==true?"CheckmarkCircle":row.Pass==false?"Alert":"Info",22,c).Space(r:12));
            left.Children.Add(V(T(row.Title,14.5,Ink,550),T(row.Detail,13,Soft,400,true).Space(t:3)));
            box.Children.Add(Rule().Space(t:15,b:15));box.Children.Add(left);
        }
        Put(Card(box));
        ReportPanel();
        var s=report?.Stats??vm.Info;
        Put(Card(V(T("Codex 最近 15 分钟",16,Ink,600),T($"握手 {s.Handshakes?.ToString()??"—"} 次    疑似中断 {s.Disconnects?.ToString()??"—"} 次    重试 {s.Retry?.ToString()??"—"} 次    超时 {s.Timeouts?.ToString()??"—"} 次",14,Soft,400,true).Space(t:12))));
        Put(Help("如何解读结果","HTTP 401 等响应可以说明接口可达，不能确认账号和实际对话状态。握手为零可能是连接正在复用，破折号表示暂无记录。"));
    }
    async Task Diagnose(bool fromRepair=false){
        if(checking||busy||request!=null||starting||discovering||fixing&&!fromRepair){Say("正在检测，请稍候");return;}
        checking=true;ResetReport();Draw();
        try{
            int version=revision;
            await Refresh(false);var s=vm.Info;
            if(version!=revision||!vm.Demo&&scan==null)return;
            var app=vm.C.Apps.First(a=>a.Id=="codex");
            var p=vm.C.Resolve(app);
            var installed=render||File.Exists(app.File)&&Complete(CodexPaths());
            bool listening=render||Listening(p.Port);
            int via=vm.Counts.GetValueOrDefault("codex");
            checks.Add(("Codex 安装",installed?"已定位桌面应用和命令行组件":"安装文件缺失，请先启动一次 Codex",installed));
            checks.Add(("本地代理",p.Name+" · "+p.Address+(listening?" 正在监听":" 未监听"),listening));
            checks.Add(("防直连规则",$"已匹配 {s.Covered} / {s.Total} 条规则   ·   "+vm.Protection,vm.Protected));
            checks.Add(("应用连接",$"Codex 有 {via} 条代理连接，全部受管应用有 {s.Other} 条其他远端 TCP 443 连接",via>0?true:null));
            Draw();
            (int? Ms,string Note) result=listening?await Measure(p):(null,"代理未监听，已跳过");
            if(version!=revision)return;
            checks.Add(("Codex 接口",result.Note+(result.Ms!=null?$"  ·  {result.Ms} ms":""),listening?result.Ms!=null:null));
            int? status=RecoveryPolicy.HttpStatus(result.Note);
            report=new(s with{Listening=listening},installed,vm.Running.Contains("codex"),result.Ms,status,result.Note=="请求超时",via);
            Record("完成连接诊断",checks.Any(c=>c.Pass==false));
        }finally{checking=false;Draw();}
    }
    void Logs(){
        var data=vm.Feed.Where(e=>filter==0||e.Warn).ToArray();
        var box=V(Pair(T($"最近 {data.Length} 条",16,Ink,610),Seg(["全部","异常"],filter,n=>{filter=n;Draw();})).Space(b:12));
        foreach(var entry in data){
            var row=new DockPanel();row.Children.Add(Led(entry.Warn?Orange:Blue,7).Space(r:12));
            row.Children.Add(T(entry.At.ToString("MM-dd   HH:mm:ss"),13,Soft).Space(r:25));
            row.Children.Add(T(entry.Text,14,entry.Warn?Orange:Ink,400,true));
            box.Children.Add(Rule());box.Children.Add(row.Space(t:14,b:14));
        }
        if(data.Length==0)box.Children.Add(T("暂无记录",14,Soft).Space(t:12));
        Put(Card(box));Put(Help("数据保留","本机历史记录保存在当前用户的本地目录，启动时清理 7 天以前的记录。此处最多显示最近 200 条。"));
    }
    void Export(string name,string text){
        var save=new Microsoft.Win32.SaveFileDialog{Filter="文本文件|*.txt",FileName=$"{name}-{DateTime.Now:yyyyMMdd-HHmmss}.txt"};
        if(save.ShowDialog(this)==true){
            File.WriteAllText(save.FileName,$"Codex Manager {Updates.Current}  ·  {(vm.Demo?"示例数据":"本机数据")}  ·  {DateTime.Now:g}\n\n"+text,Encoding.UTF8);
            Say("已导出到所选文件");
        }
    }
    void ExportReport(){
        if(checking||report==null){Say("请先完成连接诊断");return;}
        Export("连接诊断",report.Summary()+"\n\n"+report.Finding());
    }
    void ExportLog()=>Export("运行日志",string.Join("\n",vm.Feed.Where(e=>filter==0||e.Warn).Select(e=>$"{e.At:g}  {e.Text}")));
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
        Section("通用",
            ("外观","应用于所有页面",Seg(["浅色","深色"],Dark?1:0,i=>{if((i==1)!=Dark)Theme();})),
            ("本机配置","扫描程序、验证代理并检查防直连",Btn("一键初始化",null,Wizard)),
            ("AI 辅助分析","管理平台、账号、模型和 API Key",Btn("AI 服务",null,()=>Go(8))),
            ("软件更新",updateNote,Btn(updating?"请稍候…":"检查更新",null,CheckUpdate)),
            ("关闭时收至系统托盘","在后台继续监控，右键托盘图标可退出",Toggle(c.Tray,()=>{c.Tray=!c.Tray;Save("托盘设置已更新");},"收至托盘")));
        Section("监控与守护",
            ("定时测速","定期通过当前代理访问 Codex 接口",Toggle(c.Monitoring,ToggleMonitor,"开启定时测速")),
            ("测速间隔","本机连接状态每 15 秒检查一次",Seg(["30 秒","1 分钟","5 分钟"],Array.IndexOf(new[]{30,60,300},c.Interval),i=>{c.Interval=new[]{30,60,300}[i];due=DateTime.MinValue;Save("已更改测速间隔");})),
            ("断开提醒","本地端口停止监听时通知我",Toggle(c.Alerts,()=>{c.Alerts=!c.Alerts;Save("已更改通知偏好");},"断开提醒")),
            ("自动恢复代理","连续两次失败后尝试恢复已授权客户端和自动端口，每 5 分钟最多一次",Toggle(c.Recover,()=>{c.Recover=!c.Recover;Save("已更新自动恢复设置");},"自动恢复")));
        void Browse(){
            if(Pick() is not string file)return;
            if(!ProxyDiscovery.CanStart(file)){Say("请选择受支持的代理客户端 EXE");return;}
            c.Client=file;c.ApprovedClient=file;Save("已保存代理客户端");
        }
        Section("启动与代理",
            ("自动识别端口","仅用于内置默认配置。通过 Codex 接口验证 HTTP 或 SOCKS5。",Toggle(ProxyDiscovery.Automatic(c,c.Profiles.FirstOrDefault(p=>p.Id=="default")??c.Selected()),()=>{
                c.AutoProxy=!(c.AutoProxy??(c.Profiles.FirstOrDefault(p=>p.Id=="default")==new Profile("default","v2rayN",10808)));
                Save("已更新端口识别设置");if(c.AutoProxy==true)_=Discover();
            },"自动识别端口")),
            ("代理客户端",string.IsNullOrEmpty(c.Client)?"未找到，支持 v2rayN、Clash 和 Mihomo":c.Client,Btn("选择文件","Folder",Browse)));
    }
}
