using Xunit;
using Manager;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

public class HealthTests {
    static Provider Account(Wire api)=>new("one","Service","https://example.test/v1",api,"test-model","sample-only-credential",false);
    [Fact]public void Presets(){
        Assert.Equal(25,Preset.All.Select(p=>p.Name).Distinct().Count());
        foreach(var item in Preset.All.Where(p=>p.Base!=""))
            (Account(item.Api) with{Base=item.Base.Replace("YOUR-RESOURCE","example")}).Validate();
    }
    [Theory]
    [InlineData("http://example.com/v1")]
    [InlineData("https://a:b@example.com/v1")]
    [InlineData("https://example.com/v1?key=123")]
    [InlineData("https://example.com/v1#key")]
    [InlineData("file:///users/test")]
    public void RejectUnsafeEndpoint(string url)=>Assert.Throws<ArgumentException>(()=>(Account(Wire.Chat) with{Base=url}).Validate());
    [Fact]public void EncryptedAccounts(){
        string file=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString());
        var a=Account(Wire.Chat);var b=a with{Id="two",Name="second",Token="separate-secret"};
        try{
            new Vault(b.Id,[a,b]).Write(file);
            var data=Encoding.UTF8.GetString(File.ReadAllBytes(file));
            Assert.DoesNotContain(a.Token,data);Assert.DoesNotContain(b.Token,data);
            var v=Vault.Load(file);Assert.Equal(b,v.Current);
            new Vault(a.Id,v.Items).Write(file);
            Assert.Equal(a,Vault.Load(file).Current);
            new Vault(null,[a]).Write(file);
            Assert.Null(Vault.Load(file).Current);Assert.Single(Vault.Load(file).Items);
        }finally{File.Delete(file);}
    }
    [Theory]
    [InlineData(Wire.Chat,"/chat/completions","Authorization","messages")]
    [InlineData(Wire.Azure,"/chat/completions","api-key","messages")]
    [InlineData(Wire.Responses,"/responses","Authorization","input")]
    [InlineData(Wire.Claude,"/messages","x-api-key","messages")]
    [InlineData(Wire.Gemini,"/models/test-model:generateContent","x-goog-api-key","contents")]
    public async Task WireFormat(Wire api,string path,string header,string field){
        var p=Account(api);
        using var req=Ai.Request(p,"hello");
        Assert.EndsWith(path,req.RequestUri!.AbsolutePath);
        Assert.DoesNotContain(p.Token,req.RequestUri.ToString());
        Assert.Contains(p.Token,req.Headers.GetValues(header).Single());
        var body=await req.Content!.ReadAsStringAsync();
        Assert.Contains(field,body);Assert.Contains("hello",body);Assert.DoesNotContain(p.Token,body);
        using var list=Ai.Request(p,"",true);
        Assert.EndsWith("/models",list.RequestUri!.AbsolutePath);Assert.Null(list.Content);
    }
    [Theory]
    [InlineData(Wire.Chat,"""{"choices":[{"message":{"content":"ok"}}]}""")]
    [InlineData(Wire.Azure,"""{"choices":[{"message":{"content":"ok"}}]}""")]
    [InlineData(Wire.Claude,"""{"content":[{"text":"ok"}]}""")]
    [InlineData(Wire.Gemini,"""{"candidates":[{"content":{"parts":[{"text":"ok"}]}}]}""")]
    [InlineData(Wire.Responses,"""{"output":[{"type":"reasoning"},{"content":[{"text":"ok"}]}]}""")]
    public async Task LocalOnly(Wire api,string json){
        using var listener=new TcpListener(IPAddress.Loopback,0);
        listener.Start();
        using var ct=new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var p=Account(api) with{Base="http://127.0.0.1:"+((IPEndPoint)listener.LocalEndpoint).Port,Proxy=true};
        var result=Ai.Send(p,new Profile("none","unused",1),"hello",ct.Token);
        using var socket=await listener.AcceptTcpClientAsync(ct.Token);
        using var stream=socket.GetStream();
        using var reader=new StreamReader(stream);
        int length=0;bool chunked=false;
        while(await reader.ReadLineAsync(ct.Token) is string line&&line!=""){
            if(line.StartsWith("Content-Length:",StringComparison.OrdinalIgnoreCase))length=int.Parse(line.Split(':')[1]);
            if(line.Contains("chunked"))chunked=true;
        }
        if(chunked){
            while((length=Convert.ToInt32(await reader.ReadLineAsync(ct.Token),16))>0){
                await reader.ReadBlockAsync(new char[length],ct.Token);await reader.ReadLineAsync(ct.Token);
            }
            await reader.ReadLineAsync(ct.Token);
        }else await reader.ReadBlockAsync(new char[length],ct.Token);
        await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Length: {json.Length}\r\nConnection: close\r\n\r\n{json}"),ct.Token);
        Assert.Equal("ok",await result);
    }
    [Theory]
    [InlineData(429,false,"限流")]
    [InlineData(502,false,"网关")]
    [InlineData(403,false,"拒绝")]
    [InlineData(null,true,"超时")]
    public void Evidence(int? code,bool timeout,string hint){
        var r=new Report(new State(Listening:true),true,true,null,code,timeout,0);
        Assert.Contains(hint,r.Finding());
        Assert.DoesNotContain("127.0.0.1",r.Prompt());
        Assert.DoesNotContain(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),r.Prompt());
    }
    [Theory]
    [InlineData("HTTP 429 · 限流",true)]
    [InlineData("HTTP 503 · 上游错误",true)]
    [InlineData("HTTP 405 · 接口可达",false)]
    [InlineData("请求超时",false)]
    public void PauseAutomaticRequests(string note,bool pause)=>Assert.Equal(pause,RecoveryPolicy.BackOff(note));
    [Fact]public void Throttle(){
        var t=DateTime.Now;
        Assert.False(RecoveryPolicy.Due(false,10,t,t.AddHours(-1)));
        Assert.False(RecoveryPolicy.Due(true,1,t,t.AddHours(-1)));
        Assert.False(RecoveryPolicy.Due(true,3,t,t.AddMinutes(-4)));
        Assert.True(RecoveryPolicy.Due(true,2,t,t.AddMinutes(-5)));
        var c=new Config{AutoProxy=false};var p=c.Selected();var next=p with{Port=7890};
        Assert.False(RecoveryPolicy.CanReplace(c,p,next));
        c.AutoProxy=true;Assert.True(RecoveryPolicy.CanReplace(c,p,next));
        c.Profiles.Add(next with{Id="custom"});Assert.False(RecoveryPolicy.CanReplace(c,p,next));
    }
}
