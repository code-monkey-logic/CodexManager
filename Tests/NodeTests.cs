using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Text.Json;
using System.Threading.Tasks;
using Manager;
using Microsoft.Data.Sqlite;
using Xunit;

[Collection("Language")]
public class NodeTests {
    [Fact] public void ScanFindsPortableAndPrefersExplicitPath(){
        string dir=Path.Combine(Path.GetTempPath(),"Manager-scan-"+Guid.NewGuid().ToString("N"));
        string Install(string folder){
            string root=Path.Combine(dir,folder);
            Directory.CreateDirectory(Path.Combine(root,"guiConfigs"));
            File.WriteAllText(Path.Combine(root,"guiConfigs","guiNDB.db"),"");
            var exe=Path.Combine(root,"v2rayN.exe");File.WriteAllText(exe,"");return exe;
        }
        var portable=Install("v2rayN-windows-64");var other=Install("custom");
        Assert.Equal(Path.GetDirectoryName(portable),NodeCore.FindRoot("",[],[dir]));
        Assert.Equal(Path.GetDirectoryName(other),NodeCore.FindRoot("missing.exe",[other],[dir]));
        Assert.Equal(Path.GetDirectoryName(portable),NodeCore.FindRoot(portable,[other],[dir]));
        Assert.Throws<DirectoryNotFoundException>(()=>NodeCore.FindRoot("",[],[]));
    }
    [Fact] public void DedicatedRouteIsNotGlobal(){
        var c=new Config();var app=c.Apps[0]=c.Apps[0] with{ProfileId="node:123",NodeName="A"};
        c.Apps.Add(new("other","other","example.exe",""));
        c.Profiles.Add(new("b","B",8000));c.Active="b";
        Assert.True(c.Valid());Assert.Equal(8000,c.Resolve(c.Apps[1]).Port);
        var p=c.Resolve(app);Assert.Equal(17891,p.Port);
        var before=Environment.GetEnvironmentVariable("HTTPS_PROXY");
        var info=Native.LaunchInfo(app,p);
        Assert.Contains("--proxy-server=http://127.0.0.1:17891",info.ArgumentList);
        Assert.Equal(p.Url,info.Environment["HTTPS_PROXY"]);
        Assert.Equal(before,Environment.GetEnvironmentVariable("HTTPS_PROXY"));
        var stats=TrafficMeter.Read(c,new(){{"codex",[3]}},[new(3,false,IPAddress.Loopback,17891),new(3,false,IPAddress.Loopback,8000)]);
        Assert.Equal(new Traffic(1,1,0),stats["codex"]);
        c.Profiles.Add(new("collision","collision",17891));Assert.False(c.Valid());
        c.Profiles.RemoveAt(2);c.Apps[0]=app with{ProfileId="node:bad"};Assert.False(c.Valid());
    }
    [Fact] public void PinnedBuiltinCannotBeRediscovered(){
        var c=new Config{AutoProxy=true};c.Apps[0]=c.Apps[0] with{ProfileId="default"};
        Assert.False(ProxyDiscovery.Automatic(c,c.Selected()));
    }
    [Fact] public async Task LocalCoreSmoke(){
        var root=Path.Combine(Path.GetTempPath(),"Manager-Xray-"+Guid.NewGuid().ToString("N"));
        using var upstream=new System.Net.Sockets.TcpListener(IPAddress.Loopback,0);
        upstream.Start();
        Directory.CreateDirectory(Path.Combine(root,"guiConfigs"));
        using(var db=new SqliteConnection("Pooling=False;Data Source="+Path.Combine(root,"guiConfigs","guiNDB.db"))){
            db.Open();using var cmd=db.CreateCommand();
            cmd.CommandText="""
                CREATE TABLE ProfileItem(IndexId, Remarks, ConfigType,Network,StreamSecurity,Finalmask,HeaderType,Address,Port,Password,Sni,Fingerprint,PublicKey,ShortId,SpiderX,Mldsa65Verify,ProtoExtra);
                INSERT INTO ProfileItem VALUES('123','demo',5,'raw','reality','','','127.0.0.1',$port,'12345678-1111-4111-8111-111111111111','example.org','chrome','AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAE','1234','','','{"Flow":"xtls-rprx-vision","VlessEncryption":"none"}');
                """;
            cmd.Parameters.AddWithValue("$port",((IPEndPoint)upstream.LocalEndpoint).Port);cmd.ExecuteNonQuery();
        }
        var n=Assert.Single(NodeCore.List(root));
        Assert.Throws<InvalidDataException>(()=>NodeCore.ConfigText(root,"node:456",17891));
        var text=NodeCore.ConfigText(root,n.Id,17891);
        using var doc=JsonDocument.Parse(text);
        Assert.Equal("127.0.0.1",doc.RootElement.GetProperty("inbounds")[0].GetProperty("listen").GetString());
        Assert.Single(doc.RootElement.GetProperty("outbounds").EnumerateArray());
        if(Environment.GetEnvironmentVariable("CM_TEST_XRAY") is string binary){
            Directory.CreateDirectory(Path.GetDirectoryName(NodeCore.Binary(root))!);
            File.Copy(binary,NodeCore.Binary(root));
            using(var db=new SqliteConnection("Pooling=False;Data Source="+Path.Combine(root,"guiConfigs","guiNDB.db"))){
                db.Open();using var cmd=db.CreateCommand();
                cmd.CommandText="INSERT INTO ProfileItem SELECT '124','second',ConfigType,Network,StreamSecurity,Finalmask,HeaderType,Address,Port,Password,Sni,Fingerprint,PublicKey,ShortId,SpiderX,Mldsa65Verify,ProtoExtra FROM ProfileItem WHERE IndexId='123'";
                cmd.ExecuteNonQuery();
            }
            using(var core=new NodeCore()){
                await core.Start(root,n.Id);Assert.True(core.Owns(n.Id));Assert.False(core.Owns("node:999"));
                Assert.DoesNotContain(ProxyDiscovery.Running(10808),x=>x.Port==17891);
                using var other=new NodeCore();await Assert.ThrowsAsync<IOException>(()=>other.Start(root,n.Id));
                using(var second=new NodeCore(17892)){
                    await second.Start(root,"node:124");
                    Assert.True(second.Owns("node:124"));Assert.True(core.Owns(n.Id));
                    Assert.DoesNotContain(ProxyDiscovery.Running(10808),x=>x.Port is 17891 or 17892);
                    Assert.False(second.Owns(n.Id));
                }
                Assert.False(Native.Listening(17892));Assert.True(core.Owns(n.Id));
                using var client=new System.Net.Sockets.TcpClient();await client.ConnectAsync(IPAddress.Loopback,17891);
                await client.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes("CONNECT example.invalid:443 HTTP/1.1\r\nHost: example.invalid:443\r\n\r\n"));
                using var accepted=await upstream.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(4));
                var hello=new byte[1];Assert.Equal(1,await accepted.GetStream().ReadAsync(hello.AsMemory()).AsTask().WaitAsync(TimeSpan.FromSeconds(4)));
                Assert.Equal(22,hello[0]);
            }
            Assert.False(Native.Listening(17891));
        }
    }
}
