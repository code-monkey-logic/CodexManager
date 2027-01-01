namespace Manager;
public partial class Shell {
    bool probing;
    DateTime nextCodexProbe;
    async Task Refresh(bool feedback){
        if(busy)return;
        if(vm.Demo){if(feedback){Say(L("示例状态已刷新","Preview refreshed"));Draw();}return;}
        busy=true;var version=revision;
        try{
            var cfg=vm.C.Copy();
            var state=await Task.Run(()=>Inspect(cfg));
            if(revision!=version)return;
            var before=vm.Info;
            if(scan!=null&&before.Listening&&!state.Info.Listening){
                Record(L("本地代理已停止监听","Local proxy stopped listening"),true);
                Publish(2,L("代理端口未监听，请检查代理客户端。","Proxy offline. Check the proxy client."),true,true);
            }
            if(scan!=null&&!before.Listening&&state.Info.Listening)
                Publish(2,L("代理端口已恢复监听","Proxy port is listening again"));
            if(scan!=null&&DateTime.Now-lastWarning>TimeSpan.FromMinutes(5)){
                bool coverage=state.Info.Covered<state.Info.Total&&before.Covered==before.Total;
                string? warning=coverage?L("程序路径或规则发生变化，请核对防直连。","Paths or rules changed. Review protection."):
                    state.Info.Timeouts>before.Timeouts||state.Info.Disconnects>before.Disconnects||state.Info.Retry>=3&&state.Info.Retry>before.Retry?L("检测到近期重试或连接异常，请查看连接诊断。","Recent retries or connection issues. Check Diagnostics."):null;
                if(warning!=null){lastWarning=DateTime.Now;Record(warning,true);Publish(coverage?4:5,warning,true,true);}
            }
            byPort=state.ByPort;sampleFailed=false;traffic=state.Details;sampledAt=DateTime.Now;
            scan=state;vm.Info=state.Info;vm.Running=state.Running;vm.Counts=state.Counts;
            if(tray!=null)tray.Text="Codex Manager · "+vm.Health;
            if(feedback)Say(L("本机状态已更新","Status refreshed"));
            if(feedback||page is 0 or 1 or 2 or 3 or 4 or 5){
                if(Overlay.IsVisible)pendingDraw=true;
                else Draw();
            }
        }catch(Exception e){
            sampleFailed=true;scan=null;vm.Info=new();vm.Running.Clear();vm.Counts.Clear();Draw();Say(L("无法读取本机状态 · ","Cannot read local status · ")+e.Message);Record(L("本机状态读取失败 · ","Local scan failed · ")+e.GetType().Name,true);
        }finally{busy=false;}
    }
    async Task Tick(){
        if(!Quiet&&quietUntil>DateTimeOffset.UnixEpoch){quietUntil=DateTimeOffset.UnixEpoch;if(page==8)Draw();}
        if(systemTheme&&Overlay.Visibility!=Visibility.Visible&&WindowsDark()!=Dark){Dark=!Dark;Rebuild();}
        if(vm.Demo||checking||busy||discovering||fixing||starting||probing||routing||batching)return;
        await Refresh(false);
        if(scan==null||checking||probing||starting||routing||batching||fixing||discovering)return;
        outages=vm.Info.Listening?0:outages+1;
        if(!vm.Demo&&(vm.C.Monitoring||Failover.Enabled(vm.C))&&DateTime.Now>=backoff&&vm.Info.Listening&&DateTime.Now>=due&&!checking&&!probing){
            due=DateTime.Now.AddSeconds(vm.C.Interval);await TestNow(null,true);
        }
        var dedicated=CodexRoute;
        if(vm.C.MonitorCodex&&dedicated!=vm.Current&&DateTime.Now>=nextCodexProbe&&!Exclusive&&
            (NodeCore.Special(dedicated.Id)?core.Owns(dedicated.Id):Listening(dedicated.Port))){
            nextCodexProbe=DateTime.Now.AddSeconds(vm.C.Interval);
            await TestNow(dedicated,true);
        }
        await CheckFailover();
        await Recover();
    }
    void ToggleMonitor(){
        vm.C.Monitoring=!vm.C.Monitoring;due=DateTime.MinValue;Save(vm.C.Monitoring?L("已开启定时测速","Scheduled tests enabled"):L("已关闭定时测速","Scheduled tests disabled"));
        if(vm.C.Monitoring&&!vm.Demo)_=Tick();
    }
    async Task<(int? Ms,string Note)> Measure(Profile p){
        var state=vm;int version=revision;
        (int? Ms,string Note) result=state.Demo?(86,L("HTTP 401 · 接口可达","HTTP 401 · API reachable")):await Probe(p);
        if(state!=vm||version!=revision)return result;
        if(p==vm.Current&&RecoveryPolicy.BackOff(result.Note)){
            backoff=DateTime.Now.AddMinutes(5);failedTests=0;
            Publish(3,L("限流或上游错误，自动探测暂停 5 分钟","Rate limit or upstream error. Probes paused for 5 min."),true);
            Record(L("限流或上游错误，暂停自动测速与恢复 5 分钟","Rate limit or upstream error. Pausing tests and recovery for 5 min."),true);
        }else if(p==vm.Current&&result.Ms!=null){backoff=DateTime.MinValue;failedTests=0;}
        if(p!=vm.Current&&p==CodexRoute&&RecoveryPolicy.BackOff(result.Note))
            nextCodexProbe=DateTime.Now.AddSeconds(Math.Max(300,vm.C.Interval));
        var sample=new Sample(DateTime.Now,result.Ms);latest[NodeCore.Special(p.Id)?p.Id:p.Url]=sample;
        if(p==vm.Current){
            vm.Data.Add(sample);vm.Data.RemoveAll(x=>x.At<DateTime.Now.AddDays(-7));
        }
        if(!vm.Demo)store!.Add(p,sample);
        Record($"{p.Name}  ·  {result.Note}"+(result.Ms!=null?$"  ·  {result.Ms} ms":""),result.Ms==null);
        return result;
    }
    async Task TestNow(Profile? target=null,bool quiet=false){
        if(target!=null&&NodeCore.Special(target.Id)&&!CoreFor(target.Port).Owns(target.Id)){if(!quiet)NodeDialog(vm.C.Apps.First(a=>vm.C.Resolve(a)==target));return;}
        if(probing||checking||fixing||routing||batching){if(!quiet)Say(L("正在测速，请稍候","Test in progress"));return;}
        probing=true;
        try{
            var p=target??vm.Current;if(!quiet)Say(L("正在测试 ","Testing ")+p.Name+"…");
            var version=revision;var r=await Measure(p);
            if(version==revision&&p==vm.Current)failedTests=new RouteCheck(r.Ms,r.Note).NetworkFailure?failedTests+1:0;
            if(!quiet)Say(p.Name+"  ·  "+r.Note+(r.Ms!=null?$"  ·  {r.Ms} ms":""));
            if(!quiet||page is 0 or 2 or 3 or 6)Draw();
        }finally{probing=false;}
    }
    static void StartFile(string file){
        if(!File.Exists(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new IOException(L("请在设置中选择正确的程序位置。","Choose the correct executable in Settings."));
        using var process=Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)!});
    }
    void GuideRules(Target? resume=null){
        if(!Complete(CodexPaths())){
            Confirm(L("未找到完整的 Codex 安装","Incomplete Codex installation"),L("请先安装并打开一次 Codex，然后重新扫描。未更改任何规则。","Install and open Codex once, then rescan. No rules changed."),L("查看状态","View status"),()=>Go(4));return;
        }
        if(scan!=null&&!scan.Info.Firewall){
            Confirm(L("请检查 Windows 防火墙","Check Windows Firewall"),L("请确认防火墙已启用且允许本地规则，然后刷新安全防护页。","Enable the firewall and local rules, then refresh Protection."),L("查看状态","View status"),()=>Go(4));return;
        }
        Confirm(L("配置 Codex 防直连","Protect Codex"),L("将申请管理员权限，并列出缺少规则的 Codex 程序。确认后将阻止这些程序直接访问外网及局域网，只允许本机回环连接。规则退出后仍有效，可在安全防护页移除。","Administrator access required. Review the listed apps. After confirmation, they can use only loopback connections. Internet and LAN access will be blocked. Rules remain after exit. Remove them in Protection."),L("检查并配置","Review rules"),async ()=>{
            HideForm();
            try{
                var info=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=true,Verb="runas"};
                info.ArgumentList.Add("--protect-codex");
                using var proc=Process.Start(info)!;await proc.WaitForExitAsync();
                await Refresh(false);
                if(proc.ExitCode!=0){Go(4);Say(L("未完成配置，请核对安全防护页","Incomplete. Check Protection."));return;}
                if(resume!=null&&vm.C.Apps.Contains(resume))StartTarget(resume);else {Say(L("Codex 防直连已配置","Codex protection configured"));if(page==5)await Diagnose();}
            }catch(Exception ex){Say(L("未完成授权 · ","Authorization failed · ")+ex.Message);}
        });
    }
    async Task<Profile?> Prepare(Target a,Profile p){
        var cfg=vm.C;int rev=revision;
        if(NodeCore.Special(p.Id))return await EnsureNode(p)?p:null;
        bool auto=ProxyDiscovery.Automatic(cfg,p);
        if(Listening(p.Port)&&(!auto||ProxyDiscovery.Running(p.Port).Any(x=>x.Port==p.Port)))return p;
        if(auto&&ProxyDiscovery.Running(p.Port).Count>0){
            Say(L("正在验证代理端口…","Verifying proxy port…"));
            if(await ProxyDiscovery.Detect(p) is Profile found)return Use(found);
        }
        if(rev!=revision||cfg!=vm.C)return null;
        var file=cfg.Client;
        if(!ProxyDiscovery.CanStart(file)){
            Confirm(L("未找到可用的代理","No working proxy"),L("请先启动代理，或在设置中选择 v2rayN、Clash 或 Mihomo 客户端。","Start a proxy or choose v2rayN, Clash or Mihomo in Settings."),L("打开设置","Open settings"),()=>{settingsTab=2;Go(7);});return null;
        }
        if(file!=cfg.ApprovedClient){
            Confirm(L("启动本地代理？","Start local proxy?"),L("请核对程序路径。允许后，代理未监听时将自动启动此程序。\n\n","Verify the file path. Once approved, this client will start automatically when the port is offline.\n\n")+file,L("允许并启动","Allow and start"),()=>{
                if(cfg!=vm.C||rev!=revision)return;
                cfg.ApprovedClient=file;Save(L("已允许启动代理客户端","Client launch approved"));StartTarget(a);
            });return null;
        }
        var instances=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file));
        foreach(var instance in instances)instance.Dispose();
        if(instances.Length==0)StartFile(file);
        Say(L("等待本机代理就绪…","Waiting for proxy…"));
        for(int i=0;i<20&&rev==revision;i++){
            await Task.Delay(600);
            if(!auto&&Listening(p.Port))return p;
            if(auto&&ProxyDiscovery.Running(p.Port).Count>0&&i%4==0){
                if(await ProxyDiscovery.Detect(p) is Profile next)return Use(next);
                break;
            }
        }
        Say(L("代理未就绪，请检查节点、协议和端口","Check node, protocol and port"));return null;
        Profile? Use(Profile next){
            if(cfg!=vm.C||rev!=revision)return null;
            if(p!=next){
                cfg.Profiles[cfg.Profiles.IndexOf(p)]=next;cfg.AutoProxy=true;
                Save(L("已识别 ","Detected ")+next.Name+" · "+next.Address);
            }
            return next;
        }
    }
    bool starting;
    async void StartTarget(Target a){
        HideForm();
        if(render)return;
        if(starting||busy||discovering||fixing||routing||batching){Say(L("正在进行启动检查","Launch checks in progress"));return;}
        var state=vm;var p=vm.C.Resolve(a);
        if(NodeCore.Special(p.Id)&&vm.Running.Contains(a.Id)){
            await Refresh(false);if(state!=vm||!vm.C.Apps.Contains(a)||p!=vm.C.Resolve(a))return;
        }
        if(!File.Exists(a.File)){
            Confirm(L("未找到应用","App missing"),L("请确认应用已经安装并启用执行别名。重新扫描可修复失效的 Codex 路径。","Check installation and execution aliases. Rescan to repair stale Codex paths."),L("重新扫描","Rescan"),async ()=>{HideForm();await Discover();});return;
        }
        starting=true;
        try{
            if(await Prepare(a,p) is not Profile ready||state!=vm||!vm.C.Apps.Contains(a)||vm.C.Resolve(a)!=ready)return;
            p=ready;
            Say(L("正在核对代理与防直连设置…","Checking proxy and protection…"));
            if(a.Block){
                bool ok=await Task.Run(()=>{
                    if(a.Id!="codex")return ProtectedFiles(a.File).All(Ready);
                    var files=CodexPaths();
                    return Complete(files)&&files.All(Ready);
                });
                if(state!=vm)return;
                if(!ok){
                    if(a.Id=="codex")GuideRules(a);
                    else Confirm(L("防直连规则尚未就绪","Protection incomplete"),L("请先为该应用配置规则。","Configure rules for this app first."),L("查看规则","View rules"),()=>Go(4));
                    return;
                }
            }
            var probe=await Measure(p);
            if(probe.Ms==null&&!RecoveryPolicy.BackOff(probe.Note)&&ProxyDiscovery.Automatic(vm.C,p)&&state==vm&&vm.C.Resolve(a)==p&&await ProxyDiscovery.Detect(p) is Profile alt&&alt!=p&&state==vm&&vm.C.Resolve(a)==p){
                vm.C.Profiles[vm.C.Profiles.IndexOf(p)]=alt;vm.C.AutoProxy=true;p=alt;
                Save(L("已切换至验证通过的端口","Switched to a verified port"));probe=await Measure(p);
            }
            if(vm!=state||!vm.C.Apps.Contains(a)||p!=vm.C.Resolve(a))return;
            if(NodeCore.Special(p.Id)&&!CoreFor(p.Port).Owns(p.Id)){Say(L("独立节点已停止，取消启动","Node stopped. Launch canceled."));return;}
            if(probe.Ms==null||!Listening(p.Port)){Say(probe.Note+L("，已取消启动",". Launch canceled."));return;}
            if(NodeCore.Special(p.Id)&&vm.Running.Contains(a.Id)){
                Say(vm.Counts.GetValueOrDefault(a.Id)>0?L("代理已就绪，应用已连接该线路。","Proxy ready, app connected."):
                    L("代理已就绪。应用正在运行，若需切换线路，请保存工作并完全退出后重新打开。","Proxy ready. Save and fully quit the running app before switching routes."));return;
            }
            using var proc=Process.Start(LaunchInfo(a,p))??throw new IOException(L("系统未返回启动进程","No process returned"));
            Record(L("已发送启动请求 · ","Launch requested · ")+a.Name);Say(L("已请求打开 ","Requested ")+a.Name);await Task.Delay(1500);await Refresh(false);
            Say(vm.Running.Contains(a.Id)?a.Name+L(" 正在运行 · 已观察到 "," running · Observed ")+vm.Counts.GetValueOrDefault(a.Id)+L(" 条代理连接"," proxy connections"):L("尚未检测到 ","No process detected for ")+a.Name+L(" 进程，请查看运行日志",". Check Activity."));
        }catch(Exception ex){Say(L("启动失败 · ","Launch failed · ")+ex.Message);}
        finally{starting=false;}
    }
}
