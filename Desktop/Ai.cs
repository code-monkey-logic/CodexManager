using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
namespace Manager;

public enum Wire { Chat, Responses, Claude, Gemini, Azure }
public record Preset(string Name,string Base,Wire Api=Wire.Chat){
    public static readonly Preset[] All=[
        new("OpenAI","https://api.openai.com/v1",Wire.Responses),
        new("Anthropic · Claude","https://api.anthropic.com/v1",Wire.Claude),
        new("Google · Gemini","https://generativelanguage.googleapis.com/v1beta",Wire.Gemini),
        new("DeepSeek","https://api.deepseek.com/v1"),
        new("通义千问 · 北京","https://dashscope.aliyuncs.com/compatible-mode/v1"),
        new("Qwen · 新加坡","https://dashscope-intl.aliyuncs.com/compatible-mode/v1"),
        new("Kimi · 国内","https://api.moonshot.cn/v1"),
        new("Kimi · 海外","https://api.moonshot.ai/v1"),
        new("智谱 GLM","https://open.bigmodel.cn/api/paas/v4"),
        new("Z.ai","https://api.z.ai/api/paas/v4"),
        new("豆包 · 火山方舟","https://ark.cn-beijing.volces.com/api/v3"),
        new("腾讯混元","https://api.hunyuan.cloud.tencent.com/v1"),
        new("百度千帆","https://qianfan.baidubce.com/v2"),
        new("MiniMax · 国内","https://api.minimaxi.com/v1"),
        new("MiniMax · 海外","https://api.minimax.io/v1"),
        new("硅基流动","https://api.siliconflow.cn/v1"),
        new("OpenRouter","https://openrouter.ai/api/v1"),
        new("xAI · Grok","https://api.x.ai/v1",Wire.Responses),
        new("Mistral","https://api.mistral.ai/v1"),
        new("Groq","https://api.groq.com/openai/v1"),
        new("Together AI","https://api.together.ai/v1"),
        new("Azure OpenAI","https://YOUR-RESOURCE.openai.azure.com/openai/v1",Wire.Azure),
        new("Ollama","http://127.0.0.1:11434/v1"),
        new("LM Studio","http://127.0.0.1:1234/v1"),
        new("自定义","")
    ];
}
public record Provider(string Id,string Name,string Base,Wire Api,string Model,string Token,bool Proxy){
    public override string ToString()=>Name;
    public Uri Endpoint(){
        if(!Uri.TryCreate(Base,UriKind.Absolute,out var url)||url.UserInfo!=""||url.Query!=""||url.Fragment!=""||
            url.Host.Contains("your-resource",StringComparison.OrdinalIgnoreCase)||Base.Contains('\\')||Base.Any(char.IsControl)||
            (url.Scheme!="https"&&!(url.Scheme=="http"&&url.IsLoopback)))
            throw new ArgumentException("请填写 HTTPS 基础地址，本机支持 HTTP。请勿包含密钥或查询参数。");
        return url;
    }
    public void Validate(){
        var uri=Endpoint();
        if(string.IsNullOrWhiteSpace(Name)||Name.Length>50)throw new ArgumentException("请输入 1–50 字的配置名称");
        if(!Regex.IsMatch(Model,@"\A[A-Za-z0-9_][A-Za-z0-9_:/.\-@+]{0,180}\z")||Model.Contains(".."))throw new ArgumentException("请填写服务商提供的模型 ID 或部署名");
        if((!uri.IsLoopback&&Token.Length==0)||Token.Any(c=>c<33||c>126))throw new ArgumentException("请填写有效的 API Key");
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
            Wire.Gemini=>"models/"+Uri.EscapeDataString(p.Model.StartsWith("models/")?p.Model[7..]:p.Model)+":generateContent",_=>"chat/completions"};
        var req=new HttpRequestMessage(models?HttpMethod.Get:HttpMethod.Post,p.Base.TrimEnd('/')+"/"+path);
        if(p.Api==Wire.Claude)req.Headers.Add("anthropic-version","2023-06-01");
        if(p.Token.Length>0)switch(p.Api){
            case Wire.Claude:req.Headers.Add("x-api-key",p.Token);break;
            case Wire.Gemini:req.Headers.Add("x-goog-api-key",p.Token);break;
            case Wire.Azure:req.Headers.Add("api-key",p.Token);break;
            default:req.Headers.Authorization=new("Bearer",p.Token);break;
        }
        var messages=new[]{new{role="user",content=prompt}};
        if(!models)req.Content=JsonContent.Create<object>(p.Api switch {
            Wire.Responses=>new{model=p.Model,input=prompt,store=false},
            Wire.Claude=>new{model=p.Model,messages,max_tokens=1400},
            Wire.Gemini=>new{contents=new[]{new{parts=new[]{new{text=prompt}}}}},
            _=>new{model=p.Model,messages}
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
    public static async Task<string> Send(Provider p,Profile proxy,string prompt,CancellationToken ct,bool models=false){
        bool use=p.Proxy&&!p.Endpoint().IsLoopback;
        using var client=new HttpClient(new SocketsHttpHandler{AllowAutoRedirect=false,UseCookies=false,UseProxy=use,
            Proxy=use?new WebProxy(proxy.Url):null,ConnectTimeout=TimeSpan.FromSeconds(12)})
            {Timeout=TimeSpan.FromSeconds(90),MaxResponseContentBufferSize=2_000_000};
        using var req=Request(p,prompt,models);
        using var res=await client.SendAsync(req,ct);
        res.EnsureSuccessStatusCode();
        using var doc=JsonDocument.Parse(await res.Content.ReadAsByteArrayAsync(ct));
        if(!models){
            var response=Reply(p.Api,doc.RootElement);
            return p.Token.Length==0?response:response.Replace(p.Token,"[已隐藏]");
        }
        bool google=p.Api==Wire.Gemini;
        var names=doc.RootElement.GetProperty(google?"models":"data").EnumerateArray()
            .Select(e=>e.GetProperty(google?"name":"id").GetString()).Where(n=>!string.IsNullOrWhiteSpace(n)).Distinct().Order().Take(1500);
        return string.Join("\n",names);
    }
    public static string Error(Exception e)=>e switch{
        OperationCanceledException=>"请求取消或超时",
        HttpRequestException {StatusCode:HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden}=>"请检查密钥、区域和模型权限",
        HttpRequestException {StatusCode:HttpStatusCode.TooManyRequests}=>"请求限流或额度不足",
        HttpRequestException {StatusCode:not null} h=>"HTTP "+(int)h.StatusCode.Value+" · 请核对协议、地址及模型",
        HttpRequestException=>"无法连接，请检查网络或代理",
        _=>"响应格式不匹配，请核对接口协议"
    };
}
