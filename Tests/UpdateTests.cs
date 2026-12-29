using System;
using System.IO;
using Manager;
using Xunit;

public class UpdateTests {
    static string Manifest(string tag="v2.1.0",string host="github.com",string digest="sha256:")=>
        System.Text.Json.JsonSerializer.Serialize(new{
            tag_name=tag,draft=false,prerelease=false,
            assets=new[]{new{browser_download_url=$"https://{host}/code-monkey-logic/CodexManager/releases/download/{tag}/CodexManager.exe",size=123,digest=digest+new string('a',64)}}
        });
    [Fact]public void Upgrade()=>Assert.Equal(new Version(2,1,0),Updates.Parse(Manifest(),new(2,0,0))!.Version);
    [Fact]public void Same()=>Assert.Null(Updates.Parse(Manifest(),new(2,1,0)));
    [Fact]public void Older()=>Assert.Null(Updates.Parse(Manifest(),new(2,2,0)));
    [Fact]public void WrongHost()=>Assert.Throws<InvalidDataException>(()=>Updates.Parse(Manifest(host:"invalid.example"),new(2,0,0)));
    [Fact]public void WrongDigest()=>Assert.Throws<InvalidDataException>(()=>Updates.Parse(Manifest(digest:""),new(2,0,0)));
    [Fact]public void InvalidTag()=>Assert.Throws<InvalidDataException>(()=>Updates.Parse(Manifest(tag:"latest"),new(2,0,0)));
}
