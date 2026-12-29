namespace Manager;
public partial class Shell {
    TextBlock Label(string s)=>T(s,13,Soft,500).Space(0,13,0,7);
    string? Pick(){
        if(vm.Demo){Say("预览模式可直接输入示例路径");return null;}
        var dlg=new Microsoft.Win32.OpenFileDialog{Filter="Windows 应用 (*.exe)|*.exe",CheckFileExists=true};
        return dlg.ShowDialog(this)==true?dlg.FileName:null;
    }
    void Confirm(string title,string note,string label,Action action){
        Modal(title);Form.Children.Add(T(note,14,Soft,400,true));Footer(label,action);
    }
    void Applications(){
        var items=V(Pair(T("应用与代理",17,Ink,620),T($"共 {vm.C.Apps.Count} 个应用",13,Soft)).Space(b:10));
        foreach(var a in vm.C.Apps){
            var on=vm.Running.Contains(a.Id);var p=vm.C.Resolve(a);
            var controls=H(Chip(on?"运行中":"未运行",on?Green:Muted).Space(r:16),
                Btn(on?"打开":"启动","Play",()=>StartTarget(a)).Space(r:8),Glyph("Edit",()=>EditApp(a),"编辑 "+a.Name),Glyph("ChevronRight",()=>AppDetails(a),"查看详情"));
            var caption=V(T(a.Name,15,Ink,600),T((a.ProfileId==""?"跟随默认  ·  ":"固定代理  ·  ")+p.Name+"  ·  "+p.Address,13,Soft).Space(t:4)).Mid().Space(14);
            var row=new DockPanel();row.Children.Add(Logo(a.Id,vm.Demo||a.Id=="codex"?"":a.File,40));row.Children.Add(Pair(caption,controls));
            items.Children.Add(Rule());items.Children.Add(row.Space(t:18,b:18));
        }
        Put(Card(items));
        Put(Help("代理如何生效","代理设置在下次启动时传给应用。已运行的应用需要先从托盘完全退出。部分程序会忽略代理参数，实际连接可在应用详情中核对。"));
        Put(Card(Pair(V(T("原版启动器",15,Ink,600),T("沿用原版自动选端口及防火墙检查，独立于这里的代理设置。",13,Soft,400,true).Space(t:5)),Btn("打开原版","Open",Original))));
    }
    Border Help(string title,string body){
        var h=new DockPanel();h.Children.Add(I("Info",20,Blue).Space(r:13));h.Children.Add(V(T(title,14,Ink,550),T(body,13.5,Soft,400,true).Space(t:5)));
        return Box(h,Dark?"#1F3046":"#E9F2FF",15,18);
    }
    void AppDetails(Target a){
        Modal(a.Name);
        var p=vm.C.Resolve(a);
        Form.Children.Add(H(Logo(a.Id,vm.Demo||a.Id=="codex"?"":a.File,45).Space(r:13),V(T(vm.Running.Contains(a.Id)?"运行中":"未运行",16,Ink,600),T("已观察到 "+vm.Counts.GetValueOrDefault(a.Id)+" 条代理连接",13,Soft)).Mid()));
        Form.Children.Add(Label("程序位置"));Form.Children.Add(T(vm.Demo?"示例应用":a.File,14,Ink,400,true));
        Form.Children.Add(Label("启动代理"));Form.Children.Add(T(p.Name+"   ·   "+p.Url,14,Ink,500,true));
        Form.Children.Add(Label("启动条件"));Form.Children.Add(T(a.Block?"必须先通过防直连规则检查":"仅设置代理参数，不强制拦截直连",14,Ink,400,true));
        Footer("打开应用",()=>StartTarget(a),Btn("编辑配置","Edit",()=>EditApp(a),plain:true));
    }
    void EditApp(Target? app){
        bool codex=app?.Id=="codex";Modal(app==null?"添加应用":"编辑应用");
        var name=Field(app?.Name??"");var path=Field(app?.File??"");path.IsReadOnly=codex;name.IsReadOnly=codex;
        Form.Children.Add(T("应用名称",13,Soft).Space(b:6));Form.Children.Add(name);
        Form.Children.Add(Label("程序位置"));
        var browse=Glyph("Folder",()=>{if(Pick() is string file){path.Text=file;if(name.Text=="")name.Text=Path.GetFileNameWithoutExtension(file);}},"选择程序",false);
        Form.Children.Add(codex?path:Pair(path,browse.Space(8)));
        var choice=app?.ProfileId??"";var options=V();
        void Choices(){
            options.Children.Clear();
            foreach(var opt in new[]{new Profile("","跟随默认代理",0)}.Concat(vm.C.Profiles)){
                bool active=choice==opt.Id;
                var row=Hit(H(I(active?"CheckmarkCircle":"Circle",18,active?Blue:Muted,active).Space(r:10),T(opt.Name,14,active?Blue:Ink)),
                    ()=>{choice=opt.Id;Choices();},active?Tint:"Transparent",8,34,10);
                row.HorizontalContentAlignment=HorizontalAlignment.Left;options.Children.Add(row);
            }
        }
        Choices();Form.Children.Add(Label("代理策略"));Form.Children.Add(options);
        bool chromium=app?.Chromium??true,block=app?.Block??false;
        var switches=V().Space(t:10);
        void Switches(){
            switches.Children.Clear();
            if(!codex){
                switches.Children.Add(Pair(T("附加 Chromium 代理参数"),Toggle(chromium,()=>{chromium=!chromium;Switches();},"Chromium 参数")));
                switches.Children.Add(Pair(T("启动前强制检查防直连规则"),Toggle(block,()=>{block=!block;Switches();},"防直连")).Space(t:12));
            }
            switches.Children.Add(T(block?"规则不完整时会停止启动。可在安全防护页单独配置。":"通过子进程环境变量传入代理，不修改系统设置。",12.5,Soft,400,true).Space(t:8));
        }
        Switches();Form.Children.Add(switches);
        UIElement? remove=null;
        if(app!=null&&!codex)remove=Btn("移除",null,()=>Confirm("移除应用","将从管理列表移除 "+app.Name+"，保留程序和系统规则。","移除",()=>{
            if(!vm.Demo&&OwnRule(app.File)){Say("请先在安全防护页移除该应用的规则");return;}
            vm.C.Apps.Remove(app);Save("应用已移除");}),plain:true,color:Red);
        Footer("保存",()=>{
            string file=path.Text.Trim().Trim('"'),label=name.Text.Trim();
            if(label.Length is <1 or >36){Say("应用名称需要 1 至 36 个字符");return;}
            if(vm.Demo&&file=="")file=label+".exe";
            if(!vm.Demo&&(!Path.IsPathFullyQualified(file)||file.StartsWith(@"\\")||!File.Exists(file)||!file.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))){Say("请选择本地可执行文件");return;}
            if(vm.C.Apps.Any(a=>a!=app&&(a.Name.Equals(label,StringComparison.OrdinalIgnoreCase)||a.File.Equals(file,StringComparison.OrdinalIgnoreCase)))){Say("应用已存在");return;}
            if(!vm.Demo&&app!=null&&(file!=app.File||!block)&&OwnRule(app.File)){Say("请先在安全防护页移除原规则");return;}
            var target=new Target(app?.Id??Guid.NewGuid().ToString("N"),label,file,choice,chromium,block);
            if(app==null)vm.C.Apps.Add(target);else vm.C.Apps[vm.C.Apps.IndexOf(app)]=target;
            Save("已保存 "+label);if(!vm.Demo)_=Refresh(false);
        },remove);
    }
    void Profiles(){
        foreach(var p in vm.C.Profiles){
            bool active=vm.Current.Id==p.Id;
            int count=vm.C.Apps.Count(x=>vm.C.Resolve(x).Id==p.Id);
            var group=H(Glyph("Flash",()=>_=TestNow(p),"测试此代理"),Glyph("Edit",()=>EditProxy(p),"编辑此代理").Space(r:12));
            if(active)group.Children.Add(Chip("默认代理",Blue));else group.Children.Add(Btn("设为默认",null,()=>SelectProfile(p)));
            var row=new DockPanel();row.Children.Add(Square("Globe",active?Blue:Purple,44).Space(r:14));
            row.Children.Add(Pair(V(T(p.Name,16,Ink,600),T($"{p.Protocol}    {p.Address}   ·   {count} 个应用",13,Soft).Space(t:4)),group));
            Put(Card(row));
        }
        var found=vm.Demo?[10808]:scan?.Ports??new List<int>();
        var box=V(Pair(T("v2rayN 本地端口",16,Ink,600),Btn("重新扫描","ArrowSync",()=>_=Refresh(true),plain:true)));
        box.Children.Add(T(found.Count==0?"暂未发现 v2rayN 的 IPv4 监听端口。":"识别到的监听端口可能包含管理端口，使用前请先测速。",13,Soft,400,true).Space(t:4));
        foreach(var port in found.Take(8))box.Children.Add(Pair(T("127.0.0.1:"+port,14,Ink,500),Btn("使用此端口","Add",()=>EditProxy(null,port),plain:true)).Space(t:9));
        Put(Card(box));Put(Help("更改默认代理","跟随默认代理的应用将在下次启动时采用新配置。已固定代理的应用保持原配置。"));
    }
    void SelectProfile(Profile p){
        revision++;vm.C.Active=p.Id;checks.Clear();
        if(!vm.Demo){vm.Data=store!.Samples(p);vm.Info=new();scan=null;due=DateTime.MinValue;}
        Save("已切换至 "+p.Name);if(!vm.Demo)_=Refresh(false);
    }
    void EditProxy(Profile? p,int port=10808){
        Modal(p==null?"新建代理":"编辑代理");var name=Field(p?.Name??"");var field=Field((p?.Port??port).ToString());
        Form.Children.Add(T("配置名称",13,Soft).Space(b:6));Form.Children.Add(name);Form.Children.Add(Label("代理协议"));
        int proto=p?.Protocol=="SOCKS5"?1:0;
        var container=new ContentControl();
        void Update()=>container.Content=Seg(["HTTP","SOCKS5"],proto,i=>{proto=i;Update();},118);
        Update();Form.Children.Add(container);Form.Children.Add(Label("本机端口"));
        Form.Children.Add(Pair(field,T("  地址固定为 127.0.0.1",13,Soft)));
        Form.Children.Add(T("仅支持无需身份验证的本地代理。",13,Soft).Space(t:12));
        UIElement? del=null;
        if(p!=null&&p.Id!=vm.Current.Id)del=Btn("删除",null,()=>{
            if(vm.C.Apps.Any(a=>a.ProfileId==p.Id)){Say("请先更改使用该代理的应用配置");return;}
            Confirm("删除代理","确定删除 "+p.Name+"？","删除",()=>{vm.C.Profiles.Remove(p);Save("已删除代理");});
        },plain:true,color:Red);
        Footer("保存",()=>{
            int.TryParse(field.Text,out int n);
            var item=new Profile(p?.Id??Guid.NewGuid().ToString("N"),name.Text.Trim(),n,proto==0?"HTTP":"SOCKS5");
            if(!item.Valid()){Say("请填写名称和有效端口（1–65535）");return;}
            if(vm.C.Profiles.Any(v=>v!=p&&(v.Name==item.Name||v.Url==item.Url))){Say("代理名称或地址重复");return;}
            if(p==null)vm.C.Profiles.Add(item);else vm.C.Profiles[vm.C.Profiles.IndexOf(p)]=item;
            if(vm.Current.Id==item.Id)SelectProfile(item);else Save("已保存代理 "+item.Name);
        },del);
    }
}
