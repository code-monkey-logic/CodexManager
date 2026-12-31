using System.Text.Json;
using System.Text.RegularExpressions;
namespace Manager;

public record Preset(string Id,string App,string Name,string Original,string Group,string Family,string Code,string Version,string Aliases,
    int Weight,string Base,string Model,Wire Api,string Auth,string Local,string[] Models,string[] Endpoints,string ModelsUrl,
    Dictionary<string,string> Fields,string AuthType,bool Login,string Site){
    static Preset[] Read(){
        using var stream=typeof(Preset).Assembly.GetManifestResourceStream("Manager.catalog")!;
        return JsonSerializer.Deserialize<Preset[]>(stream)!;
    }
    public static readonly Preset[] All=Read();
    public static Preset? Find(string? id)=>id==null?null:All.FirstOrDefault(x=>x.Id==id);
    public bool Restricted=>Login||Original=="AWS Bedrock (AKSK)";
    public bool Bedrock=>Original=="AWS Bedrock (API Key)";
    public bool Azure=>Original=="Azure OpenAI";
    public string Key=>Code.Length==0?Id:App+"/"+Code;
    public string Label=>English&&Original.Length>0?Original.Replace("千问AI平台","Qwen").Replace("火山 ","Volcengine ").Replace("模力方舟","Moark"):Name;
    public string Display=>Version==""?Label:Plan(Version)+" · "+Label;
    public string Search=>string.Join(" ",Name,Original,Family,Aliases,Version,Display,Base,Site,Model);
    public string Domain=>Uri.TryCreate(Base,UriKind.Absolute,out var uri)?uri.Host:Original;
    public bool Matches(string text)=>text.Split(' ',StringSplitOptions.RemoveEmptyEntries).All(w=>Search.Contains(w,StringComparison.OrdinalIgnoreCase));
    public Preset[] Versions()=>All.Where(x=>x.Key==Key).ToArray();
    public string Url(Provider p,string path,bool models){
        var root=p.Base.TrimEnd('/');
        if(models&&ModelsUrl!=""&&root==Base.TrimEnd('/')&&p.Api==Api&&
            Uri.TryCreate(ModelsUrl,UriKind.Absolute,out var uri)&&uri.Scheme=="https"&&uri.Authority==p.Endpoint().Authority)return ModelsUrl;
        if(Bedrock&&p.Api==Api){
            if(models)throw new NotSupportedException();
            return root+"/model/"+Uri.EscapeDataString(p.Model)+"/invoke";
        }
        if(Azure&&p.Api==Api)return root+"/"+path+"?api-version=2025-04-01-preview";
        if(p.Api==Wire.Gemini&&!Regex.IsMatch(root,@"/v1(beta)?$"))root+="/v1beta";
        else if((p.Api==Wire.Claude||App=="claude"&&p.Api is Wire.Chat or Wire.Responses)&&!root.EndsWith("/v1"))root+="/v1";
        return root+"/"+path;
    }
}
public partial class Shell {
    int source=1;
    string group="全部",search="";
    bool alphabetical;
    void Catalog(){
        string[] apps=["claude","codex","gemini"];
        var records=Preset.All.Where(x=>x.App==apps[source]).ToList();
        var panel=V();
        var head=Pair(V(T(L("预设供应商","Provider presets"),17,Ink,600),T(L($"CC Switch 4.0.61  ·  {records.Count} 条预设，按厂商合并显示",$"CC Switch 4.0.61  ·  {records.Count} presets grouped by provider"),12.5,Soft).Space(t:4)),
            Seg(["Claude","Codex","Gemini"],source,n=>{source=n;group="全部";Draw();},small?72:92));
        panel.Children.Add(head);
        var input=Field(search);
        input.ToolTip=L("搜索供应商、网址、模型或别名","Find a provider, URL, model or alias");
        System.Windows.Automation.AutomationProperties.SetName(input,L("搜索预设","Search presets"));
        var hint=T(L("搜索名称或网址，例如 kimi、智谱、openrouter","Search by name or URL, e.g. Kimi or OpenRouter"),13,Soft).Space(l:11);
        hint.IsHitTestVisible=false;
        var holder=new Grid();holder.Children.Add(input);holder.Children.Add(hint);
        var clear=Glyph("Dismiss",()=>input.Clear(),L("清空搜索","Clear search"));
        panel.Children.Add(Pair(holder,H(clear,Btn(alphabetical?L("原始顺序","Original order"):L("名称 A–Z","Name A–Z"),null,()=>{alphabetical=!alphabetical;Draw();}))).Space(t:16,b:12));
        var body=new Grid();
        body.ColumnDefinitions.Add(new(){Width=new(English&&TypeSettings.Scale>0?146:small?118:138)});
        body.ColumnDefinitions.Add(new());
        var categories=V();var list=V();
        var scroll=new ScrollViewer{Content=list,Height=Math.Clamp(ActualHeight-395,260,470),VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled};
        Grid.SetColumn(scroll,1);body.Children.Add(categories);body.Children.Add(scroll);panel.Children.Add(body);
        void Show(){
            search=input.Text;hint.Visibility=search.Length==0?Visibility.Visible:Visibility.Hidden;
            list.Children.Clear();categories.Children.Clear();scroll.ScrollToTop();
            string[] groups=["账号登录","模型厂商","第三方平台","云服务商","本地"];
            var rows=records.GroupBy(x=>x.Key).Where(r=>r.Any(x=>x.Matches(search))).ToList();
            foreach(string g in new[]{"全部"}.Concat(groups)){
                if(g!="全部"&&!records.Any(p=>p.Group==g))continue;
                int count=rows.Count(r=>g=="全部"||r.First().Group==g);
                bool on=group==g;
                var button=Hit(T(Category(g)+"  "+count,13,on?Blue:Soft,on?600:450),()=>{group=g;Show();},on?Tint:"Transparent",9,37,8,null,Category(g));
                button.HorizontalContentAlignment=HorizontalAlignment.Left;
                categories.Children.Add(button.Space(r:8,b:3));
            }
            foreach(var g in groups.Where(g=>group=="全部"||group==g)){
                var matched=rows.Where(r=>r.First().Group==g).ToList();
                if(matched.Count==0)continue;
                if(alphabetical)matched=matched.OrderBy(r=>English?r.First().Label:r.First().Family,StringComparer.CurrentCultureIgnoreCase).ToList();
                list.Children.Add(T(Category(g),12.5,Soft,500).Space(6,6,0,5));
                foreach(var r in matched){
                    var item=r.First(x=>x.Matches(search));
                    var title=r.Count()>1&&!English?item.Family:item.Label;
                    var line=V(T(title,14,Ink,560),T(item.Login?L("需要账号授权","Sign-in required"):item.Domain,12,Soft).Space(t:2));
                    var badge=r.Count()>1?r.Count()+L(" 个版本"," variants"):item.Restricted?L("仅查看","View only"):item.Api switch{Wire.Gemini=>"Gemini",Wire.Chat=>"Chat",Wire.Claude=>"Messages",_=>"Responses"};
                    var row=Hit(Pair(line,Chip(badge,item.Restricted?Soft:Blue,false)),()=>Choose(item),Back,10,58,11,Line,L("添加 ","Add ")+title);
                    row.HorizontalContentAlignment=HorizontalAlignment.Stretch;
                    list.Children.Add(row.Space(r:6,b:5));
                }
            }
            if(list.Children.Count==0)list.Children.Add(T(L("未找到匹配项，可使用自定义配置。","No matches. Try a custom profile."),14,Soft,400,true).Space(t:18));
        }
        input.TextChanged+=(_,_)=>Show();Show();
        panel.Children.Add(Pair(T(L("仅影响管理器内的 AI 诊断","Only used for AI diagnostics in this app"),12.5,Soft),Btn(L("自定义配置","Custom profile"),"Add",()=>EditProvider())).Space(t:12));
        Put(Card(panel,18));
        Put(Help(L("隐私与费用","Privacy and cost"),L("第三方中转服务由各自运营方提供，请核对域名后再填写密钥。测速与分析可能产生费用。登录与签名类条目不能直接使用普通 API Key。","Check third-party domains before entering keys. Tests and analysis may incur charges. Sign-in and signed requests require more than a regular API key.")));
    }
    void VersionPicker(Preset preset){
        var versions=preset.Versions();
        if(versions.Length<=1)return;
        Form.Children.Add(T(L("选择地区或套餐 · 切换版本将清空未保存的输入","Select a region or plan. Switching clears unsaved input."),12,Soft,400,true).Space(b:5));
        var combo=new ComboBox{ItemsSource=versions.Select(x=>x.Display),SelectedIndex=Array.IndexOf(versions,preset),Height=35,VerticalContentAlignment=VerticalAlignment.Center};
        combo.SelectionChanged+=(_,_)=>{if(combo.SelectedIndex>=0&&request==null)Choose(versions[combo.SelectedIndex]);};
        Form.Children.Add(combo.Space(b:12));
    }
    void Choose(Preset preset){
        if(!preset.Restricted){EditProvider(null,preset);return;}
        Modal(preset.Label);VersionPicker(preset);
        Form.Children.Add(T(preset.Login?L("此预设依赖账号授权或专用路由。管理器不会读取其他应用的登录信息。可返回选择对应平台的 API 预设。","This preset needs account authorization or custom routing. Manager never reads other apps’ sign-ins. Choose an API preset instead."):L("此预设需要 AWS 请求签名。当前支持使用 AWS Bedrock API Key，请在上方切换版本。","AWS signing required. Switch to a Bedrock API key preset above."),14,Soft,400,true));
        Form.Children.Add(Btn(L("返回预设","Back to presets"),null,HideForm).Space(t:18));
    }
}
