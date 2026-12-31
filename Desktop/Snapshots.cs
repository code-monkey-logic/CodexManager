using System.Text.Json;
namespace Manager;

public record Preferences(bool English,bool Dark,bool SystemTheme,string Face="Auto",int TextScale=1);
public record Snapshot(DateTime Created,Config Settings,Preferences Look) {
    public string Summary(){
        var c=Settings;
        return $"{Created.ToLocalTime():yyyy-MM-dd  HH:mm:ss}  ·  {c.Selected().Name}  ·  "+
            L($"{c.Apps.Count} 个应用 / {c.Profiles.Count} 个代理",$"{c.Apps.Count} apps / {c.Profiles.Count} proxies");
    }
    public string Diff(Config? current,Preferences look){
        var c=Settings;
        var lines=new List<string>();
        void Row(string label,object? old,object? next){
            if(current==null||!Equals(old,next))lines.Add(label+"   "+(current==null?"":(old??"—")+" → ")+(next??"—"));
        }
        string On(bool on)=>on?L("开启","On"):L("关闭","Off");
        string Theme(Preferences p)=>p.SystemTheme?L("跟随系统","System"):p.Dark?L("深色","Dark"):L("浅色","Light");
        string Proxy(Profile p)=>p.Name+" · "+p.Protocol+" "+p.Port;
        string App(Target a,Config cfg)=>a.Name+" · "+(a.ProfileId==""?L("默认","Default"):cfg.Resolve(a).Name)+" · "+a.File+
            (a.Block?" · "+L("防直连","Guard"):"")+(a.Chromium?" · Chromium":"");
        Row(L("默认代理","Default"),current?.Selected().Name,c.Selected().Name);
        foreach(string id in (current?.Profiles??[]).Concat(c.Profiles).Select(x=>x.Id).Distinct()){
            var a=current?.Profiles.Find(p=>p.Id==id);var b=c.Profiles.Find(p=>p.Id==id);
            Row(L("代理","Proxy"),a==null?null:Proxy(a),b==null?null:Proxy(b));
        }
        foreach(string id in (current?.Apps??[]).Concat(c.Apps).Select(x=>x.Id).Distinct()){
            var a=current?.Apps.Find(t=>t.Id==id);var b=c.Apps.Find(t=>t.Id==id);
            Row(L("应用","App"),a==null?null:App(a,current!),b==null?null:App(b,c));
        }
        string Order(Config cfg)=>string.Join(" → ",cfg.Priority.Select(id=>cfg.Profiles.First(p=>p.Id==id).Name));
        Row(L("优先级","Priority"),current==null?null:Order(current),Order(c));
        Row(L("代理客户端","Client"),current?.Client,c.Client);
        Row(L("端口识别","Detect port"),current?.AutoProxy,c.AutoProxy);
        Row(L("间隔（秒）","Interval (s)"),current?.Interval,c.Interval);
        foreach(var (label,get) in new (string,Func<Config,bool>)[]{
            (L("故障切换","Failover"),x=>x.FailoverEnabled),(L("定时测速","Monitoring"),x=>x.Monitoring),(L("Codex 单独测速","Codex tests"),x=>x.MonitorCodex),
            (L("断开提醒","Alerts"),x=>x.Alerts),(L("自动恢复","Recovery"),x=>x.Recover),(L("收至托盘","Tray"),x=>x.Tray)})
            Row(label,current==null?null:On(get(current)),On(get(c)));
        Row(L("字体","Font"),look.Face,Look.Face);
        Row(L("字号","Size"),TypeSettings.ScaleName(look.TextScale),TypeSettings.ScaleName(Look.TextScale));
        Row(L("语言","Language"),look.English?"English":"简体中文",Look.English?"English":"简体中文");
        Row(L("外观","Theme"),Theme(look),Theme(Look));
        return lines.Count==0?L("主要设置相同","No visible changes"):string.Join("\n",lines);
    }
}

public partial class Store {
    string SnapDir=>PathName("snapshots");
    string SettingsFile=>PathName("settings.json");
    public Preferences Look(){
        string face="Auto";int size=1;
        string file=PathName("typography.txt");
        if(File.Exists(file)){
            var data=File.ReadAllLines(file);
            if(data.Length==2&&int.TryParse(data[1],out var n)&&n is >=0 and <=2){
                if(TypeSettings.Choices.Contains(data[0]))face=data[0];
                size=n;
            }
        }
        return new(File.Exists(PathName("english.flag")),File.Exists(PathName("dark.flag")),File.Exists(PathName("system-theme.flag")),face,size);
    }
    static void Atomic(string path,string text){
        var tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        try{File.WriteAllText(tmp,text);File.Move(tmp,path,true);}
        finally{if(File.Exists(tmp))File.Delete(tmp);}
    }
    void SetLook(Preferences value){
        void Flag(string key,bool on){
            var path=PathName(key+".flag");
            if(on&&!File.Exists(path))Atomic(path,"1");
            if(!on&&File.Exists(path))File.Delete(path);
        }
        var existing=Look();
        if(value.Face!=existing.Face||value.TextScale!=existing.TextScale){
            string name=TypeSettings.Choices.Contains(value.Face)?value.Face:"Auto";
            int scale=value.TextScale is >=0 and <=2?value.TextScale:1;
            Atomic(PathName("typography.txt"),name+"\n"+scale);
        }
        Flag("english",value.English);Flag("dark",value.Dark);Flag("system-theme",value.SystemTheme);
    }
    IEnumerable<(string Path,Snapshot Value)> ValidCopies(){
        if(!Directory.Exists(SnapDir))yield break;
        foreach(var path in Directory.EnumerateFiles(SnapDir,"*.json").OrderDescending()){
            Snapshot? item;
            try{item=JsonSerializer.Deserialize<Snapshot>(File.ReadAllText(path));}
            catch(Exception ex) when(ex is IOException or JsonException or UnauthorizedAccessException){continue;}
            if(item?.Look!=null&&item.Settings?.Valid()==true)yield return(path,item);
        }
    }
    public List<Snapshot> Copies()=>ValidCopies().Take(5).Select(x=>x.Value).ToList();
    public bool Backup(){
        if(!File.Exists(SettingsFile))return false;
        var cfg=Read();var look=Look();
        var list=ValidCopies().ToList();
        if(list.Count>0&&list[0].Value.Look==look&&JsonSerializer.Serialize(cfg)==JsonSerializer.Serialize(list[0].Value.Settings))return false;
        Directory.CreateDirectory(SnapDir);
        var copy=new Snapshot(DateTime.UtcNow,cfg,look);
        Atomic(Path.Combine(SnapDir,$"{copy.Created:yyyyMMddHHmmssfffffff}-{Guid.NewGuid():N}.json"),JsonSerializer.Serialize(copy));
        foreach(var old in list.Skip(4))File.Delete(old.Path);
        return true;
    }
    public void ChangeLook(Preferences next){
        var previous=Look();if(previous==next)return;
        Backup();
        try{SetLook(next);}catch{SetLook(previous);throw;}
    }
    static void Validate(Config c){
        if(!c.Valid())throw new InvalidDataException(L("配置含重复或无效的应用、代理或优先级","Invalid app, proxy or priority references"));
    }
    void Commit(Config c)=>Atomic(SettingsFile,JsonSerializer.Serialize(c,new JsonSerializerOptions{WriteIndented=true}));
    public void Save(Config cfg){
        Validate(cfg);
        if(File.Exists(SettingsFile)){
            if(JsonSerializer.Serialize(Read())==JsonSerializer.Serialize(cfg))return;
            Backup();
        }
        Commit(cfg);
    }
    public void Restore(Snapshot item){
        Validate(item.Settings);
        var old=Look();Config? previous=null;
        if(File.Exists(SettingsFile)){
            try{previous=Read();}
            catch(Exception ex) when(ex is InvalidDataException or JsonException){
                File.Copy(SettingsFile,PathName($"settings-corrupt-{Guid.NewGuid():N}.json"));
            }
            if(previous!=null)Backup();
        }
        var cfg=item.Settings.Copy();
        cfg.ApprovedClient=cfg.Client==previous?.ApprovedClient&&cfg.Client==item.Settings.ApprovedClient?cfg.Client:"";
        cfg.LastSwitchUtc=previous?.LastSwitchUtc??default;
        try{SetLook(item.Look);Commit(cfg);}catch{SetLook(old);throw;}
    }
}

public partial class Shell {
    void ApplyLook(){
        var p=store!.Look();TypeSettings.Set(p.Face,p.TextScale);English=p.English;systemTheme=p.SystemTheme;Dark=systemTheme?WindowsDark():p.Dark;
        updateNote=L("当前版本 ","Current version ")+Updates.Current+" · GitHub Releases";
    }
    bool RecoverStartup(){
        if(store==null)return false;
        var copies=store.Copies();
        if(copies.Count==0){
            var confirm=MessageBox.Show(L("没有可用的快照。保留损坏文件，使用默认配置重新启动管理器？AI 账号和系统规则不受影响。","No valid snapshot. Keep the damaged file and use default settings? AI accounts and firewall rules will be preserved."),
                "Codex Manager",MessageBoxButton.YesNo,MessageBoxImage.Warning,MessageBoxResult.No);
            if(confirm!=MessageBoxResult.Yes)return false;
            store.Restore(new(DateTime.UtcNow,new Config(),store.Look()));InitLocal();return true;
        }
        foreach(var copy in copies){
            var msg=L("当前配置无法读取。恢复此快照并保留原文件？选“否”查看更早的快照。","Unreadable settings. Restore this snapshot and keep the damaged file? Choose No for older snapshots.")+
                "\n\n"+copy.Summary()+"\n"+copy.Diff(null,store.Look());
            var answer=MessageBox.Show(msg,"Codex Manager",MessageBoxButton.YesNoCancel,MessageBoxImage.Warning,MessageBoxResult.Cancel);
            if(answer==MessageBoxResult.Cancel)return false;
            if(answer!=MessageBoxResult.Yes)continue;
            store.Restore(copy);ApplyLook();InitLocal();return true;
        }
        return false;
    }
    void BackupCenter(){
        var list=render?new List<Snapshot>{new(DateTime.UtcNow,vm.C,new(English,Dark,false))}:store!.Copies();
        var box=V(Pair(T(L("配置快照","Settings snapshots"),17,Ink,620),Btn(L("立即备份","Back up now"),null,()=>{
            if(render||Exclusive){Say(L("请等待当前操作完成","Wait for the current operation"));return;}
            try{
                if(!File.Exists(store!.PathName("settings.json")))store.Save(vm.C);
                Say(store.Backup()?L("已保存快照","Snapshot saved"):L("已有相同的最新快照","Already backed up"));Draw();
            }catch(Exception e){Say(e.Message);}
        })),T(L("自动保留最近 5 份不同的有效配置。AI 密钥和账号独立保存。","Keeps five valid snapshots. AI accounts and keys stay separate."),13,Soft,400,true).Space(t:8));
        foreach(var copy in list){
            box.Children.Add(Rule().Space(t:14,b:12));
            box.Children.Add(Pair(T(copy.Summary(),13.5,Ink,500,true).Space(r:10),Btn(L("对比并恢复","Compare & restore"),null,()=>{
                if(render||Exclusive){Say(L("请等待当前操作完成","Wait for the current operation"));return;}
                int rev=revision;
                Confirm(L("恢复配置","Restore settings"),copy.Summary()+"\n\n"+copy.Diff(vm.C,store!.Look())+
                    L("\n\n保留当前配置备份。不会恢复旧的启动授权，也不会改动防火墙或 AI 账号。","\n\nCurrent settings will be backed up. No old launch permissions, firewall changes or AI account changes."),L("确认恢复","Restore"),async ()=>{
                    if(Exclusive||rev!=revision){HideForm();Say(L("状态已变化，请重试","State changed. Retry."));return;}
                    try{
                        if(cores.Values.Any(x=>x.Active)){HideForm();Say(L("请先停止独立节点再恢复配置","Stop dedicated nodes before restoring"));return;}
                        store.Restore(copy);HideForm();revision++;InitLocal();ApplyLook();ResetReport();outages=failedTests=0;
                        DisposeTray();SetupTray();Rebuild();await Refresh(false);
                        int missing=vm.C.Apps.Count(a=>!File.Exists(a.File));
                        Say(L($"已恢复配置 · {missing} 个应用路径需检查",$"Restored · {missing} missing app paths"));
                    }catch(Exception e){Say(e.Message);}
                });
            })));
        }
        if(list.Count==0)box.Children.Add(T(L("暂无快照，保存设置前将自动备份。","No snapshots yet. Changes will trigger a backup."),14,Soft).Space(t:20));
        Put(Card(box));
        Put(Help(L("本机恢复","Local recovery"),L("恢复后重新检查应用路径和代理端口。当前运行中的应用保持原状。","App paths and proxy ports are rechecked. Running apps are left alone.")));
    }
}
