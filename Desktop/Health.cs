namespace Manager;

public record Report(State Stats,bool Installed,bool Running,int? Latency,int? Http,bool TimedOut,int Connections){
    public string Summary(){
        string Value(int? n)=>n?.ToString()??L("未知","Unknown");
        if(English)return $"Codex files complete {Installed} · running {Running}\n"+
            $"Local proxy listening {Stats.Listening} · Codex proxy connections {Connections}\n"+
            $"Unauthenticated API probe · HTTP {Value(Http)} · {Value(Latency)} ms · timed out {TimedOut}\n"+
            $"Firewall available {Stats.Firewall} · managed rules {Stats.Covered}/{Stats.Total} · other remote TCP 443 connections {Stats.Other}\n"+
            $"Last 15 min · retries {Value(Stats.Retry)} · timeouts {Value(Stats.Timeouts)} · WebSocket handshakes {Value(Stats.Handshakes)} · possible disconnects {Value(Stats.Disconnects)}";
        return $"Codex 文件完整：{(Installed?"是":"否")}，进程运行：{(Running?"是":"否")}\n"+
            $"本机代理监听：{(Stats.Listening?"是":"否")}，Codex 到代理连接数：{Connections}\n"+
            $"未登录接口请求：HTTP {Value(Http)}，耗时 {Value(Latency)} ms，超时：{(TimedOut?"是":"否")}\n"+
            $"防火墙可用：{(Stats.Firewall?"是":"否")}，受管规则 {Stats.Covered}/{Stats.Total}，受管应用其他远端 TCP 443 连接 {Stats.Other}\n"+
            $"近 15 分钟：重试 {Value(Stats.Retry)}，超时 {Value(Stats.Timeouts)}，WebSocket 成功握手 {Value(Stats.Handshakes)}，疑似中断 {Value(Stats.Disconnects)}";
    }
    public string Prompt()=>L("请用简短中文分析以下 Windows Codex 网络诊断。分开说明已知事实、可能原因、建议步骤。不索要密钥，不提供命令，不建议绕过防火墙。无握手记录不能推断断连，接口可达也不能证明登录或会话正常。\n\n","Analyze these Windows Codex network diagnostics in concise English. Separate facts, possible causes and next steps. Do not request keys, provide commands or suggest bypassing the firewall. Missing handshakes do not imply a disconnect. Reachability does not prove login or session health.\n\n")+Summary();
    public string Finding()=>!Installed?L("未找到完整的 Codex 安装。安装后打开一次，再执行初始化。","Incomplete Codex installation. Install and open it once, then run Setup."):
        !Stats.Listening?L("代理端口未监听。请启动客户端或点击一键修复。","Proxy offline. Start your client or run Repair."):
        Http==429?L("服务返回 429，可能触发限流。请稍后重试并检查限额，避免频繁重连。","HTTP 429. Check limits and retry later. Avoid frequent reconnects."):
        Http>=500?L("服务或上游网关返回错误。稍后复测，暂时无法确定故障来源。","Service or gateway error. Retry later to narrow down the cause."):
        Http==403?L("请求被拒绝。请检查访问策略、账号及网络环境。","Request denied. Check access policies, account and network."):
        TimedOut?L("代理请求超时。请检查节点和网络后重试。","Request timed out. Check the proxy node and network."):
        Latency==null?L("代理在监听，但接口探测未通过。请核对协议和代理节点。","Proxy listening but probe failed. Check protocol and node."):
        !Stats.Firewall||Stats.Covered<Stats.Total?L("接口可达，防直连尚未完整覆盖。请到安全防护页核对。","API reachable. Review missing rules in Protection."):
        Stats.Timeouts>0||Stats.Retry>=3||Stats.Disconnects>0?L("接口当前可达，近期有重试或连接异常。请核对节点稳定性和任务状态。","API reachable with recent retries or connection issues. Check the node and task status."):
        !Running?L("接口可达。启动 Codex 后可检查实际连接。","API reachable. Launch Codex to inspect connections."):
        Connections==0?L("接口可达，暂未观察到 Codex 代理连接。请在发送请求后复测。","API reachable. No Codex proxy connection observed yet. Test again after sending a request."):
        L("接口可达，已观察到 Codex 代理连接。","API reachable. Codex proxy connection observed.");
}
public static class RecoveryPolicy {
    public static int? HttpStatus(string note){
        var parts=note.Split(' ');
        return parts.Length>1&&parts[0]=="HTTP"&&int.TryParse(parts[1],out var code)?code:null;
    }
    public static bool BackOff(string note)=>HttpStatus(note) is 429 or >=500;
    public static bool Due(bool enabled,int failures,DateTime now,DateTime previous)=>
        enabled&&failures>=2&&now-previous>=TimeSpan.FromMinutes(5);
    public static bool CanReplace(Config c,Profile profile,Profile next)=>ProxyDiscovery.Automatic(c,profile)
        &&next.Id==profile.Id&&next.Valid()&&next!=profile&&!c.Profiles.Any(p=>p.Id!=profile.Id&&(p.Url==next.Url||p.Name==next.Name));
}
public partial class Shell {
    Report? report;
    bool fixing;
    int outages,failedTests;
    DateTime backoff;
    DateTime lastWarning;
    string? repairNote;
    void ResetReport(){recommendation=null;checks.Clear();report=null;advice=null;repairNote=null;}
    void Wizard(){
        Confirm(L("一键初始化","Quick setup"),L("1   扫描 Codex、已安装应用和代理客户端。\n\n2   验证本机代理端口并探测 Codex 接口，保留手动配置。\n\n3   检查防直连规则并给出处理建议。\n\n启动未授权的客户端和修改防火墙都需另行确认。初始化不会调用 AI。","1   Find Codex, installed apps and proxy clients.\n\n2   Verify local ports and the Codex API. Keep manual settings.\n\n3   Review protection rules and suggest next steps.\n\nLaunching a new client and changing firewall rules require separate approval. Setup does not use AI."),L("开始初始化","Start setup"),()=>_=Repair(true));
    }
    static bool AlreadyRunning(string path){
        var instances=Process.GetProcessesByName(Path.GetFileNameWithoutExtension(path));
        foreach(var proc in instances)proc.Dispose();
        return instances.Length>0;
    }
    async Task Repair(bool initial=false){
        if(render||routing||batching||starting||fixing||busy||discovering||checking||probing||request!=null){Say(L("请等待当前检测完成","Wait for the test to finish"));return;}
        fixing=true;Go(5);ResetReport();Draw();
        try{
            int rev=revision;
            var c=await Task.Run(()=>Discovery.Find(store!.Read()));
            if(rev!=revision)return;
            var codex=c.Apps.First(a=>a.Id=="codex");
            var p=c.Resolve(codex);
            if(!NodeCore.Special(p.Id)&&!Listening(p.Port)&&ProxyDiscovery.CanStart(c.Client)&&!AlreadyRunning(c.Client)){
                if(c.Client!=c.ApprovedClient){
                    store!.Save(c);InitLocal();revision++;Rebuild();
                    var selected=c.Client;
                    Confirm(L("允许启动代理客户端？","Allow client launch?"),L("核对路径后可授权管理器在端口未监听时启动此客户端。\n\n","Verify this path before allowing Manager to start the client when the port is offline.\n\n")+selected,L("授权并继续","Allow and continue"),()=>{
                        if(vm.C.Client!=selected)return;
                        vm.C.ApprovedClient=selected;Save(L("已授权代理客户端","Client authorized"));_=Repair(initial);
                    });return;
                }
                StartFile(c.Client);
                for(int i=0;i<15&&!Listening(p.Port)&&rev==revision;i++)await Task.Delay(600);
                if(rev!=revision)return;
                c=await Task.Run(()=>Discovery.Find(c));
            }
            if(rev!=revision)return;
            store!.Save(c);InitLocal();revision++;Rebuild();
            outages=failedTests=0;await Diagnose(true);
            if(report==null)return;
            repairNote=initial?L("已保存初始化结果","Setup saved"):L("已重新扫描并复测","Scan and retest complete");
            repairNote+=" · "+report.Finding();
            Record(repairNote,report.Latency==null);
            if(page==5&&codex.Block&&scan!=null&&report.Installed&&(!scan.Info.Firewall||CodexPaths().Any(f=>!scan.Rules.Contains(f))))GuideRules();
        }catch(Exception e){repairNote=L("未完成，请检查安装与客户端路径","Check installation and client paths");Record(L("修复中断 · ","Repair stopped · ")+e.GetType().Name,true);}
        finally{fixing=false;Draw();}
    }
    async Task Recover(){
        var cfg=vm.C;var p=vm.Current;
        if(batching||routing||backoff>DateTime.Now||!RecoveryPolicy.Due(cfg.Recover,Math.Max(outages,failedTests),DateTime.Now,lastRecovery)||starting||discovering||checking||probing||fixing||request!=null||Overlay.Visibility==Visibility.Visible)return;
        lastRecovery=DateTime.Now;fixing=true;int rev=revision;
        try{
            if(!Listening(p.Port)&&cfg.ApprovedClient==cfg.Client&&ProxyDiscovery.CanStart(cfg.Client)&&!AlreadyRunning(cfg.Client)){
                StartFile(cfg.Client);Record(L("已尝试重新启动授权的代理客户端","Tried restarting the authorized client"));
                for(int i=0;i<12&&!Listening(p.Port)&&rev==revision;i++)await Task.Delay(700);
            }
            if(rev!=revision)return;
            if(ProxyDiscovery.Automatic(cfg,p)&&await ProxyDiscovery.Detect(p) is Profile next&&rev==revision&&RecoveryPolicy.CanReplace(cfg,p,next)){
                cfg.Profiles[cfg.Profiles.IndexOf(p)]=next;cfg.AutoProxy=true;
                store!.Save(cfg);InitLocal();revision++;ResetReport();Record(L("自动恢复已切换至验证通过的代理","Recovered using a verified proxy"));
            }
            else if(rev!=revision)return;
            if(!vm.C.Recover)return;
            await Refresh(false);
            if(vm.Info.Listening&&(await Measure(vm.Current)).Ms!=null){outages=failedTests=0;Record(L("代理复测通过","Proxy retest passed"));}
            else Record(L("自动恢复未成功，请检查代理节点","Recovery failed. Check the proxy node."),true);
        }catch(Exception e){Record(L("自动恢复中断 · ","Recovery stopped · ")+e.GetType().Name,true);}
        finally{fixing=false;Draw();}
    }
    void ReportPanel(){
        if(repairNote!=null)Put(Help(L("本机修复","Local repair"),repairNote));
        if(report!=null){
            var r=report;
            Put(Card(V(T(L("本机分析","Local analysis"),16,Ink,610),T(r.Finding(),14,Soft,400,true).Space(t:7)),17));
        }
        if(!LoadVault())return;
        var ai=vault!.Current;
        var buttons=H(Btn(ai==null?L("添加配置","Add profile"):L("切换配置","Switch profile"),null,()=>Go(8),plain:true).Space(r:10));
        if(request!=null)buttons.Children.Add(Btn(L("取消请求","Cancel request"),null,()=>request?.Cancel()));
        else if(ai!=null&&report!=null)buttons.Children.Add(Btn(L("AI 分析","Analyze"),null,()=>AskAi(ai,report),true));
        var card=V(Pair(V(T(L("AI 辅助分析","AI analysis"),16,Ink,610),T(ai==null?L("可选 · 仅在确认后发送诊断摘要","Optional · confirm before sending summary"):ai.Name+" · "+ai.Model,13,Soft).Space(t:5)),buttons));
        if(advice!=null){
            card.Children.Add(Rule().Space(t:14,b:12));
            card.Children.Add(T(advisedBy+L(" · 仅供参考，不会自动执行"," · Advice only. No automatic actions."),12,Soft).Space(b:7));
            card.Children.Add(T(advice,14,Ink,400,true));
        }
        if(report!=null)AddRepair(card,report);
        Put(Card(card,17));
    }
}
