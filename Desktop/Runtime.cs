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
            if(before.Recognized&&before.V2&&!state.Info.V2&&cfg.Recover&&DateTime.Now>lastRecovery.AddMinutes(5)){
                lastRecovery=DateTime.Now;
                if(File.Exists(cfg.Client)&&Path.GetFileName(cfg.Client).Equals("v2rayN.exe",StringComparison.OrdinalIgnoreCase)){
                    StartFile(cfg.Client);Record("尝试恢复 v2rayN");
                }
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
        if(vm.Demo||checking||busy)return;
        await Refresh(false);
        if(!vm.Demo&&vm.C.Monitoring&&vm.Info.Listening&&DateTime.Now>=due&&!checking&&!probing){
            due=DateTime.Now.AddSeconds(vm.C.Interval);await TestNow(null,true);
        }
    }
    void ToggleMonitor(){
        vm.C.Monitoring=!vm.C.Monitoring;due=DateTime.MinValue;Save(vm.C.Monitoring?"已开启定时测速":"已关闭定时测速");
        if(vm.C.Monitoring&&!vm.Demo)_=Tick();
    }
    async Task<(int? Ms,string Note)> Measure(Profile p){
        var state=vm;int version=revision;
        (int? Ms,string Note) result=state.Demo?(86,"HTTP 401 · 接口可达"):await Probe(p);
        if(state!=vm||version!=revision)return result;
        var sample=new Sample(DateTime.Now,result.Ms);
        if(p==vm.Current){
            vm.Data.Add(sample);vm.Data.RemoveAll(x=>x.At<DateTime.Now.AddDays(-7));
        }
        if(!vm.Demo)store!.Add(p,sample);
        Record($"{p.Name}  ·  {result.Note}"+(result.Ms!=null?$"  ·  {result.Ms} ms":""),result.Ms==null);
        return result;
    }
    async Task TestNow(Profile? target=null,bool quiet=false){
        if(probing||checking){if(!quiet)Say("正在测速，请稍候");return;}
        probing=true;
        try{
            var p=target??vm.Current;if(!quiet)Say("正在测试 "+p.Name+"…");
            var r=await Measure(p);
            if(!quiet)Say(p.Name+"  ·  "+r.Note+(r.Ms!=null?$"  ·  {r.Ms} ms":""));
            if(!quiet||page is 0 or 3 or 6)Draw();
        }finally{probing=false;}
    }
    static void StartFile(string file){
        if(!File.Exists(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))throw new IOException("请在设置中选择正确的程序位置。");
        using var process=Process.Start(new ProcessStartInfo(file){UseShellExecute=false,WorkingDirectory=Path.GetDirectoryName(file)!});
    }
    void Original(){
        if(vm.Demo){Say("示例模式不会调用原版启动器");return;}
        Confirm("使用原版启动器","原版将自行选择端口、检查或请求安装防火墙规则，并启动或激活 Codex。\n\n"+vm.C.Original,"打开原版",()=>{
            HideForm();StartFile(vm.C.Original);Record("已调用原版启动器");});
    }
    bool starting;
    async void StartTarget(Target a){
        HideForm();
        if(render)return;
        if(starting){Say("正在进行启动检查");return;}
        var state=vm;var p=vm.C.Resolve(a);
        if(!File.Exists(a.File)){Say("找不到应用，请检查程序位置或应用执行别名");return;}
        if(!Listening(p.Port)){
            if(a.Id=="codex"&&p.Name=="v2rayN"&&File.Exists(vm.C.Original)){Original();return;}
            Say("代理端口未监听，已停止启动");return;
        }
        starting=true;
        try{
            Say("正在核对代理与防直连设置…");
            if(a.Block){
                bool ok=await Task.Run(()=>{
                    if(a.Id!="codex")return Ready(a.File);
                    var files=CodexPaths();
                    return files.Any(x=>x.EndsWith(@"\ChatGPT.exe",StringComparison.OrdinalIgnoreCase))&&files.Any(x=>x.EndsWith(@"\Codex.exe",StringComparison.OrdinalIgnoreCase))&&files.All(Ready);
                });
                if(state!=vm)return;
                if(!ok){
                    Confirm("防直连规则尚未就绪","启动已停止。可前往安全防护页核对规则，或在应用管理中使用保留的原版启动器。","查看规则",()=>Go(4));return;
                }
            }
            var probe=await Measure(p);
            if(vm!=state||!vm.C.Apps.Contains(a)||p!=vm.C.Resolve(a))return;
            if(probe.Ms==null||!Listening(p.Port)){Say(probe.Note+"，已取消启动");return;}
            using var proc=Process.Start(LaunchInfo(a,p))??throw new IOException("系统未返回启动进程");
            Record("已发送启动请求 · "+a.Name);Say("已请求打开 "+a.Name);await Task.Delay(1500);await Refresh(false);
            Say(vm.Running.Contains(a.Id)?a.Name+" 正在运行 · 已观察到 "+vm.Counts.GetValueOrDefault(a.Id)+" 条代理连接":"尚未检测到 "+a.Name+" 进程，请查看运行日志");
        }catch(Exception ex){Say("启动失败 · "+ex.Message);}
        finally{starting=false;}
    }
}
