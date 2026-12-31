namespace Manager;
public partial class Shell {
    Vault? vault;
    string VaultPath=>store!.PathName("providers.dat");
    bool LoadVault(){
        if(vault!=null)return true;
        if(!render)try{stats=store!.LoadStats();}catch{Say(L("无法读取测速记录","Cannot read test history"));}
        try{vault=render?new Vault(null,[]):Vault.Load(VaultPath);return true;}
        catch{Say(L("无法读取加密配置，请确认使用原 Windows 账户。文件未覆盖。","Cannot decrypt profiles. Use the original Windows account. File unchanged."));return false;}
    }
    CancellationTokenSource? request;
    string? pendingId;
    string? advice;
    string? advisedBy;
    bool ChangeVault(string? active,List<Provider> items){
        if(render||request!=null){Say(L("请先等待请求结束或取消","Wait for the request or cancel it"));return false;}
        try{
            var next=new Vault(active,items);
            next.Write(VaultPath);vault=next;
            advice=null;recommendation=null;HideForm();Draw();return true;
        }catch{Say(L("无法保存加密配置","Cannot save encrypted profiles"));return false;}
    }
    void Providers(){
        if(!LoadVault()){Put(Help(L("服务配置无法解密","Cannot decrypt profiles"),L("请使用创建配置的 Windows 账户。","Use the Windows account that created them.")));return;}
        var current=vault!.Current;
        var actions=H();
        actions.Children.Add(Btn(L("用量与费用","Usage and cost"),null,UsageDialog).Space(r:8));
        if(request!=null)actions.Children.Add(Btn(L("取消请求","Cancel request"),null,()=>request?.Cancel()));
        else if(current!=null){
            actions.Children.Add(Btn(L("停用","Disable"),null,()=>ChangeVault(null,vault.Items),plain:true).Space(r:13));
            actions.Children.Add(Btn(L("连接诊断","Diagnostics"),null,()=>Go(5),true));
        }
        Put(Card(Pair(V(T(L("AI 辅助分析","AI analysis"),17,Ink,620),T(current==null?L("未启用 · 本机诊断可独立使用","Disabled · Local diagnostics still available"):L("当前使用 ","Active · ")+current.Name+"  ·  "+current.Model,13,Soft).Space(t:6)),actions)));
        if(vault.Items.Count>0)SavedAccounts(current);
        Catalog();
    }
    void EditProvider(Provider? old=null,Preset? preset=null,Provider? copy=null){
        if(!LoadVault()||request!=null)return;
        preset??=Preset.Find(old?.PresetId);
        var source=old??copy;
        Modal(copy!=null?L("复制配置 · 请重新填写密钥","Copy profile · Enter a new key"):old==null?(preset?.Label??L("自定义配置","Custom profile")):L("编辑 AI 配置","Edit AI profile"));
        if(source==null&&preset!=null)VersionPicker(preset);
        if(preset!=null)Form.Children.Add(T(preset.App+"  ·  "+Category(preset.Group)+"  ·  "+preset.Original,12.5,Blue,500,true).Space(b:9));
        string initial=source?.Base??preset?.Base??"";
        var name=Field(source?.Name??preset?.Label??"");
        if(source==null&&preset!=null&&vault!.Items.Any(p=>p.Name.Equals(name.Text,StringComparison.OrdinalIgnoreCase)))
            name.Text=preset.Label+" · "+preset.App;
        var address=new ComboBox{IsEditable=true,ItemsSource=preset?.Endpoints??[],Text=initial,Height=37,VerticalContentAlignment=VerticalAlignment.Center};
        var fields=new Dictionary<string,TextBox>();
        var protocol=new ComboBox{ItemsSource=new[]{"OpenAI · Chat Completions","OpenAI · Responses","Anthropic · Messages","Google · Gemini","Azure OpenAI · Chat"},SelectedIndex=(int)(source?.Api??preset?.Api??Wire.Chat),Height=35,VerticalContentAlignment=VerticalAlignment.Center};
        var key=new PasswordBox{Background=B(Back),Foreground=B(Ink),CaretBrush=B(Blue),BorderBrush=B(Line),Padding=new Thickness(9,6,9,6),Height=37,VerticalContentAlignment=VerticalAlignment.Center};
        var model=new ComboBox{IsEditable=true,ItemsSource=preset?.Models??[],Text=source?.Model??preset?.Model??"",Height=36,VerticalContentAlignment=VerticalAlignment.Center,MaxDropDownHeight=180};
        var proxy=new CheckBox{Content=L("通过管理器当前代理访问（本机地址直连）","Use the current proxy except for local addresses"),IsChecked=source?.Proxy??false,Foreground=B(Ink),FontSize=13};
        Form.Children.Add(T(L("配置名称 · 请为不同账号设置不同名称","Profile name · Use a unique name per account"),13,Soft).Space(b:5));Form.Children.Add(name);
        Form.Children.Add(Label(L("接口协议","API protocol")));Form.Children.Add(protocol);
        if(source==null&&preset!=null){
            var parameters=new Dictionary<string,string>(preset.Fields);
            if(initial.Contains("YOUR_RESOURCE_NAME"))parameters["YOUR_RESOURCE_NAME"]="";
            if(initial.Contains("YOUR_ACCOUNT_ID"))parameters["YOUR_ACCOUNT_ID"]="";
            void UpdateUrl(){
                string value=initial;
                foreach(var pair in fields)if(pair.Value.Text.Trim()!=""){
                    string valuePart=pair.Value.Text.Trim();
                    if(valuePart.All(c=>char.IsAsciiLetterOrDigit(c)||c=='-'||c=='_'))
                        value=value.Replace("${"+pair.Key+"}",valuePart).Replace(pair.Key.StartsWith("YOUR_")?pair.Key:"__unused__",valuePart);
                }
                address.Text=value;
            }
            foreach(var pair in parameters){
                var field=Field(pair.Value);
                fields.Add(pair.Key,field);
                Form.Children.Add(Label(pair.Key));Form.Children.Add(field);
                field.TextChanged+=(_,_)=>UpdateUrl();
            }
            UpdateUrl();
        }
        Form.Children.Add(Label(preset?.Endpoints.Length>0?L("Base URL · 可选候选地址或手动填写","Base URL · Choose or type"):L("Base URL · 省略最终请求路径","Base URL · Omit the final request path")));Form.Children.Add(address);
        if(preset!=null&&source==null&&preset.Local!="")key.Password=preset.Local;
        Form.Children.Add(Label(old==null?(preset?.Bedrock==true?"AWS_BEARER_TOKEN_BEDROCK":preset?.Auth??L("API Key · 本机模型可留空","API key · Optional for local models")):L("API Key · 地址与协议不变时留空沿用","API key · Leave blank to reuse with the same URL and protocol")));Form.Children.Add(key);
        Form.Children.Add(Label(preset?.Bedrock==true?L("模型 ID · 可手填或从预设选择","Model ID · Type or choose a preset"):L("模型 ID · 可手填或从服务商获取","Model ID · Type or fetch from provider")));
        Provider Read(bool listing){
            var url=address.Text.Trim().TrimEnd('/');
            var secret=key.Password.Trim();
            if(old!=null&&secret==""&&old.Base==url&&protocol.SelectedIndex==(int)old.Api)secret=old.Token;
            var p=new Provider(old?.Id??Guid.NewGuid().ToString("N"),name.Text.Trim(),url,(Wire)protocol.SelectedIndex,listing?"list":model.Text.Trim(),secret,proxy.IsChecked==true,preset?.Id);
            p.Validate();return p;
        }
        var fetch=Btn(L("获取模型","Get models"),null,async ()=>{
            if(render||request!=null)return;
            Provider p;
            try{p=Read(true);}catch(ArgumentException ex){Say(ex.Message);return;}
            using var cancel=new CancellationTokenSource();
            request=cancel;
            model.Unloaded+=(_,_)=>{if(request==cancel)cancel.Cancel();};
            try{
                Say(L("正在请求模型列表…","Fetching models…"));
                var names=await Ai.Send(p,vm.Current,"",cancel.Token,true);
                if(!model.IsLoaded||p.Base!=address.Text.Trim().TrimEnd('/')||protocol.SelectedIndex!=(int)p.Api)return;
                if(names.Length==0){Say(L("未返回可用模型，请手填 ID","No models returned. Enter ID manually."));return;}
                var text=model.Text;model.ItemsSource=names.Split('\n').Concat(preset?.Models??[]).Distinct().ToArray();model.Text=text;model.IsDropDownOpen=true;
            }catch(Exception ex){Say(Ai.Error(ex)+L("，也可手填模型 ID"," or enter a model ID"));}
            finally{request=null;if(page==8)Draw();}
        });
        if(preset?.Bedrock==true)Form.Children.Add(model);
        else Form.Children.Add(Pair(model.Space(r:8),fetch));
        Form.Children.Add(proxy.Space(t:13));
        Form.Children.Add(T(L("仅向你填写的服务地址发送密钥。保存后可在列表中测速和切换。","Keys go only to your service URL. Save to test or switch profiles."),12.5,Soft,400,true).Space(t:10));
        Button? remove=old==null?null:Btn(L("删除","Delete"),null,()=>Confirm(L("删除配置","Delete profile"),L("同时移除本机保存的密钥。","This also removes the saved key."),L("删除","Delete"),()=>{
            if(ChangeVault(old.Id==vault!.Active?null:vault.Active,vault.Items.Where(x=>x.Id!=old.Id).ToList()))UpdateStat(old.Id,null);
        }),plain:true,color:Red);
        Footer(L("保存","Save"),()=>{
            if(request!=null){Say(L("正在获取模型，请稍候","Fetching models. Please wait."));return;}
            try{
                var p=Read(false);
                if(vault!.Items.Any(x=>x.Id!=p.Id&&x.Name.Equals(p.Name,StringComparison.OrdinalIgnoreCase))){Say(L("已有同名配置，请更换名称","Choose a unique profile name"));return;}
                var items=vault.Items.Where(x=>x.Id!=p.Id).Append(p).ToList();
                if(ChangeVault(vault.Items.Count==0?p.Id:vault.Active,items)){if(old!=null&&(p with{Name=old.Name})!=old)UpdateStat(p.Id,new(Stat(p).Star));
                    key.Clear();findAccount="";starsOnly=false;batchNote="";Draw();Say(L("已加密保存","Saved with encryption"));}
            }catch(ArgumentException ex){Say(ex.Message);}
        },remove);
    }
    void AskAi(Provider p,Report snapshot){
        if(render||request!=null)return;
        var allowed=ChoicesFor(snapshot);
        var samples=CodexRoute==vm.Current?vm.Data:store!.Samples(CodexRoute);
        var stats=Quality.Analyze(samples.Where(s=>s.At>=DateTime.Now.AddMinutes(-15)));
        string prompt=snapshot.Prompt()+"\n"+L("最近 15 分钟的线路探测 · ","Last 15 min route probes · ")+stats.Summary()+RepairPlan.Instructions(allowed);
        Confirm(L("确认发送诊断摘要","Send diagnostic summary?"),
            p.Name+" · "+p.Model+"\n"+p.Base+L("\n\n将发送以下内容，可能产生 API 费用。\n\n","\n\nThis request may incur charges. Data to send\n\n")+prompt,L("发送","Send"),async ()=>{
                HideForm();
                if(request!=null||vault?.Items.Contains(p)!=true||!ReferenceEquals(report,snapshot))return;
                using var cancel=new CancellationTokenSource();request=cancel;pendingId=p.Id;Draw();
                advice=L("正在等待服务返回…","Waiting for provider…");advisedBy=p.Name;Draw();

                try{
                    var result=await Metered(p,vm.Current,prompt,cancel.Token,false);
                    if(ReferenceEquals(report,snapshot)){(advice,recommendation)=RepairPlan.Read(result,allowed);advisedBy=p.Name+" · "+p.Model;}
                }catch(Exception ex){
                    var error=cancel.IsCancellationRequested?AccountChecks.Explain(TestFailure.Cancelled):Ai.Error(ex);
                    if(ReferenceEquals(report,snapshot)){recommendation=null;advice=error;advisedBy=L("分析未完成","Analysis incomplete");}
                }finally{pendingId=null;request=null;Draw();}
            });
    }
}
