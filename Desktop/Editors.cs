namespace Manager;
public partial class Shell {
    TextBlock Label(string s)=>T(s,13,Soft,500).Space(0,13,0,7);
    string? Pick(){
        if(vm.Demo){Say(L("预览模式可直接输入示例路径","Enter an example path in preview mode"));return null;}
        var dlg=new Microsoft.Win32.OpenFileDialog{Filter=L("Windows 应用 (*.exe)|*.exe","Windows apps (*.exe)|*.exe"),CheckFileExists=true};
        return dlg.ShowDialog(this)==true?dlg.FileName:null;
    }
    void Confirm(string title,string note,string label,Action action){
        Modal(title);Form.Children.Add(T(note,14,Soft,400,true));Footer(label,action);
    }
    Button RemoveButton(Target target){
        var button=Btn(L("移除","Remove"),null,()=>ConfirmRemoval(target),plain:true,color:Red);
        button.ToolTip=L("从列表移除 ","Remove from list · ")+target.Name;
        System.Windows.Automation.AutomationProperties.SetName(button,L("移除 ","Remove ")+target.Name);
        return button;
    }
    void ConfirmRemoval(Target app){
        if(app.Id=="codex"||!vm.C.Apps.Contains(app))return;
        var cfg=vm.C;
        Confirm(L("移除应用","Remove app"),
            L($"确定从管理列表移除「{app.Name}」吗？\n\n仅移除这条应用配置，不卸载程序、不关闭进程，也不会修改系统代理或防火墙规则。",
              $"Remove {app.Name} from the list?\n\nOnly its Manager settings will be removed. The program, running processes, system proxy and firewall rules stay unchanged."),
            L("确认移除","Confirm removal"),()=>{
                if(Exclusive){Say(L("请稍后重试","Try again later"));return;}
                if(cfg!=vm.C||!cfg.Apps.Contains(app)){HideForm();Say(L("配置已变化，请重试","Settings changed. Try again."));return;}
                if(!vm.Demo&&OwnRule(app.File)){
                    Confirm(L("防直连规则仍有效","Protection still active"),L("请先检查并移除该应用的防直连规则。","Review and remove this app’s protection rule first."),L("安全防护","Protection"),()=>Go(4));return;
                }
                if(NodeCore.Special(app.ProfileId)&&CoreFor(cfg.DedicatedPort(app)).Active){
                    Confirm(L("独立节点运行中","Dedicated node running"),L("请先停止此应用的独立节点，再移除应用。","Stop this app’s dedicated node before removing it."),L("管理节点","Manage node"),()=>NodeDialog(app));return;
                }
                if(!cfg.RemoveApp(app))return;
                Save(L("已移除 ","Removed ")+app.Name);
                if(!vm.Demo)_=Refresh(false);
            });
    }
    void Applications(){
        var items=V(Pair(T(L("应用与代理","Apps and proxies"),17,Ink,620),T(L($"共 {vm.C.Apps.Count} 个应用",$"{vm.C.Apps.Count} apps"),13,Soft)).Space(b:10));
        foreach(var a in vm.C.Apps){
            var on=vm.Running.Contains(a.Id);var p=vm.C.Resolve(a);
            var controls=H(Chip(on?L("运行中","Running"):L("未运行","Stopped"),on?Green:Muted).Space(r:16),
                Btn(on?L("打开","Open"):L("启动","Launch"),"Play",()=>StartTarget(a)).Space(r:8),Btn(L("节点","Route"),null,()=>NodeDialog(a),plain:true).Space(r:5),Glyph("Edit",()=>EditApp(a),L("编辑 ","Edit ")+a.Name),Glyph("ChevronRight",()=>AppDetails(a),L("查看详情","View details")));
            if(a.Id!="codex")controls.Children.Insert(4,RemoveButton(a).Space(l:3,r:3));
            var caption=V(T(a.Name,15,Ink,600),T((NodeCore.Special(a.ProfileId)?L("独立节点  ·  ","Dedicated  ·  "):a.ProfileId==""?L("跟随默认  ·  ","Default  ·  "):L("固定代理  ·  ","Pinned  ·  "))+p.Name+"  ·  "+p.Address,13,Soft).Space(t:4)).Mid().Space(14);
            var row=new DockPanel();row.Children.Add(Logo(a.Id,vm.Demo||a.Id=="codex"?"":a.File,40));row.Children.Add(Pair(caption,controls));
            items.Children.Add(Rule());items.Children.Add(row.Space(t:18,b:18));
        }
        Put(Card(items));
        Put(Help(L("代理如何生效","When changes take effect"),L("代理设置在下次启动时传给应用。已运行的应用需要先从托盘完全退出。部分程序会忽略代理参数，实际连接可在应用详情中核对。","Apps receive proxy settings at launch. Exit running apps from the tray first. Some apps ignore proxy flags. Check connections in app details.")));
    }
    Border Help(string title,string body){
        var h=new DockPanel();h.Children.Add(I("Info",20,Blue).Space(r:13));h.Children.Add(V(T(title,14,Ink,550),T(body,13.5,Soft,400,true).Space(t:5)));
        return Box(h,Dark?"#1F3046":"#E9F2FF",15,18);
    }
    void AppDetails(Target a){
        Modal(a.Name);
        var p=vm.C.Resolve(a);
        Form.Children.Add(H(Logo(a.Id,vm.Demo||a.Id=="codex"?"":a.File,45).Space(r:13),V(T(vm.Running.Contains(a.Id)?L("运行中","Running"):L("未运行","Stopped"),16,Ink,600),T(a.ProfileId==""?L("跟随默认","Default"):L("固定代理","Pinned"),13,Soft)).Mid()));
        Form.Children.Add(Label(L("最近观察","Observed ports")));
        Form.Children.Add(T(RouteStatus.Fresh(sampledAt,DateTime.Now,sampleFailed)?
            sampledAt.ToString("HH:mm:ss")+"   ·   "+RouteStatus.Observed(vm.C,byPort.GetValueOrDefault(a.Id)):
            L("数据过期或采样失败，请刷新","Stale or missing data. Refresh to retry."),14,Ink,400,true));
        Form.Children.Add(Label(L("程序位置","File location")));Form.Children.Add(T(vm.Demo?L("示例应用","Sample app"):a.File,14,Ink,400,true));
        Form.Children.Add(Label(L("启动代理","Launch proxy")));Form.Children.Add(T(p.Name+"   ·   "+p.Url,14,Ink,500,true));
        Form.Children.Add(Label(L("启动条件","Launch policy")));Form.Children.Add(T(a.Block?L("必须先通过防直连规则检查","Direct connection protection required"):L("仅设置代理参数，不强制拦截直连","Sets proxy options only. Direct connections remain possible."),14,Ink,400,true));
        Footer(L("打开应用","Open app"),()=>StartTarget(a),Btn(L("编辑配置","Edit settings"),"Edit",()=>EditApp(a),plain:true));
    }
    void EditApp(Target? app,LocalProgram? found=null){
        bool codex=app?.Id=="codex";Modal(app==null?L("添加应用","Add app"):L("编辑应用","Edit app"));
        var name=Field(app?.Name??found?.Name??"");var path=Field(app?.File??found?.File??"");path.IsReadOnly=codex;name.IsReadOnly=codex;
        Form.Children.Add(T(L("应用名称","App name"),13,Soft).Space(b:6));Form.Children.Add(name);
        Form.Children.Add(Label(L("程序位置","File location")));
        var browse=Glyph("Folder",()=>{if(Pick() is string file){path.Text=file;if(name.Text=="")name.Text=Path.GetFileNameWithoutExtension(file);}},L("选择程序","Browse"),false);
        Form.Children.Add(codex?path:Pair(path,browse.Space(8)));
        int editVersion=revision;
        var choice=app?.ProfileId??"";
        var nodes=new ComboBox{Height=34,DisplayMemberPath="Name",MaxDropDownHeight=210};
        if(!codex){
            Form.Children.Add(Label(L("独立节点 · 选中后优先于下方代理","Dedicated node · overrides proxy below")));
            Form.Children.Add(nodes);
            nodes.ItemsSource=new[]{new NodeChoice("",L("使用下方代理策略","Use proxy policy below"))};nodes.SelectedIndex=0;
            nodes.Loaded+=async (_,_)=>{
                if(render)return;
                try{
                    var list=await Task.Run(()=>NodeCore.List(NodeCore.Root(vm.C.Client)));
                    if(!nodes.IsLoaded)return;
                    list.Insert(0,new("",L("使用下方代理策略","Use proxy policy below")));
                    nodes.ItemsSource=list;nodes.SelectedIndex=0;
                }catch{}
            };
        }
        var options=V();
        void Choices(){
            options.Children.Clear();
            var optionsList=vm.C.Profiles.AsEnumerable();
            if(app!=null&&NodeCore.Special(app.ProfileId))optionsList=optionsList.Prepend(vm.C.Resolve(app));
            foreach(var opt in new[]{new Profile("",L("跟随默认代理","Use default proxy"),0)}.Concat(optionsList)){
                bool active=choice==opt.Id;
                var row=Hit(H(I(active?"CheckmarkCircle":"Circle",18,active?Blue:Muted,active).Space(r:10),T(opt.Name,14,active?Blue:Ink)),
                    ()=>{choice=opt.Id;nodes.SelectedIndex=0;Choices();},active?Tint:"Transparent",8,34,10);
                row.HorizontalContentAlignment=HorizontalAlignment.Left;options.Children.Add(row);
            }
        }
        Choices();Form.Children.Add(Label(L("代理策略","Proxy policy")));Form.Children.Add(options);
        bool chromium=app?.Chromium??(found==null||new[]{"chrome","msedge","brave","code","cursor","claude","trae","discord","slack","opera","vivaldi"}.Contains(Path.GetFileNameWithoutExtension(found.File),StringComparer.OrdinalIgnoreCase)),block=app?.Block??false;
        var switches=V().Space(t:10);
        void Switches(){
            switches.Children.Clear();
            if(!codex){
                switches.Children.Add(Pair(T(L("附加 Chromium 代理参数","Add Chromium proxy flags")),Toggle(chromium,()=>{chromium=!chromium;Switches();},L("Chromium 参数","Chromium flags"))));
                switches.Children.Add(Pair(T(L("启动前强制检查防直连规则","Require protection before launch")),Toggle(block,()=>{block=!block;Switches();},L("防直连","Protection"))).Space(t:12));
            }
            switches.Children.Add(T(block?L("规则不完整时会停止启动。可在安全防护页单独配置。","Missing rules prevent launch. Configure them in Protection."):L("通过子进程环境变量传入代理，不修改系统设置。","Pass proxy variables to the child process only. System settings are unchanged."),12.5,Soft,400,true).Space(t:8));
        }
        Switches();Form.Children.Add(switches);
        UIElement? remove=app!=null&&!codex?RemoveButton(app):null;
        Footer(L("保存","Save"),()=>{
            string file=path.Text.Trim().Trim('"'),label=name.Text.Trim();
            if(label.Length is <1 or >36){Say(L("应用名称需要 1 至 36 个字符","App name must be 1–36 characters"));return;}
            if(vm.Demo&&file=="")file=label+".exe";
            if(!vm.Demo&&(!Path.IsPathFullyQualified(file)||file.StartsWith(@"\\")||!File.Exists(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))){Say(L("请选择本地可执行文件","Choose a local executable"));return;}
            if(vm.C.Apps.Any(a=>a!=app&&(a.Name.Equals(label,StringComparison.OrdinalIgnoreCase)||a.File.Equals(file,StringComparison.OrdinalIgnoreCase)))){Say(L("应用已存在","App already exists"));return;}
            if(!vm.Demo&&app!=null&&(file!=app.File||!block)&&OwnRule(app.File)){Say(L("请先在安全防护页移除原规则","Remove the original rule in Protection first"));return;}
            if(Exclusive||editVersion!=revision||app!=null&&!vm.C.Apps.Contains(app)){Say(L("当前忙碌或配置已变化，请重试","Busy or changed. Retry."));return;}
            var selected=nodes.SelectedItem as NodeChoice;
            var chosen=selected!=null&&selected.Id!=""?selected.Id:choice;
            if(app!=null&&NodeCore.Special(app.ProfileId)&&CoreFor(vm.C.DedicatedPort(app)).Active&&(chosen!=app.ProfileId||file!=app.File)){Say(L("请先在节点页停止独立节点","Stop the node in Control Center first"));return;}
            var target=new Target(app?.Id??Guid.NewGuid().ToString("N"),label,file,chosen,chromium,block,NodeCore.Special(chosen)?app?.NodeName:null,NodeCore.Special(chosen)?app?.NodePort??0:0);
            if(NodeCore.Special(chosen)&&selected?.Id==chosen){
                target=target with{NodeName=selected.Name,NodePort=vm.C.AllocatePort(target,scan?.Listeners??[])};
                if(target.NodePort==0){Say(L("没有空闲端口","No free port"));return;}
            }
            if(app==null)vm.C.Apps.Add(target);else vm.C.Apps[vm.C.Apps.IndexOf(app)]=target;
            Save(L("已保存 ","Saved ")+label);if(!vm.Demo)_=Refresh(false);
        },remove);
    }
    void Profiles(){
        ProfilePanel();
        var found=vm.Demo?[10808]:scan?.Ports??new List<int>();
        var box=V(Pair(T(L("代理监听端口","Proxy ports"),16,Ink,600),Btn(L("重新扫描","Rescan"),"ArrowSync",()=>_=Discover(),plain:true)));
        box.Children.Add(T(found.Count==0?L("未发现受支持的本地代理端口。","No supported local proxy ports found."):L("识别到的监听端口可能包含管理端口，使用前请先测速。","Detected ports may include admin ports. Test before use."),13,Soft,400,true).Space(t:4));
        foreach(var port in found.Take(8))box.Children.Add(Pair(T("127.0.0.1:"+port,14,Ink,500),Btn(L("使用此端口","Use port"),"Add",()=>EditProxy(null,port),plain:true)).Space(t:9));
        Put(Card(box));Put(Help(L("更改默认代理","Change default proxy"),L("跟随默认代理的应用将在下次启动时采用新配置。已固定代理的应用保持原配置。","Apps using the default proxy will switch on next launch. Pinned apps will keep their current proxy.")));
    }
    void SelectProfile(Profile p){
        if(routing||batching||fixing||starting||discovering||probing||checking){Say(L("正在检测，请稍候","Test in progress"));return;}
        if(!vm.C.Profiles.Contains(p))return;
        var previous=vm.Current;sampleFailed=true;revision++;vm.C.Active=p.Id;checks.Clear();routeMessage=null;
        if(!vm.C.Priority.Contains(p.Id)&&vm.C.FailoverEnabled){vm.C.FailoverEnabled=false;routeMessage=L("所选代理不在切换列表中，已关闭故障切换","Proxy outside the priority list. Failover disabled.");}
        if(!vm.Demo){vm.Data=store!.Samples(p);vm.Info=new();scan=null;due=DateTime.MinValue;}
        var warning=routeMessage;
        Save(L("已切换至 ","Switched to ")+p.Name);
        if(vm.Current==p&&previous.Id!=p.Id)Switched(previous,p,L("手动切换","Manual switch")+(warning==null?"":" · "+warning));
        if(!vm.Demo)_=Refresh(false);
    }
    void EditProxy(Profile? p,int port=10808){
        if(Exclusive){Say(L("检测中，请稍后再试","Test in progress. Try again shortly."));return;}
        Modal(p==null?L("新建代理","New proxy"):L("编辑代理","Edit proxy"));var name=Field(p?.Name??"");var field=Field((p?.Port??port).ToString());
        Form.Children.Add(T(L("配置名称","Profile name"),13,Soft).Space(b:6));Form.Children.Add(name);Form.Children.Add(Label(L("代理协议","Protocol")));
        int proto=p?.Protocol=="SOCKS5"?1:0;
        var container=new ContentControl();
        void Update()=>container.Content=Seg(["HTTP","SOCKS5"],proto,i=>{proto=i;Update();},118);
        Update();Form.Children.Add(container);Form.Children.Add(Label(L("本机端口","Local port")));
        Form.Children.Add(Pair(field,T(L("  地址固定为 127.0.0.1","  Host fixed at 127.0.0.1"),13,Soft)));
        Form.Children.Add(T(L("仅支持无需身份验证的本地代理。","Local proxies without authentication only."),13,Soft).Space(t:12));
        UIElement? del=null;
        if(p!=null&&p.Id!=vm.Current.Id)del=Btn(L("删除","Delete"),null,()=>{
            if(vm.C.Apps.Any(a=>a.ProfileId==p.Id)){Say(L("请先更改使用该代理的应用配置","Reassign apps using this proxy first"));return;}
            Confirm(L("删除代理","Delete proxy"),L("确定删除 ","Delete ")+p.Name+"？",L("删除","Delete"),()=>{vm.C.Profiles.Remove(p);vm.C.Priority.Remove(p.Id);if(vm.C.Priority.Count<2)vm.C.FailoverEnabled=false;Save(L("已删除代理","Proxy deleted"));});
        },plain:true,color:Red);
        Footer(L("保存","Save"),()=>{
            if(routing||batching||fixing||starting||probing||discovering||checking){Say(L("正在检测，请稍候","Test in progress"));return;}
            int.TryParse(field.Text,out int n);
            var item=new Profile(p?.Id??Guid.NewGuid().ToString("N"),name.Text.Trim(),n,proto==0?"HTTP":"SOCKS5");
            if(vm.C.Apps.Any(x=>NodeCore.Special(x.ProfileId)&&n==vm.C.DedicatedPort(x))){Say(L("此端口已留给独立节点","Port reserved for a dedicated node"));return;}
            if(!item.Valid()){Say(L("请填写名称和有效端口（1–65535）","Enter a name and port (1–65535)"));return;}
            if(vm.C.Profiles.Any(v=>v!=p&&(v.Name==item.Name||v.Url==item.Url))){Say(L("代理名称或地址重复","Duplicate name or address"));return;}
            if(p?.Id=="default")vm.C.AutoProxy=false;
            if(p==null)vm.C.Profiles.Add(item);else vm.C.Profiles[vm.C.Profiles.IndexOf(p)]=item;
            if(vm.Current.Id==item.Id)SelectProfile(item);else Save(L("已保存代理 ","Saved proxy ")+item.Name);
        },del);
    }
}
