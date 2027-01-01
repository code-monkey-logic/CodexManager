namespace Manager;

public partial class Shell {
    readonly Dictionary<int,NodeCore> cores=new();
    NodeCore CoreFor(int port){
        if(!cores.TryGetValue(port,out var value))cores[port]=value=new(port);
        return value;
    }
    NodeCore core=>CoreFor(NodeCore.Port);
    internal static bool RunningAt(string file){
        bool found=false;
        foreach(var proc in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(file)))using(proc){
            try{if(string.Equals(proc.MainModule?.FileName,file,StringComparison.OrdinalIgnoreCase))found=true;}
            catch(System.ComponentModel.Win32Exception){}catch(InvalidOperationException){}
        }
        return found;
    }
    async Task<bool> EnsureNode(Profile p){
        var core=CoreFor(p.Port);
        if(core.Owns(p.Id))return true;
        if(core.Active||Listening(p.Port)){
            Say(L($"{p.Port} 已占用，请先停止旧节点或释放端口。",$"Port {p.Port} busy. Stop the old node or free the port."));return false;
        }
        try{
            var root=NodeCore.Root(vm.C.Client);
            string binary=NodeCore.Binary(root);
            var cfg=vm.C;
            var client=Path.Combine(root,"v2rayN.exe");
            if(!File.Exists(binary)){Say(L("缺少 v2rayN 的 Xray 内核，请检查安装目录。","Xray binary missing."));return false;}
            if(!RunningAt(binary)){
                if(!RunningAt(client)){
                    if(!string.Equals(client,cfg.Client,StringComparison.OrdinalIgnoreCase)||
                       !string.Equals(client,cfg.ApprovedClient,StringComparison.OrdinalIgnoreCase)){
                        Say(L("请先在设置中确认 v2rayN 路径，或手动启动一次。","Verify the v2rayN client or start it manually."));return false;
                    }
                    StartFile(client);
                }
                Say(L("正在等待 v2rayN 启动 Xray…","Waiting for Xray…"));
                for(int i=0;i<80&&!RunningAt(binary);i++){
                    await Task.Delay(250);
                    if(vm.C!=cfg||!string.Equals(cfg.Client,client,StringComparison.OrdinalIgnoreCase))return false;
                }
                if(!RunningAt(binary)){Say(L("等待 Xray 超时，请检查 v2rayN 当前内核和权限。","Xray timeout. Check core and permissions."));return false;}
            }
            await core.Start(root,p.Id);
            return true;
        }catch{
            Say(L("独立节点启动失败，请检查 v2rayN、节点和端口。未切换到默认代理。","Node unavailable. Check v2rayN, node and port. No fallback."));return false;
        }
    }
    void NodeDialog()=>NodeDialog(vm.C.Apps.First(a=>a.Id=="codex"));
    void NodeDialog(Target app){
        var cfg=vm.C;var rev=revision;
        var port=cfg.AllocatePort(app,scan?.Listeners??[]);var core=CoreFor(port);
        string choice=app.ProfileId;
        string? name=app.NodeName;
        Modal(app.Name+L(" 独立节点"," route"));
        Form.Children.Add(T(L("只影响从管理器启动的该应用，不修改 Windows 系统代理。请保存工作，完全退出应用后从这里重新启动。","Only affects this app launched by Manager. Windows proxy stays unchanged. Save work and fully exit the app before relaunching."),13,Soft,400,true));
        var summary=T("",14,Blue,600,true);
        Form.Children.Add(Box(summary,Tint,14,13).Space(t:11,b:10));
        int tab=0;
        List<NodeChoice> nodes=[];
        var status=T("",12,Soft);
        Action? redraw=null;
        bool scanning=false,available=render;
        var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(10)};
        timer.Tick+=async (_,_)=>{if(IsVisible&&tab==0&&WindowState!=WindowState.Minimized)await ScanNodes();};
        status.Unloaded+=(_,_)=>timer.Stop();
        Form.Children.Add(Pair(status,Btn(L("重新扫描","Rescan nodes"),"ArrowSync",async ()=>await ScanNodes(),plain:true,height:29)).Space(b:5));
        var tabs=new ContentControl();Form.Children.Add(tabs);
        var body=V();Form.Children.Add(body);
        var note=T("",12.5,Soft,400,true);Form.Children.Add(note.Space(t:10));
        string search="";
        async Task ScanNodes(){
            if(scanning||render||cfg!=vm.C)return;
            scanning=true;
            status.Foreground=B(Soft);status.Text=L("正在扫描本机 v2rayN…","Scanning for v2rayN…");
            try{
                var next=await Task.Run(()=>NodeCore.List(NodeCore.Root(cfg.Client)));
                if(!status.IsLoaded||cfg!=vm.C)return;
                available=true;
                if(!nodes.SequenceEqual(next)){nodes=next;redraw?.Invoke();}
                bool missing=NodeCore.Special(choice)&&!nodes.Any(n=>n.Id==choice);
                status.Text=missing?L("已选节点已移除，请重新选择","Selected node removed. Choose another."):
                    L($"每 10 秒扫描 · {nodes.Count} 个节点 · {DateTime.Now:HH:mm:ss}",$"Auto scan · {nodes.Count} nodes · {DateTime.Now:HH:mm:ss}");
                status.Foreground=B(missing?Orange:Soft);
            }catch{
                available=false;status.Foreground=B(Orange);
                status.Text=L("读取失败，10 秒后重试","Scan failed. Retrying in 10 s.");
            }finally{scanning=false;}
        }
        void Show(){
            summary.Text=L("下次启动  ·  ","Next launch  ·  ")+(NodeCore.Special(choice)?name+"  ·  "+port:choice==""?L("跟随默认  ·  ","Default  ·  ")+cfg.Selected().Name:cfg.Profiles.First(p=>p.Id==choice).Name);
            tabs.Content=Seg([L("v2rayN 节点","v2rayN nodes"),L("本地代理","Local proxy")],tab,i=>{tab=i;Show();},185);
            body.Children.Clear();redraw=null;
            var rows=V();
            void Option(string id,string label,string detail){
                bool on=choice==id;
                var b=Hit(Pair(T(label,13.5,on?Blue:Ink,on?600:450).Space(r:6),H(T(detail,12,Soft).Space(r:8),I(on?"CheckmarkCircle":"Circle",18,on?Blue:Muted,on))),()=>{
                    choice=id;name=NodeCore.Special(id)?label:null;Show();
                },on?Tint:"Transparent",12,38,10,null,label);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;rows.Children.Add(b);
            }
            if(tab==0){
                note.Text=L($"仅支持 Xray 的 VLESS + REALITY（TCP）。启动时读取节点，独立监听 127.0.0.1:{port}。请保留管理器在托盘运行，退出会停止节点。",$"VLESS + REALITY over TCP only. Reads the node at launch. Keep Manager in the tray for 127.0.0.1:{port} to stay online.");
                var filter=Field(search);body.Children.Add(Pair(filter.Space(r:8),T(L("搜索节点","Search"),13,Soft)).Space(t:10));
                void ListRows(){
                    rows.Children.Clear();
                    foreach(var n in nodes.Where(n=>n.Name.Contains(search,StringComparison.OrdinalIgnoreCase)))Option(n.Id,n.Name,"VLESS");
                    if(rows.Children.Count==0)rows.Children.Add(T(nodes.Count==0?L("未找到兼容节点，请检查设置中的 v2rayN 路径。","No compatible nodes. Check the v2rayN path in Settings."):L("无匹配节点","No matches"),13,Soft,400,true).Space(t:10));
                }
                redraw=ListRows;filter.TextChanged+=(_,_)=>{search=filter.Text.Trim();ListRows();};ListRows();
            }else{
                note.Text=L("固定端口后不会跟随管理器切换。若和系统共用同一端口，上游节点仍可能相同。","Pinned ports ignore default switches. Sharing a port with Windows can still mean sharing its upstream node.");
                Option("",L("跟随管理器默认","Manager default"),cfg.Selected().Port.ToString());
                foreach(var p in cfg.Profiles)Option(p.Id,p.Name,p.Protocol+"  "+p.Port);
                body.Children.Add(Btn(L("新建本地代理","New local proxy"),"Add",()=>EditProxy(null),plain:true));
            }
            body.Children.Add(new ScrollViewer{Content=rows,MaxHeight=compactHeight?112:184,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled}.Space(t:6));
        }
        if(render){nodes=[new("node:1",L("东京 · 专用线路","Tokyo")),new("node:2",L("新加坡 · 专用线路","Singapore"))];status.Text=L("自动扫描 · 2 个节点","Auto scan · 2 nodes");}
        else status.Loaded+=async (_,_)=>{timer.Start();await ScanNodes();};
        Show();
        var current=cfg.Resolve(app);
        UIElement? action=null;
        if(core.Active)action=Btn(L("停止独立节点","Stop node"),null,()=>Confirm(L("停止独立节点","Stop node"),L("正在使用此节点的连接会中断。","Active connections through this node will drop."),L("停止","Stop"),()=>{
            if(Exclusive){Say(L("请稍后再试","Try again shortly"));return;}core.Dispose();HideForm();Draw();Say(L("独立节点已停止","Node stopped"));
        }),plain:true,color:Red);
        else if(NodeCore.Special(current.Id))action=Btn(L("启动并测速","Start & test"),null,async ()=>{
            if(Exclusive||revision!=rev||choice!=current.Id){Say(L("请保存后再试","Save first or retry later"));return;}
            HideForm();starting=true;
            try{if(await EnsureNode(current))await TestNow(current);}finally{starting=false;}
        },plain:true);
        Footer(L("保存","Save"),()=>{
            if(Exclusive||rev!=revision||cfg!=vm.C){Say(L("配置变动或忙碌，请稍后重试","Busy or changed. Try again."));return;}
            if(NodeCore.Special(choice)){
                var found=nodes.FirstOrDefault(n=>n.Id==choice);
                if(!available||found==null){Say(L("请重新扫描并选择可用节点","Rescan and select an available node"));return;}
                name=found.Name;
            }
            if(NodeCore.Special(choice)&&(port==0||cfg.Profiles.Any(p=>p.Port==port))){Say(L("独立端口冲突","Port conflicts with an existing proxy"));return;}
            if(core.Active&&!core.Owns(choice)){Say(L("切换前请先停止独立节点","Stop the current node before switching"));return;}
            cfg.Apps[cfg.Apps.IndexOf(app)]=app with{ProfileId=choice,NodeName=name,NodePort=NodeCore.Special(choice)?port:0,Chromium=app.Id=="codex"||app.Chromium};
            Save(L("已保存应用线路，完全退出后从管理器启动生效","Saved. Exit the app and relaunch from Manager."));
        },action);
    }
}
