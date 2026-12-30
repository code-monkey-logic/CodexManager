using System.Text.Json;
namespace Manager;
public partial class Shell {
    bool probing;
    async Task Refresh(bool feedback){
        if(busy)return;
        if(vm.Demo){if(feedback){Say("示例状态已刷新");Draw();}return;}
        busy=true;var version=revision;
        try{
            var cfg=JsonSerializer.Deserialize<Config>(JsonSerializer.Serialize(vm.C))!;
            var state=await Task.Run(()=>Inspect(cfg));
            if(revision!=version)return;
            var before=vm.Info;
            if(scan!=null&&before.Listening&&!state.Info.Listening){
                Record("本地代理已停止监听",true);
                if(vm.C.Alerts)tray?.ShowBalloonTip(3000,"Codex Manager","代理端口未监听，请检查代理客户端。",System.Windows.Forms.ToolTipIcon.Warning);
            }
            if(scan!=null&&cfg.Alerts&&DateTime.Now-lastWarning>TimeSpan.FromMinutes(5)){
                string? warning=state.Info.Covered<state.Info.Total&&before.Covered==before.Total?"程序路径或规则发生变化，请核对防直连。":
                    state.Info.Timeouts>before.Timeouts||state.Info.Disconnects>before.Disconnects||state.Info.Retry>=3&&state.Info.Retry>before.Retry?"检测到近期重试或连接异常，请查看连接诊断。":null;
                if(warning!=null){lastWarning=DateTime.Now;Record(warning,true);tray?.ShowBalloonTip(4000,"Codex Manager",warning,System.Windows.Forms.ToolTipIcon.Warning);}
            }
            scan=state;vm.Info=state.Info;vm.Running=state.Running;vm.Counts=state.Counts;
            if(tray!=null)tray.Text="Codex Manager · "+vm.Health;
            if(feedback)Say("本机状态已更新");
            if(feedback||page is 0 or 1 or 3 or 4 or 5)Draw();
        }catch(Exception e){
            scan=null;vm.Info=new();vm.Running.Clear();vm.Counts.Clear();Draw();Say("无法读取本机状态 · "+e.Message);Record("本机状态读取失败 · "+e.GetType().Name,true);
        }finally{busy=false;}
    }
    async Task Tick(){
        if(vm.Demo||checking||busy||discovering||fixing||starting||probing)return;
        await Refresh(false);
        if(scan==null)return;
        outages=vm.Info.Listening?0:outages+1;
        if(!vm.Demo&&vm.C.Monitoring&&DateTime.Now>=backoff&&vm.Info.Listening&&DateTime.Now>=due&&!checking&&!probing){
            due=DateTime.Now.AddSeconds(vm.C.Interval);await TestNow(null,true);
        }
        await Recover();
    }
    void ToggleMonitor(){
        vm.C.Monitoring=!vm.C.Monitoring;due=DateTime.MinValue;Save(vm.C.Monitoring?"已开启定时测速":"已关闭定时测速");
        if(vm.C.Monitoring&&!vm.Demo)_=Tick();
    }
    async Task<(int? Ms,string Note)> Measure(Profile p){
        var state=vm;int version=revision;
        (int? Ms,string Note) result=state.Demo?(86,"HTTP 401 · 接口可达"):await Probe(p);
        if(state!=vm||version!=revision)return result;
        if(p==vm.Current&&RecoveryPolicy.BackOff(result.Note)){
            backoff=DateTime.Now.AddMinutes(5);failedTests=0;
            Record("限流或上游错误，暂停自动测速与恢复 5 分钟",true);
        }else if(p==vm.Current&&result.Ms!=null){backoff=DateTime.MinValue;failedTests=0;}
        var sample=new Sample(DateTime.Now,result.Ms);
        if(p==vm.Current){
            vm.Data.Add(sample);vm.Data.RemoveAll(x=>x.At<DateTime.Now.AddDays(-7));
        }
        if(!vm.Demo)store!.Add(p,sample);
        Record($"{p.Name}  ·  {result.Note}"+(result.Ms!=null?$"  ·  {result.Ms} ms":""),result.Ms==null);
        return result;
    }
    async Task TestNow(Profile? target=null,bool quiet=false){
        if(probing||checking||fixing){if(!quiet)Say("正在测速，请稍候");return;}
        probing=true;
        try{
            var p=target??vm.Current;if(!quiet)Say("正在测试 "+p.Name+"…");
            var version=revision;var r=await Measure(p);
            if(version==revision&&p==vm.Current)failedTests=r.Ms==null&&!RecoveryPolicy.BackOff(r.Note)?failedTests+1:0;
            if(!quiet)Say(p.Name+"  ·  "+r.Note+(r.Ms!=null?$"  ·  {r.Ms} ms":""));
            if(!quiet||page is 0 or 3 or 6)Draw();
        }finally{probing=false;}
    }
    static void StartFile(string file){
        if(!File.Exists(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new IOException("请在设置中选择正确的程序位置。");
        using var process=Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)!});
    }
    void GuideRules(Target? resume=null){
        if(!Complete(CodexPaths())){
            Confirm("未找到完整的 Codex 安装","请先安装并打开一次 Codex，然后重新扫描。未更改任何规则。","查看状态",()=>Go(4));return;
        }
        if(scan!=null&&!scan.Info.Firewall){
            Confirm("请检查 Windows 防火墙","请确认防火墙已启用且允许本地规则，然后刷新安全防护页。","查看状态",()=>Go(4));return;
        }
        Confirm("配置 Codex 防直连","将申请管理员权限，并列出缺少规则的 Codex 程序。确认后将阻止这些程序直接访问外网及局域网，只允许本机回环连接。规则退出后仍有效，可在安全防护页移除。","检查并配置",async ()=>{
            HideForm();
            try{
                var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};
                info.ArgumentList.Add("--protect-codex");
                using var proc=Process.Start(info)!;await proc.WaitForExitAsync();
                await Refresh(false);
                if(proc.ExitCode!=0){Go(4);Say("未完成配置，请核对安全防护页");return;}
                if(resume!=null&&vm.C.Apps.Contains(resume))StartTarget(resume);else {Say("Codex 防直连已配置");if(page==5)await Diagnose();}
            }catch(Exception ex){Say("未完成授权 · "+ex.Message);}
        });
    }
    async Task<Profile?> Prepare(Target a,Profile p){
        var cfg=vm.C;int rev=revision;
        bool auto=ProxyDiscovery.Automatic(cfg,p);
        if(Listening(p.Port)&&(!auto||ProxyDiscovery.Running(p.Port).Any(x=>x.Port==p.Port)))return p;
        if(auto&&ProxyDiscovery.Running(p.Port).Count>0){
            Say("正在验证代理端口…");
            if(await ProxyDiscovery.Detect(p) is Profile found)return Use(found);
        }
        if(rev!=revision||cfg!=vm.C)return null;
        var file=cfg.Client;
        if(!ProxyDiscovery.CanStart(file)){
            Confirm("未找到可用的代理","请先启动代理，或在设置中选择 v2rayN、Clash 或 Mihomo 客户端。","打开设置",()=>Go(7));return null;
        }
        if(file!=cfg.ApprovedClient){
            Confirm("启动本地代理？","请核对程序路径。允许后，代理未监听时将自动启动此程序。\n\n"+file,"允许并启动",()=>{
                if(cfg!=vm.C||rev!=revision)return;
                cfg.ApprovedClient=file;Save("已允许启动代理客户端");StartTarget(a);
            });return null;
        }
        var instances=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file));
        foreach(var instance in instances)instance.Dispose();
        if(instances.Length==0)StartFile(file);
        Say("等待本机代理就绪…");
        for(int i=0;i<20&&rev==revision;i++){
            await Task.Delay(600);
            if(!auto&&Listening(p.Port))return p;
            if(auto&&ProxyDiscovery.Running(p.Port).Count>0&&i%4==0){
                if(await ProxyDiscovery.Detect(p) is Profile next)return Use(next);
                break;
            }
        }
        Say("代理未就绪，请检查节点、协议和端口");return null;
        Profile? Use(Profile next){
            if(cfg!=vm.C||rev!=revision)return null;
            if(p!=next){
                cfg.Profiles[cfg.Profiles.IndexOf(p)]=next;cfg.AutoProxy=true;
                Save("已识别 "+next.Name+" · "+next.Address);
            }
            return next;
        }
    }
    bool starting;
    async void StartTarget(Target a){
        HideForm();
        if(render)return;
        if(starting||discovering||fixing){Say("正在进行启动检查");return;}
        var state=vm;var p=vm.C.Resolve(a);
        if(!File.Exists(a.File)){
            Confirm("未找到应用","请确认应用已经安装并启用执行别名。重新扫描可修复失效的 Codex 路径。","重新扫描",async ()=>{HideForm();await Discover();});return;
        }
        starting=true;
        try{
            if(await Prepare(a,p) is not Profile ready||state!=vm||!vm.C.Apps.Contains(a)||vm.C.Resolve(a)!=ready)return;
            p=ready;
            Say("正在核对代理与防直连设置…");
            if(a.Block){
                bool ok=await Task.Run(()=>{
                    if(a.Id!="codex")return Ready(a.File);
                    var files=CodexPaths();
                    return Complete(files)&&files.All(Ready);
                });
                if(state!=vm)return;
                if(!ok){
                    if(a.Id=="codex")GuideRules(a);
                    else Confirm("防直连规则尚未就绪","请先为该应用配置规则。","查看规则",()=>Go(4));
                    return;
                }
            }
            var probe=await Measure(p);
            if(probe.Ms==null&&!RecoveryPolicy.BackOff(probe.Note)&&ProxyDiscovery.Automatic(vm.C,p)&&state==vm&&vm.C.Resolve(a)==p&&await ProxyDiscovery.Detect(p) is Profile alt&&alt!=p&&state==vm&&vm.C.Resolve(a)==p){
                vm.C.Profiles[vm.C.Profiles.IndexOf(p)]=alt;vm.C.AutoProxy=true;p=alt;
                Save("已切换至验证通过的端口");probe=await Measure(p);
            }
            if(vm!=state||!vm.C.Apps.Contains(a)||p!=vm.C.Resolve(a))return;
            if(probe.Ms==null||!Listening(p.Port)){Say(probe.Note+"，已取消启动");return;}
            using var proc=Process.Start(LaunchInfo(a,p))??throw new IOException("系统未返回启动进程");
            Record("已发送启动请求 · "+a.Name);Say("已请求打开 "+a.Name);await Task.Delay(1500);await Refresh(false);
            Say(vm.Running.Contains(a.Id)?a.Name+" 正在运行 · 已观察到 "+vm.Counts.GetValueOrDefault(a.Id)+" 条代理连接":"尚未检测到 "+a.Name+" 进程，请查看运行日志");
        }catch(Exception ex){Say("启动失败 · "+ex.Message);}
        finally{starting=false;}
    }
}
