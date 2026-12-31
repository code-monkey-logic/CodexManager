using System.Text.Json;
using System.Globalization;
namespace Manager;

public record Tokens(long Input,long Output){
    public static Tokens? Parse(Wire api,JsonElement root){
        if(root.ValueKind!=JsonValueKind.Object||!root.TryGetProperty(api==Wire.Gemini?"usageMetadata":"usage",out var u)||u.ValueKind!=JsonValueKind.Object)return null;
        long? Read(string key)=>u.TryGetProperty(key,out var n)&&n.ValueKind==JsonValueKind.Number&&n.TryGetInt64(out var x)&&x is >=0 and <=1000000000?x:null;
        long? input=Read("input_tokens")??Read("prompt_tokens"),output=Read("output_tokens")??Read("completion_tokens");
        if(api==Wire.Gemini){
            input=Read("promptTokenCount");output=Read("candidatesTokenCount")+(Read("thoughtsTokenCount")??0);
        }else if(api==Wire.Claude)input+=(Read("cache_creation_input_tokens")??0)+(Read("cache_read_input_tokens")??0);
        return input.HasValue&&output.HasValue?new(input.Value,output.Value):null;
    }
}
internal record Price(decimal Input,decimal Output){
    internal decimal Cost(Tokens t)=>(t.Input*Input+t.Output*Output)/1000000m;
    internal static bool Parse(string s,out decimal n)=>decimal.TryParse(s.Trim(),NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out n)&&n is >=0 and <=1000000;
}
internal record UsageRow(string Id,string Model,long Calls,long Tests,long Missing,Tokens Total,Price? Rate);
public partial class Store {
    void InitUsage(){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="""
        CREATE TABLE IF NOT EXISTS ai_usage(ts INTEGER,account TEXT,model TEXT,test INTEGER,received INTEGER,generated INTEGER);
        CREATE INDEX IF NOT EXISTS usage_time ON ai_usage(ts);
        CREATE TABLE IF NOT EXISTS ai_price(account TEXT,model TEXT,price_in TEXT,price_out TEXT,PRIMARY KEY(account,model));
        """;
        q.ExecuteNonQuery();
    }
    internal void Track(Provider p,bool test,Tokens? tokens){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText="INSERT INTO ai_usage VALUES(unixepoch(),$a,$m,$t,$i,$o)";
        q.Parameters.AddWithValue("$a",p.Id);q.Parameters.AddWithValue("$m",p.Model);
        q.Parameters.AddWithValue("$t",test);q.Parameters.AddWithValue("$i",(object?)tokens?.Input??DBNull.Value);
        q.Parameters.AddWithValue("$o",(object?)tokens?.Output??DBNull.Value);q.ExecuteNonQuery();
    }
    internal void SetPrice(string account,string model,Price? price){
        using var db=Open();using var q=db.CreateCommand();
        q.CommandText=price==null?"DELETE FROM ai_price WHERE account=$a AND model=$m":"INSERT OR REPLACE INTO ai_price VALUES($a,$m,$i,$o)";
        q.Parameters.AddWithValue("$a",account);q.Parameters.AddWithValue("$m",model);
        if(price!=null){
            q.Parameters.AddWithValue("$i",price.Input.ToString(CultureInfo.InvariantCulture));
            q.Parameters.AddWithValue("$o",price.Output.ToString(CultureInfo.InvariantCulture));
        }
        q.ExecuteNonQuery();
    }
    internal List<UsageRow> Usage(DateTimeOffset since,IEnumerable<Provider> active){
        using var db=Open();using var q=db.CreateCommand();
        var prices=new Dictionary<(string,string),Price>();
        q.CommandText="SELECT account,model,price_in,price_out FROM ai_price";
        using(var r=q.ExecuteReader())while(r.Read())
            if(Price.Parse(r.GetString(2),out var a)&&Price.Parse(r.GetString(3),out var b))prices[(r.GetString(0),r.GetString(1))]=new(a,b);
        var result=new List<UsageRow>();
        q.CommandText="SELECT account,model,count(*),sum(test),count(*)-count(received),coalesce(sum(received),0),coalesce(sum(generated),0) FROM ai_usage WHERE ts>=$s GROUP BY account,model ORDER BY max(ts) DESC";
        q.Parameters.AddWithValue("$s",since.ToUnixTimeSeconds());
        using(var r=q.ExecuteReader())while(r.Read()){
            var id=r.GetString(0);var model=r.GetString(1);
            result.Add(new(id,model,r.GetInt64(2),r.GetInt64(3),r.GetInt64(4),new(r.GetInt64(5),r.GetInt64(6)),prices.GetValueOrDefault((id,model))));
        }
        foreach(var p in active)if(!result.Any(x=>x.Id==p.Id&&x.Model==p.Model))result.Add(new(p.Id,p.Model,0,0,0,new(0,0),prices.GetValueOrDefault((p.Id,p.Model))));
        return result;
    }
}
public partial class Shell {
    int usagePeriod=1;
    async Task<string> Metered(Provider p,Profile proxy,string prompt,CancellationToken ct,bool test){
        Tokens? used=null;
        try{return await Ai.Send(p,proxy,prompt,ct,usage:t=>used=t);}
        finally{
            try{store!.Track(p,test,used);}
            catch{Say(L("本次用量未能保存","Could not save usage"));}
        }
    }
    void UsageDialog(){
        if(!LoadVault())return;
        Modal(L("用量与费用","Usage and cost"));
        Form.Children.Add(Seg([L("今天","Today"),L("近 7 天","7 days"),L("近 30 天","30 days"),L("全部","All")],usagePeriod,i=>{usagePeriod=i;UsageDialog();},97));
        var since=usagePeriod==3?DateTimeOffset.UnixEpoch:new DateTimeOffset(DateTime.Today.AddDays(usagePeriod==0?0:usagePeriod==1?-6:-29));
        List<UsageRow> rows=render?[new("demo1","model-a",8,2,1,new(25000,4000),new(1,4))]:store!.Usage(since,vault!.Items);
        long missing=rows.Sum(x=>x.Missing),unknownPrice=rows.Where(x=>x.Rate==null).Sum(x=>x.Calls-x.Missing);
        var total=rows.Sum(x=>x.Rate?.Cost(x.Total)??0);
        string amount=rows.Any(x=>x.Calls>x.Missing&&x.Rate!=null)?"$"+total.ToString("0.00######"):"—";
        var title=Pair(T(L("已计价部分 · USD","Priced usage · USD"),14,Soft),T(amount,20,Blue,650));
        Form.Children.Add(Box(V(title,T(L($"输入 {rows.Sum(x=>x.Total.Input):N0}  ·  输出 {rows.Sum(x=>x.Total.Output):N0} Token",$"Input {rows.Sum(x=>x.Total.Input):N0}  ·  Output {rows.Sum(x=>x.Total.Output):N0} tokens"),14,Ink,550).Space(t:7),
            T(L($"{rows.Sum(x=>x.Calls)} 次请求 · 用量未知 {missing} 次 · 未定价 {unknownPrice} 次",$"{rows.Sum(x=>x.Calls)} requests · No usage {missing} · Unpriced {unknownPrice}"),12,Soft,400,true).Space(t:6)),Tint,16,14).Space(t:14));
        Form.Children.Add(T(L("仅统计本管理器的 AI 分析与账号测速。按当前输入、输出单价重算所选时段，缓存等按普通单价估算，以服务商账单为准。","Manager analysis and account tests only. Current rates apply to the entire period, including cache at standard rates. Estimates may differ from invoices."),12.5,Soft,400,true).Space(t:10,b:10));
        if(rows.Count==0)Form.Children.Add(T(L("添加 AI 账号后即可设置单价。","Add an AI profile to set rates."),14,Ink));
        foreach(var row in rows){
            var name=vault!.Items.FirstOrDefault(p=>p.Id==row.Id)?.Name??L("历史账号","Former profile");
            var price=row.Rate==null||row.Calls==row.Missing?"—":"$"+row.Rate.Cost(row.Total).ToString("0.00######");
            var head=Pair(T(name+" · "+row.Model,14,Ink,600,true),Btn(L("设置单价","Rates"),null,()=>EditRate(row),plain:true));
            Form.Children.Add(Rule());Form.Children.Add(head);
            Form.Children.Add(T(L($"分析 {row.Calls-row.Tests} · 测速 {row.Tests} · 未知 {row.Missing}",$"Analysis {row.Calls-row.Tests} · Tests {row.Tests} · Unknown {row.Missing}"),12.5,Soft));
            Form.Children.Add(Pair(T($"↑ {row.Total.Input:N0}    ↓ {row.Total.Output:N0}",14,Ink),T(price,14,Blue,600)).Space(t:6,b:10));
        }
    }
    void EditRate(UsageRow row){
        Modal(L("设置单价","Set rates"));
        Form.Children.Add(T(row.Model+L(" · 每百万 Token（美元）"," · USD per million tokens"),14,Ink,550,true));
        var input=Field(row.Rate?.Input.ToString(CultureInfo.InvariantCulture)??"");
        var output=Field(row.Rate?.Output.ToString(CultureInfo.InvariantCulture)??"");
        Form.Children.Add(Label(L("输入","Input")));Form.Children.Add(input);
        Form.Children.Add(Label(L("输出","Output")));Form.Children.Add(output);
        void Apply(Price? price){
            if(render)return;
            try{store!.SetPrice(row.Id,row.Model,price);UsageDialog();}catch{Say(L("单价未保存","Could not save rates"));}
        }
        Footer(L("保存","Save"),()=>{
            if(!Price.Parse(input.Text,out var a)||!Price.Parse(output.Text,out var b)){Say(L("请输入非负单价，使用小数点","Enter non-negative rates using a decimal point"));return;}
            Apply(new(a,b));
        },Btn(L("清除单价","Clear rates"),null,()=>Apply(null),plain:true));
    }
}
