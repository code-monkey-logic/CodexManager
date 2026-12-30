namespace Manager;
public partial class Shell {
    Vault? vault;
    string VaultPath=>store!.PathName("providers.dat");
    bool LoadVault(){
        if(vault!=null)return true;
        try{vault=render?new Vault(null,[]):Vault.Load(VaultPath);return true;}
        catch{Say("无法读取加密配置，请确认使用原 Windows 账户。文件未覆盖。");return false;}
    }
    CancellationTokenSource? request;
    Dictionary<string,string> speeds=new();
    string? pendingId;
    string? advice;
    string? advisedBy;
    bool ChangeVault(string? active,List<Provider> items){
        if(render||request!=null){Say("请先等待请求结束或取消");return false;}
        try{
            var next=new Vault(active,items);
            next.Write(VaultPath);vault=next;
            advice=null;HideForm();Draw();return true;
        }catch{Say("无法保存加密配置");return false;}
    }
    void Providers(){
        if(!LoadVault()){Put(Help("服务配置无法解密","请使用创建配置的 Windows 账户。"));return;}
        var current=vault!.Current;
        var actions=H();
        if(request!=null)actions.Children.Add(Btn("取消请求",null,()=>request?.Cancel()));
        else if(current!=null){
            actions.Children.Add(Btn("停用",null,()=>ChangeVault(null,vault.Items),plain:true).Space(r:13));
            actions.Children.Add(Btn("连接诊断",null,()=>Go(5),true));
        }
        Put(Card(Pair(V(T("AI 辅助分析",17,Ink,620),T(current==null?"未启用 · 本机诊断可独立使用":"当前使用 "+current.Name+"  ·  "+current.Model,13,Soft).Space(t:6)),actions)));
        if(vault.Items.Count>0){
            var list=V(T($"已保存的配置   {vault.Items.Count}",15,Ink,600));
            foreach(var p in vault.Items.OrderByDescending(p=>p==current)){
                var controls=H();
                if(p==current)controls.Children.Add(Chip("使用中",Green).Space(r:10));
                else controls.Children.Add(Btn("切换",null,()=>ChangeVault(p.Id,vault.Items)).Space(r:8));
                controls.Children.Add(Btn(pendingId==p.Id?"请求中…":"测速","Flash",()=>AskAi(p,null)).Space(r:6));
                controls.Children.Add(Glyph("Edit",()=>EditProvider(p),"编辑 "+p.Name));
                var name=V(T(p.Name,15,Ink,600),T(p.Model+" · "+p.Endpoint().Authority,12.5,Soft).Space(t:4));
                if(speeds.TryGetValue(p.Id,out var speed))name.Children.Add(T(speed,12.5,Soft,400,true).Space(t:4));
                list.Children.Add(Rule().Space(t:14,b:14));list.Children.Add(Pair(name.Space(r:10),controls));
            }
            Put(Card(list));
        }
        var panel=new UniformGrid{Columns=small?2:3};
        foreach(var preset in Preset.All){
            var idx=Array.IndexOf(Preset.All,preset);
            string[] labels=["O","A","G","D","通","Q","K","K","智","Z","豆","混","千","M","M","硅","R","X","M","G","T","Az","O","LM","+"];
            string[] colors=[Blue,Purple,Green,Orange];
            var color=colors[idx%colors.Length];
            var letter=T(labels[idx],13.5,color,650);letter.HorizontalAlignment=HorizontalAlignment.Center;
            var mark=Box(letter,(Dark?"#24":"#14")+color[1..],8).Space(r:9);mark.Width=mark.Height=29;
            var button=Hit(H(mark,T(preset.Name,13,Ink,500)),
                ()=>EditProvider(null,preset),Back,10,47,9,Line,"添加 "+preset.Name);
            button.HorizontalContentAlignment=HorizontalAlignment.Left;
            panel.Children.Add(button.Space(3,3,3,3));
        }
        Put(Card(V(T("从平台添加",16,Ink,610),T("支持同一平台多个账号，切换仅影响管理器内的诊断。",13,Soft,400,true).Space(t:5,b:13),panel),17));
        Put(Help("隐私与费用","配置使用当前 Windows 账户加密保存。测速会发送一条简短请求，耗时包含模型生成时间。每次分析均需确认，服务商可能计费。"));
    }
    void EditProvider(Provider? old=null,Preset? preset=null){
        if(!LoadVault()||request!=null)return;
        Modal(old==null?"添加 AI 配置":"编辑 AI 配置");
        string initial=old?.Base??preset?.Base??"";
        var name=Field(old?.Name??preset?.Name??"");
        var address=Field(initial);
        var protocol=new ComboBox{ItemsSource=new[]{"OpenAI · Chat Completions","OpenAI · Responses","Anthropic · Messages","Google · Gemini","Azure OpenAI · Chat"},SelectedIndex=(int)(old?.Api??preset?.Api??Wire.Chat),Height=35,VerticalContentAlignment=VerticalAlignment.Center};
        var key=new PasswordBox{Background=B(Back),Foreground=B(Ink),CaretBrush=B(Blue),BorderBrush=B(Line),Padding=new Thickness(9,6,9,6),Height=37,VerticalContentAlignment=VerticalAlignment.Center};
        var model=new ComboBox{IsEditable=true,Text=old?.Model??"",Height=36,VerticalContentAlignment=VerticalAlignment.Center,MaxDropDownHeight=180};
        var proxy=new CheckBox{Content="通过管理器当前代理访问（本机地址直连）",IsChecked=old?.Proxy??false,Foreground=B(Ink),FontSize=13};
        Form.Children.Add(T("配置名称 · 请为不同账号设置不同名称",13,Soft).Space(b:5));Form.Children.Add(name);
        Form.Children.Add(Label("接口协议"));Form.Children.Add(protocol);
        Form.Children.Add(Label("Base URL · 包含版本，省略最终请求路径"));Form.Children.Add(address);
        Form.Children.Add(Label(old==null?"API Key · 本机模型可留空":"API Key · 地址不变时留空沿用"));Form.Children.Add(key);
        Form.Children.Add(Label("模型 ID · 可手填或从服务商获取"));
        Provider Read(bool listing){
            var url=address.Text.Trim().TrimEnd('/');
            var secret=key.Password.Trim();
            if(old!=null&&secret==""&&old.Base==url&&protocol.SelectedIndex==(int)old.Api)secret=old.Token;
            var p=new Provider(old?.Id??Guid.NewGuid().ToString("N"),name.Text.Trim(),url,(Wire)protocol.SelectedIndex,listing?"list":model.Text.Trim(),secret,proxy.IsChecked==true);
            p.Validate();return p;
        }
        var fetch=Btn("获取模型",null,async ()=>{
            if(render||request!=null)return;
            Provider p;
            try{p=Read(true);}catch(ArgumentException ex){Say(ex.Message);return;}
            using var cancel=new CancellationTokenSource();
            request=cancel;
            model.Unloaded+=(_,_)=>{if(request==cancel)cancel.Cancel();};
            try{
                Say("正在请求模型列表…");
                var names=await Ai.Send(p,vm.Current,"",cancel.Token,true);
                if(!model.IsLoaded||p.Base!=address.Text.Trim().TrimEnd('/')||protocol.SelectedIndex!=(int)p.Api)return;
                if(names.Length==0){Say("未返回可用模型，请手填 ID");return;}
                var text=model.Text;model.ItemsSource=names.Split('\n');model.Text=text;model.IsDropDownOpen=true;
            }catch(Exception ex){Say(Ai.Error(ex)+"，也可手填模型 ID");}
            finally{request=null;if(page==8)Draw();}
        });
        Form.Children.Add(Pair(model.Space(r:8),fetch));
        Form.Children.Add(proxy.Space(t:13));
        Form.Children.Add(T("仅向你填写的服务地址发送密钥。保存后可在列表中测速和切换。",12.5,Soft,400,true).Space(t:10));
        Button? remove=old==null?null:Btn("删除",null,()=>Confirm("删除配置","同时移除本机保存的密钥。","删除",()=>{
            if(ChangeVault(old.Id==vault!.Active?null:vault.Active,vault.Items.Where(x=>x.Id!=old.Id).ToList()))speeds.Remove(old.Id);
        }),plain:true,color:Red);
        Footer("保存",()=>{
            if(request!=null){Say("正在获取模型，请稍候");return;}
            try{
                var p=Read(false);
                if(vault!.Items.Any(x=>x.Id!=p.Id&&x.Name.Equals(p.Name,StringComparison.OrdinalIgnoreCase))){Say("已有同名配置，请更换名称");return;}
                var items=vault.Items.Where(x=>x.Id!=p.Id).Append(p).ToList();
                if(ChangeVault(vault.Items.Count==0?p.Id:vault.Active,items)){speeds.Remove(p.Id);key.Clear();Draw();Say("已加密保存");}
            }catch(ArgumentException ex){Say(ex.Message);}
        },remove);
    }
    void AskAi(Provider p,Report? snapshot){
        if(render||request!=null)return;
        string prompt=snapshot==null?"Reply with OK only.":snapshot.Prompt();
        Confirm(snapshot==null?"确认测速":"确认发送诊断摘要",
            p.Name+" · "+p.Model+"\n"+p.Base+"\n\n将发送以下内容，可能产生 API 费用。\n\n"+prompt,"发送",async ()=>{
                HideForm();
                if(request!=null||vault?.Items.Contains(p)!=true)return;
                using var cancel=new CancellationTokenSource();request=cancel;pendingId=p.Id;Draw();
                if(snapshot!=null){advice="正在等待服务返回…";advisedBy=p.Name;Draw();}
                var time=Stopwatch.StartNew();
                try{
                    var result=await Ai.Send(p,vm.Current,prompt,cancel.Token);
                    if(snapshot==null)speeds[p.Id]=$"响应成功 · {time.ElapsedMilliseconds} ms";
                    else if(report==snapshot){advice=result;advisedBy=p.Name+" · "+p.Model;}
                }catch(Exception ex){
                    var error=Ai.Error(ex);
                    if(snapshot==null)speeds[p.Id]=error;
                    else if(report==snapshot){advice=error;advisedBy="分析未完成";}
                }finally{pendingId=null;request=null;Draw();}
            });
    }
}
