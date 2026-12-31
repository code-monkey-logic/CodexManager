namespace Manager;

internal enum Remedy { Rescan, StartNode, ReviewRules, Retest, Wait, SelectRoute }
internal static class RepairPlan {
    internal static Remedy[] Allowed(Report r,bool dedicated,bool guard,bool missingRules){
        if(r.Http is 429 or >=500)return [Remedy.Wait];
        var choices=new List<Remedy>();
        if(!r.Installed)choices.Add(Remedy.Rescan);
        if(!r.Stats.Listening&&dedicated)choices.Add(Remedy.StartNode);
        if(r.Http==403)choices.Add(Remedy.Wait);
        if(r.Latency==null&&r.Http!=403){
            if(!dedicated&&!choices.Contains(Remedy.Rescan))choices.Add(Remedy.Rescan);
            choices.Add(Remedy.SelectRoute);
        }
        if(guard&&missingRules&&r.Installed)choices.Add(Remedy.ReviewRules);
        if(r.Http!=403)choices.Add(Remedy.Retest);
        return choices.ToArray();
    }
    internal static string Label(Remedy action)=>action switch{
        Remedy.Rescan=>L("重新扫描应用与代理并复测","Rescan apps and proxies, then retest"),
        Remedy.StartNode=>L("启动已选独立节点并复测","Start selected node and retest"),
        Remedy.ReviewRules=>L("核对防直连规则","Review protection rules"),
        Remedy.Wait=>L("检查账号或上游状态，稍后再试","Check account or service and wait"),
        Remedy.SelectRoute=>L("选择其他 Codex 线路","Choose another Codex route"),
        _=>L("重新检测当前线路","Retest current route")
    };
    internal static string Instructions(Remedy[] allowed)=>L(
        "\n最后单独写一行 ACTION=代码，只能从以下本机允许的操作中选择一项。不要编写脚本或命令。\n",
        "\nEnd with a separate ACTION=code line. Select one local action from this list. No scripts or commands.\n")+
        string.Join("\n",allowed.Select(x=>x+" · "+Label(x)));
    internal static (string Text,Remedy? Action) Read(string reply,Remedy[] allowed){
        var lines=reply.Trim().Split('\n');
        foreach(var action in allowed)if(lines[^1].Trim()=="ACTION="+action)
            return (string.Join("\n",lines[..^1]).Trim(),action);
        return (reply,null);
    }
}
public partial class Shell {
    Remedy? recommendation;
    Remedy[] ChoicesFor(Report r){
        var app=vm.C.Apps.First(a=>a.Id=="codex");
        bool missing=!r.Stats.Firewall||scan!=null&&scan.Paths.Any(path=>!scan.Rules.Contains(path)&&
            (Path.GetFileName(path).Equals("ChatGPT.exe",StringComparison.OrdinalIgnoreCase)||Path.GetFileName(path).Equals("codex.exe",StringComparison.OrdinalIgnoreCase)));
        return RepairPlan.Allowed(r,NodeCore.Special(CodexRoute.Id),app.Block,missing);
    }
    void AddRepair(StackPanel panel,Report r){
        var available=ChoicesFor(r);
        var choice=recommendation is Remedy ai&&available.Contains(ai)?ai:available[0];
        string source=choice==recommendation?L("AI 建议","AI suggestion"):L("本机建议","Local suggestion");
        var label=V(T(source,12,Soft),T(RepairPlan.Label(choice),14,Ink,550,true).Space(t:4)).Space(r:8);
        var button=Btn(choice switch{
            Remedy.Wait=>L("查看日志","Activity"),Remedy.SelectRoute=>L("选择线路","Routes"),
            Remedy.ReviewRules=>L("核对规则","Review"),Remedy.Retest=>L("复测","Retest"),
            _=>L("一键修复","Repair")
        },null,()=>ReviewRepair(r,choice),true);
        button.IsEnabled=request==null&&!fixing&&!checking;
        panel.Children.Add(Box(Pair(label,button),Tint,14,13).Space(t:13));
    }
    void ReviewRepair(Report r,Remedy action){
        if(render||Exclusive||!ReferenceEquals(report,r)||!ChoicesFor(r).Contains(action)){Say(L("请等待操作结束或重新诊断","Wait or repeat diagnostics"));return;}
        if(action==Remedy.Wait){Go(6);return;}
        if(action==Remedy.SelectRoute){NodeDialog();return;}
        if(action==Remedy.ReviewRules){GuideRules();return;}
        int rev=revision;
        var p=CodexRoute;
        string note=action switch{
            Remedy.StartNode=>L("将启动当前节点的本机 Xray，仅监听回环地址。","Starts the selected local Xray node on loopback."),
            Remedy.Rescan=>L("将保留配置快照，重新识别应用、客户端和允许自动识别的代理端口。已固定的线路保持不变。","Keeps a settings snapshot and rescans apps, clients and automatic ports. Pinned routes stay fixed."),
            _=>L("不更改配置。","No settings changes.")
        };
        Confirm(RepairPlan.Label(action),note+L("\n执行后发送未登录的接口探测，不会调用 AI 或执行模型返回的命令。","\nRetests without login. No AI calls or model commands."),L("执行并复测","Run and retest"),async ()=>{
            HideForm();
            if(rev!=revision||Exclusive||!ReferenceEquals(report,r)||!ChoicesFor(r).Contains(action)){Say(L("状态已变化，请重新诊断","State changed. Diagnose again."));return;}
            if(action==Remedy.Rescan){await Repair();return;}
            fixing=true;
            try{
                if(action==Remedy.StartNode&&(!NodeCore.Special(p.Id)||!await EnsureNode(p)))return;
                if(rev!=revision)return;
                await Diagnose(true);
                if(report!=null&&!ReferenceEquals(report,r)){
                    string Format(Report value)=>value.Latency is int ms?ms+" ms":L("未通过","Failed");
                    repairNote=RepairPlan.Label(action)+"  ·  "+Format(r)+" → "+Format(report);
                    Record(repairNote,report.Latency==null);
                }
            }catch{Say(L("修复未完成，请检查本机状态","Repair incomplete. Check local status."));}
            finally{fixing=false;Draw();}
        });
    }
}
