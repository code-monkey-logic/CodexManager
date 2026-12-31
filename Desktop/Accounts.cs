using System.Net.Http;
using System.Net;
namespace Manager;

public enum TestFailure { None,Key,Permission,Limit,Timeout,Network,Model,Format,Service,Cancelled }
public record AccountInfo(bool Star=false,DateTime? LastOk=null,long? Ms=null,TestFailure Failure=TestFailure.None){
    public AccountInfo Result(TestFailure error,long elapsed)=>error==TestFailure.None?
        this with{LastOk=DateTime.UtcNow,Ms=elapsed,Failure=error}:this with{Failure=error};
    public string Status(){
        var ok=LastOk.HasValue?L("上次成功 ","Last OK ")+LastOk.Value.ToLocalTime().ToString("MM-dd HH:mm")+" · "+Ms+" ms":"";
        return string.Join("    ",new[]{ok,AccountChecks.Explain(Failure)}.Where(x=>x!=""));
    }
}
public static class AccountChecks {
    public const string Prompt="Reply with OK only.";
    public static Provider Copy(Provider source)=>source with{Id=Guid.NewGuid().ToString("N"),Token="",
        Name=source.Name[..Math.Min(40,source.Name.Length)]+L(" 副本"," copy")};
    public static TestFailure Classify(Exception ex)=>ex switch{
        OperationCanceledException or TimeoutException=>TestFailure.Timeout,
        HttpRequestException h=>h.StatusCode switch{
            HttpStatusCode.Unauthorized=>TestFailure.Key,
            HttpStatusCode.Forbidden=>TestFailure.Permission,
            HttpStatusCode.TooManyRequests=>TestFailure.Limit,
            HttpStatusCode.RequestTimeout or HttpStatusCode.GatewayTimeout=>TestFailure.Timeout,
            null=>TestFailure.Network,
            >=HttpStatusCode.InternalServerError=>TestFailure.Service,
            _=>TestFailure.Model
        },
        ArgumentException=>TestFailure.Model,
        _=>TestFailure.Format
    };
    public static string Explain(TestFailure failure)=>failure switch{
        TestFailure.Key=>L("401 · 密钥无效或已过期","401 · Check key or expiry"),
        TestFailure.Permission=>L("403 · 请检查模型权限、区域及访问策略","403 · Check model access, region and policy"),
        TestFailure.Limit=>L("429 · 请求限流或额度不足","429 · Rate or quota limit"),
        TestFailure.Timeout=>L("请求超时，请检查网络和服务状态","Timed out. Check connectivity and service."),
        TestFailure.Network=>L("无法连接，请检查网络或代理","Connection failed. Check network or proxy."),
        TestFailure.Model=>L("请检查模型、接口协议和地址","Check model ID, protocol and URL"),
        TestFailure.Service=>L("服务端异常，请稍后再试","Service error. Retry later."),
        TestFailure.Format=>L("响应格式不匹配，请核对接口协议","Unexpected response. Check the API protocol."),
        TestFailure.Cancelled=>L("已取消","Canceled"),_=>""
    };
    public static async Task<TestFailure> Run(IEnumerable<Provider> accounts,Func<Provider,CancellationToken,Task> send,
        Action<Provider,TestFailure,long> finish,CancellationToken token){
        foreach(var account in accounts.DistinctBy(p=>p.Id)){
            if(token.IsCancellationRequested)return TestFailure.Cancelled;
            var watch=Stopwatch.StartNew();TestFailure error=TestFailure.None;
            try{await send(account,token);}
            catch(Exception ex){error=Classify(ex);}
            if(token.IsCancellationRequested)return TestFailure.Cancelled;
            finish(account,error,watch.ElapsedMilliseconds);
            if(error==TestFailure.Limit)return error;
        }
        return TestFailure.None;
    }
}
public partial class Store {
    public Dictionary<string,AccountInfo> LoadStats(){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="SELECT id,star,ok,ms,failure FROM account_stats";
        using var r=q.ExecuteReader();var result=new Dictionary<string,AccountInfo>();
        while(r.Read())result[r.GetString(0)]=new(r.GetBoolean(1),r.IsDBNull(2)?null:new DateTime(r.GetInt64(2),DateTimeKind.Utc),
            r.IsDBNull(3)?null:r.GetInt64(3),(TestFailure)r.GetInt32(4));
        return result;
    }
    public void SaveStat(string id,AccountInfo? info){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText=info==null?"DELETE FROM account_stats WHERE id=$id":"INSERT OR REPLACE INTO account_stats VALUES($id,$s,$t,$ms,$e)";
        q.Parameters.AddWithValue("$id",id);
        if(info!=null){
            q.Parameters.AddWithValue("$s",info.Star);q.Parameters.AddWithValue("$t",(object?)info.LastOk?.Ticks??DBNull.Value);
            q.Parameters.AddWithValue("$ms",(object?)info.Ms??DBNull.Value);q.Parameters.AddWithValue("$e",(int)info.Failure);
        }
        q.ExecuteNonQuery();
    }
}
public partial class Shell {
    Dictionary<string,AccountInfo> stats=new();
    readonly HashSet<string> picked=new();
    string findAccount="",batchNote="";
    bool starsOnly;
    AccountInfo Stat(Provider p)=>stats.GetValueOrDefault(p.Id)??new();
    void UpdateStat(string id,AccountInfo? value){
        if(value==null){stats.Remove(id);picked.Remove(id);}else stats[id]=value;
        try{if(!render)store!.SaveStat(id,value);}catch{Say(L("统计信息未能保存","Could not save statistics"));}
    }
    void SavedAccounts(Provider? current){
        var items=vault!.Items;
        var title=T(L("已保存的账号","Saved accounts")+"  ·  "+items.Count,16,Ink,610);
        var batch=Btn(L("批量测速","Test selected"),"Flash",()=>ConfirmTests(items.Where(p=>picked.Contains(p.Id)).ToArray()),true);
        var count=T("",13,Soft);
        var filter=Field(findAccount);
        filter.ToolTip=L("搜索账号、模型或域名","Search account, model or domain");
        System.Windows.Automation.AutomationProperties.SetName(filter,(string)filter.ToolTip);
        var hint=T((string)filter.ToolTip,13,Soft).Space(l:12);hint.IsHitTestVisible=false;
        var holder=new Grid();holder.Children.Add(filter);holder.Children.Add(hint);
        var list=V();
        void Count(){
            count.Text=L($"已选 {picked.Count}",$"{picked.Count} selected");
            batch.IsEnabled=request==null&&picked.Count>0;
        }
        IEnumerable<Provider> Visible()=>items.Where(p=>(!starsOnly||Stat(p).Star)&&
            (p.Name+" "+p.Model+" "+p.Endpoint().Authority).Contains(findAccount.Trim(),StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(p=>Stat(p).Star).ThenByDescending(p=>p==current);
        void Rows(){
            hint.Visibility=filter.Text.Length==0?Visibility.Visible:Visibility.Hidden;
            list.Children.Clear();Count();
            foreach(var p in Visible()){
                var status=Stat(p);
                var check=new CheckBox{IsChecked=picked.Contains(p.Id),VerticalAlignment=VerticalAlignment.Center,IsEnabled=request==null};
                System.Windows.Automation.AutomationProperties.SetName(check,L("选中 ","Select ")+p.Name);
                check.Click+=(_,_)=>{if(check.IsChecked==true)picked.Add(p.Id);else picked.Remove(p.Id);Count();};
                var fav=Hit(T(status.Star?"★":"☆",20,status.Star?Orange:Soft),()=>{UpdateStat(p.Id,status with{Star=!status.Star});Rows();},
                    height:32,pad:6,tip:(status.Star?L("取消收藏 ","Unfavorite "):L("收藏 ","Favorite "))+p.Name);
                var left=V(T(p.Name,14.5,Ink,600),T(p.Model+" · "+p.Endpoint().Authority,12.5,Soft).Space(t:4));
                left.ToolTip=p.Name+"\n"+p.Model+" · "+p.Endpoint().Authority;
                var actions=H();
                if(p==current)actions.Children.Add(Chip(L("使用中","Active"),Green).Space(r:7));
                else actions.Children.Add(Btn(L("切换","Switch"),null,()=>ChangeVault(p.Id,items)).Space(r:7));
                actions.Children.Add(Btn(pendingId==p.Id?L("请求中…","Pending…"):L("测速","Test"),"Flash",()=>ConfirmTests([p])));
                actions.Children.Add(Btn(L("复制","Copy"),null,()=>EditProvider(null,Preset.Find(p.PresetId),AccountChecks.Copy(p)),plain:true).Space(l:7));
                actions.Children.Add(Glyph("Edit",()=>EditProvider(p),L("编辑 ","Edit ")+p.Name));
                actions.IsEnabled=request==null;fav.IsEnabled=request==null;
                var row=new DockPanel();row.Children.Add(H(check,fav).Space(r:6));row.Children.Add(Pair(left.Space(r:10),actions));
                list.Children.Add(Rule().Space(t:12,b:12));list.Children.Add(row);
                if(status.Status()!="")list.Children.Add(T(status.Status(),12.5,status.Failure==TestFailure.None?Green:Orange,400,true).Space(l:53,t:6));
            }
            if(list.Children.Count==0)list.Children.Add(T(L("没有匹配的账号","No matching accounts"),13,Soft).Space(t:16));
        }
        var toggle=Seg([L("全部","All"),L("收藏","Favorites")],starsOnly?1:0,i=>{starsOnly=i==1;Draw();},77);
        filter.TextChanged+=(_,_)=>{findAccount=filter.Text;Rows();};
        var choose=Btn(L("全选当前","Select shown"),null,()=>{foreach(var p in Visible())picked.Add(p.Id);Rows();},plain:true);
        var clear=Btn(L("清除选择","Clear"),null,()=>{picked.Clear();Rows();},plain:true);
        choose.IsEnabled=clear.IsEnabled=request==null;
        var box=V(Pair(title,H(choose,clear.Space(l:6),count.Space(l:10,r:12),batch)),
            Pair(holder,H(Glyph("Dismiss",()=>filter.Clear(),L("清空搜索","Clear search")),toggle)).Space(t:12),list);
        if(batchNote!="")box.Children.Add(T(batchNote,13,Blue,500,true).Space(t:12));
        Rows();Put(Card(box,18));
    }
    void ConfirmTests(Provider[] targets){
        if(request!=null||targets.Length==0)return;
        var desc=string.Join("\n\n",targets.Select(p=>p.Name+" · "+p.Model+"\n"+p.Base));
        Confirm(L("确认测速","Confirm tests"),L($"最多 {targets.Length} 次请求，可能产生 API 费用。串行执行，遇到限流停止。",$"Up to {targets.Length} requests. Charges may apply. Sequential tests stop on a rate limit.")+
            "\n\n"+AccountChecks.Prompt+"\n\n"+desc,L("开始测速","Run tests"),()=>_=RunTests(targets));
    }
    async Task RunTests(Provider[] targets){
        HideForm();if(render||request!=null||targets.Any(p=>vault?.Items.Contains(p)!=true))return;
        using var cancel=new CancellationTokenSource();request=cancel;
        var proxy=vm.Current;int done=0,ok=0;
        try{
            var stop=await AccountChecks.Run(targets,async (p,ct)=>{
                pendingId=p.Id;batchNote=L("正在测速 ","Testing ")+(done+1)+"/"+targets.Length+" · "+p.Name;Draw();
                await Metered(p,proxy,AccountChecks.Prompt,ct,true);
            },(p,error,ms)=>{
                done++;if(error==TestFailure.None)ok++;
                UpdateStat(p.Id,Stat(p).Result(error,ms));
            },cancel.Token);
            batchNote=L($"已测 {done}/{targets.Length} · 成功 {ok}",$"Tested {done}/{targets.Length} · {ok} passed")+
                (stop==TestFailure.None?"":" · "+AccountChecks.Explain(stop));
            Publish(8,batchNote,done>ok);
        }finally{pendingId=null;request=null;if(!quitting)Draw();}
    }
}
