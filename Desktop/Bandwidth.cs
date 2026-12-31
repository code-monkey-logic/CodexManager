using System.Net.NetworkInformation;
namespace Manager;

internal record AdapterReading(string Id,string Name,long Received,long Sent);
internal record Rate(double Down,double Up);
internal sealed class Bandwidth {
    internal static AdapterReading[] Read(){
        var rows=new List<AdapterReading>();
        foreach(var nic in NetworkInterface.GetAllNetworkInterfaces()){
            try{
                if(nic.OperationalStatus!=OperationalStatus.Up||nic.NetworkInterfaceType==NetworkInterfaceType.Loopback)continue;
                var s=nic.GetIPStatistics();
                rows.Add(new(nic.Id,nic.Name,s.BytesReceived,s.BytesSent));
            }catch(NetworkInformationException){}
        }
        return rows.ToArray();
    }
    Dictionary<string,AdapterReading> previous=new();
    double last;
    internal Rate? Update(AdapterReading[] now,double seconds,string? id){
        double elapsed=seconds-last;last=seconds;
        double rx=0,tx=0;bool valid=false;
        foreach(var n in now){
            if(id!=null&&n.Id!=id||!previous.TryGetValue(n.Id,out var p)||n.Received<p.Received||n.Sent<p.Sent)continue;
            rx+=n.Received-p.Received;tx+=n.Sent-p.Sent;valid=true;
        }
        previous=now.ToDictionary(n=>n.Id);
        return valid&&elapsed is >0 and <=9?new(rx/elapsed,tx/elapsed):null;
    }
    internal static string Speed(double n)=>n>=1048576?$"{n/1048576:F2} MiB/s":n>=1024?$"{n/1024:F1} KiB/s":$"{n:F0} B/s";
}
internal record Quality(int Count,int Success,int? P95,double? Jitter){
    internal static Quality Analyze(IEnumerable<Sample> series){
        var values=new List<int>();int count=0,pairs=0;double diff=0;int? previous=null;
        foreach(var s in series){
            count++;
            if(s.Ms is int ms){
                values.Add(ms);
                if(previous.HasValue){pairs++;diff+=Math.Abs(ms-previous.Value);}
            }
            previous=s.Ms;
        }
        values.Sort();
        return new(count,values.Count,values.Count==0?null:values[(int)Math.Ceiling(values.Count*.95)-1],pairs==0?null:diff/pairs);
    }
    internal string Summary(){
        if(Count==0)return L("暂无探测记录，请先测速","No probes yet. Run a test first.");
        string p=P95.HasValue?P95+" ms":"—",j=Jitter.HasValue?$"{Jitter:F1} ms":"—";
        return L($"成功率 {100d*Success/Count:F1}%   ·   失败 {Count-Success} 次   ·   P95 {p}   ·   平均波动 {j}",
            $"Success {100d*Success/Count:F1}%   ·   Failed {Count-Success}   ·   P95 {p}   ·   Mean variation {j}");
    }
}
public partial class Shell {
    readonly Bandwidth bandwidth=new();
    string? adapterId;
    AdapterReading[] adapters=[];
    TextBlock? download,upload;
    Rate? lastRate;
    bool readingRate,codexChart;
    async Task SampleRate(){
        if(readingRate||render||page!=3||!CanPaint)return;
        readingRate=true;
        try{
            adapters=await Task.Run(Bandwidth.Read);
            lastRate=bandwidth.Update(adapters,Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency,adapterId);
        }catch{lastRate=null;}
        finally{readingRate=false;}
        if(page==3)PaintRate();
    }
    void PaintRate(){
        if(download==null||upload==null)return;
        download.Text="↓  "+(lastRate==null?"—":Bandwidth.Speed(lastRate.Down));
        upload.Text="↑  "+(lastRate==null?"—":Bandwidth.Speed(lastRate.Up));
    }
    string AllAdapters=>L("全部网卡","All adapters");
    void ChooseAdapter(){
        Modal(L("选择网卡","Choose adapter"));
        void Row(string? id,string name){
            var b=Hit(Pair(T(name,14,Ink,500),I(id==adapterId?"CheckmarkCircle":"Circle",19,Blue)),()=>{
                adapterId=id;lastRate=null;HideForm();Draw();_=SampleRate();
            },id==adapterId?Tint:Back,12,42,12,null,name);
            b.HorizontalContentAlignment=HorizontalAlignment.Stretch;Form.Children.Add(b.Space(b:6));
        }
        Row(null,AllAdapters);
        foreach(var nic in adapters)Row(nic.Id,nic.Name);
    }
    Profile CodexRoute=>vm.C.Resolve(vm.C.Apps.First(a=>a.Id=="codex"));
    Profile ChartRoute=>codexChart?CodexRoute:vm.Current;
    void RatePanel(){
        var label=adapterId==null?AllAdapters:adapters.FirstOrDefault(x=>x.Id==adapterId)?.Name??L("网卡离线","Offline");
        download=T("",17,Blue,600);upload=T("",17,Green,600);PaintRate();
        if(label.Length>26)label=label[..25]+"…";
        var head=Pair(T(L("实时流量","Live bandwidth"),17,Ink,620),Btn(label,"ChevronRight",ChooseAdapter,plain:true));
        var caption=T(L("每 3 秒采样 · 含其他程序，虚拟网卡可能重复计量","Every 3 s · Includes other apps. Virtual adapters may overlap."),12,Soft,400,true);
        Put(Card(V(head,H(download.Space(r:30),upload).Space(t:4),caption.Space(t:7)),16),12);
    }
    void QualityPanel(){
        var p=ChartRoute;
        var series=p==vm.Current?vm.Data:render?new List<Sample>():store!.Samples(p);
        var from=DateTime.Now.AddMinutes(-durations[span]);
        var now=DateTime.Now;var q=Quality.Analyze(series.Where(x=>x.At>=from&&x.At<=now));
        var head=Pair(T(L("连接质量 · ","Quality · ")+p.Name,16,Ink,600),
            Seg([L("默认代理","Default"),"Codex"],codexChart?1:0,i=>{codexChart=i==1;Draw();},86));
        var help=L("按下方图表时段统计。波动为相邻成功探测的平均延迟差，失败不等于丢包。","Uses the chart period. Variation is the mean absolute change between adjacent successes. Failed tests do not measure packet loss.");
        Put(Card(V(head,T(q.Summary(),14,Blue,550,true).Space(t:9),T(help,12,Soft,400,true).Space(t:6)),16),12);
        Put(Graph(true,series));
    }
}
