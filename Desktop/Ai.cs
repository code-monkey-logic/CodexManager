using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Manager;

public enum Wire { Chat, Responses, Claude, Gemini, Azure }
public record Provider(string Id,string Name,string Base,Wire Api,string Model,string Token,bool Proxy,string? PresetId=null){
    public override string ToString()=>Name;
    public Uri Endpoint(){
        if(!Uri.TryCreate(Base,UriKind.Absolute,out var url)||url.UserInfo!=""||url.Query!=""||url.Fragment!=""||
            url.Host.Contains("your-resource",StringComparison.OrdinalIgnoreCase)||Base.Contains('\\')||Base.Any(char.IsControl)||
            (url.Scheme!="https"&&!(url.Scheme=="http"&&url.IsLoopback)))
            throw new ArgumentException(L("请填写 HTTPS 基础地址，本机支持 HTTP。请勿包含密钥或查询参数。","Enter an HTTPS base URL without keys or query parameters. Local services may use HTTP."));
        return url;
    }
    [System.Text.Json.Serialization.JsonIgnore]
    public string WireModel=>Model.EndsWith("[1m]",StringComparison.OrdinalIgnoreCase)?Model[..^4]:Model;
    public void Validate(){
        var uri=Endpoint();
        var preset=Preset.Find(PresetId);
        if(preset?.Restricted==true)throw new ArgumentException(L("该条目需要单独授权","Separate authorization required"));
        if(Base.Contains("${")||Base.Contains("YOUR_RESOURCE_NAME")||Base.Contains("YOUR_ACCOUNT_ID"))
            throw new ArgumentException(L("请先填写资源或账户信息","Enter your resource or account details first"));
        if(preset?.Bedrock==true&&Api!=Wire.Claude)throw new ArgumentException(L("请选择 Anthropic Messages","Choose Anthropic Messages"));
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>50)throw new ArgumentException(L("请输入 1–50 字的配置名称","Enter a name with 1–50 characters"));
        if(!Regex.IsMatch(WireModel,@"\A[A-Za-z0-9_][A-Za-z0-9_:/.\-@+]{0,180}\z")||Model.Contains(".."))throw new ArgumentException(L("请填写服务商提供的模型 ID 或部署名","Enter a model ID or deployment name from your provider"));
        if((!uri.IsLoopback&&Token.Length==0)||Token.Any(c=>c<33||c>126))throw new ArgumentException(L("请填写有效的 API Key","Enter a valid API key"));
    }
}
public record Vault(string? Active,List<Provider> Items){
    [System.Text.Json.Serialization.JsonIgnore]
    public Provider? Current=>Items.Find(p=>p.Id==Active);
    public static Vault Load(string path){
        if(!File.Exists(path))return new(null,[]);
        var data=ProtectedData.Unprotect(File.ReadAllBytes(path),null,DataProtectionScope.CurrentUser);
        try{return JsonSerializer.Deserialize<Vault>(data)??throw new InvalidDataException();}
        finally{CryptographicOperations.ZeroMemory(data);}
    }
    public void Write(string path){
        byte[] raw=JsonSerializer.SerializeToUtf8Bytes(this);
        try{
            File.WriteAllBytes(path+".tmp",ProtectedData.Protect(raw,null,DataProtectionScope.CurrentUser));
            File.Move(path+".tmp",path,true);
        }finally{CryptographicOperations.ZeroMemory(raw);}
    }
}
public static class Ai {
    public static HttpRequestMessage Request(Provider p,string prompt,bool models=false){
        p.Validate();
        var path=models?"models":p.Api switch {
            Wire.Responses=>"responses",Wire.Claude=>"messages",
            Wire.Gemini=>"models/"+Uri.EscapeDataString(p.WireModel.StartsWith("models/")?p.WireModel[7..]:p.WireModel)+":generateContent",_=>"chat/completions"};
        var preset=Preset.Find(p.PresetId);
        var url=preset?.Url(p,path,models)??p.Base.TrimEnd('/')+"/"+path;
        var req=new HttpRequestMessage(models?HttpMethod.Get:HttpMethod.Post,url);
        bool bedrock=preset?.Bedrock==true;
        if(p.Api==Wire.Claude&&!bedrock)req.Headers.Add("anthropic-version","2023-06-01");
        if(p.Token.Length>0)switch(p.Api){
            case Wire.Claude when bedrock||preset is {Api:Wire.Claude,Auth:"ANTHROPIC_AUTH_TOKEN"}:req.Headers.Authorization=new("Bearer",p.Token);break;
            case Wire.Claude:req.Headers.Add("x-api-key",p.Token);break;
            case Wire.Responses when preset?.Azure==true:req.Headers.Add("api-key",p.Token);break;
            case Wire.Gemini:req.Headers.Add("x-goog-api-key",p.Token);break;
            case Wire.Azure:req.Headers.Add("api-key",p.Token);break;
            default:req.Headers.Authorization=new("Bearer",p.Token);break;
        }
        var messages=new[]{new{role="user",content=prompt}};
        if(!models)req.Content=JsonContent.Create<object>(p.Api switch {
            Wire.Responses=>new{model=p.WireModel,input=prompt,store=false},
            Wire.Claude when bedrock=>new{anthropic_version="bedrock-2023-05-31",messages,max_tokens=1400},
            Wire.Claude=>new{model=p.WireModel,messages,max_tokens=1400},
            Wire.Gemini=>new{contents=new[]{new{parts=new[]{new{text=prompt}}}}},
            _=>new{model=p.WireModel,messages}
        });
        return req;
    }
    public static string Reply(Wire api,JsonElement root){
        static string Join(IEnumerable<JsonElement> parts)=>string.Join("\n",parts.Where(p=>p.TryGetProperty("text",out _)).Select(p=>p.GetProperty("text").GetString()));
        var result=api switch{
            Wire.Responses=>Join(root.GetProperty("output").EnumerateArray().Where(e=>e.TryGetProperty("content",out _)).SelectMany(e=>e.GetProperty("content").EnumerateArray())),
            Wire.Claude=>Join(root.GetProperty("content").EnumerateArray()),
            Wire.Gemini=>Join(root.GetProperty("candidates")[0].GetProperty("content").GetProperty("parts").EnumerateArray()),
            _=>root.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString()
        };
        if(string.IsNullOrWhiteSpace(result))throw new InvalidDataException();
        return result[..Math.Min(result.Length,8000)].Trim();
    }
    public static async Task<string> Send(Provider p,Profile proxy,string prompt,CancellationToken ct,bool models=false,Action<Tokens?>? usage=null){
        bool use=p.Proxy&&!p.Endpoint().IsLoopback;
        using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=use,
            Proxy=use?new WebProxy(proxy.Url):null,ConnectTimeout=TimeSpan.FromSeconds(12)})
            {Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=2_000_000};
        using var req=Request(p,prompt,models);
        using var res=await client.SendAsync(req,ct);
        res.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
        if(!models){
            usage?.Invoke(Tokens.Parse(p.Api,doc.RootElement));
            var response=Reply(p.Api,doc.RootElement);
            return p.Token.Length==0?response:response.Replace(p.Token,L("[已隐藏]","[hidden]"));
        }
        bool google=p.Api==Wire.Gemini;
        var names=doc.RootElement.GetProperty(google?"models":"data").EnumerateArray()
            .Select(e=>e.GetProperty(google?"name":"id").GetString()).Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct().Order().Take(1500);
        return string.Join("\n",names);
    }
    public static string Error(Exception e)=>AccountChecks.Explain(AccountChecks.Classify(e));
}
