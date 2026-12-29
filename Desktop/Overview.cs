using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using LiveChartsCore.SkiaSharpView.WPF;
using LiveChartsCore.Defaults;
using SkiaSharp;
using Rectangle=System.Windows.Shapes.Rectangle;
namespace Manager;
public partial class Shell {
    void Put(FrameworkElement child,double gap=17){child.Margin=new(0,0,0,gap);Body.Children.Add(child);}
    void Overview(){
        var info=vm.Info;
        var hero=new Grid{Height=193};
        var art=new Rectangle{RadiusX=19,RadiusY=19,Fill=new ImageBrush(new BitmapImage(new Uri("pack://application:,,,/Assets/Summit.png"))){Stretch=Stretch.Fill}};
        hero.Children.Add(art);
        var veil=new LinearGradientBrush{StartPoint=new(0,0),EndPoint=new(1,0)};
        void Stop(string color,double x)=>veil.GradientStops.Add(new(((SolidColorBrush)B(color)).Color,x));
        Stop(Dark?"#FA15243D":"#D4F2F8FF",0);Stop(Dark?"#DA1A3050":"#A6F4F9FF",.28);Stop(Dark?"#44142245":"#00FFFFFF",.63);
        hero.Children.Add(new Rectangle{RadiusX=19,RadiusY=19,Fill=veil});
        string col=info.Listening?(vm.Health=="接口未响应"?"#FF991E":"#21C779"):"#F59026";
        var led=Box(Led(col,11),"#2B"+col[1..],11,4).Mid().Space(0,3,11);
        var launch=Btn(vm.Running.Contains("codex")?"打开 Codex":"启动 Codex","Play",()=>StartTarget(vm.C.Apps.First(x=>x.Id=="codex")),true,false,38);
        var caption=H(led,T(vm.Health,26,Ink,680));
        var under=H(T(vm.Current.Name.Length>18?vm.Current.Name[..17]+"…":vm.Current.Name,15,Dark?"#D3DFEF":"#425672",550),Led(Dark?"#A5B3C6":"#748399",3).Space(11,2,11),T(vm.Current.Protocol+"   "+vm.Current.Address,14.5,Dark?"#D3DFEF":"#425672",450));
        var ctrl=V(caption,under.Space(t:6),H(launch.Space(r:11),Btn("连接诊断","Stethoscope",()=>Go(5),false,false,38)).Space(t:24)).Mid().Space(29);
        ctrl.HorizontalAlignment=HorizontalAlignment.Left;
        hero.Children.Add(ctrl);
        Put(hero);
        Put(Metrics());
        var grid=new Grid();
        grid.ColumnDefinitions.Add(new(){Width=new(1.57,GridUnitType.Star)});
        grid.ColumnDefinitions.Add(new(){Width=new(17)});
        grid.ColumnDefinitions.Add(new(){Width=new(1,GridUnitType.Star)});
        var chart=Graph(false);
        grid.Children.Add(chart);
        var apps=V(Pair(T("受管应用",17,Ink,630),Btn("查看全部",null,()=>Go(1),plain:true)).Space(b:5));
        var selected=vm.C.Apps.Take(4).ToArray();
        for(int j=0;j<selected.Length;j++){
            var app=selected[j];
            if(j>0)apps.Children.Add(Rule().Space(48));
            var active=vm.Running.Contains(app.Id);
            var count=vm.Counts.GetValueOrDefault(app.Id);
            var detail=active?(count>0?$"{vm.C.Resolve(app).Name}  ·  {count} 条连接":"运行中 · 暂无代理连接"):"未运行";
            var labels=V(T(app.Name,14,Ink,580),T(detail,12.2,Soft).Space(t:2)).Mid().Space(12);
            var row=Pair(labels,H(Led(active?(count>0?"#28C477":Orange):"#C4CAD3",8).Space(r:9),I("ChevronRight",14,Muted)));
            var dock=new DockPanel();dock.Children.Add(Logo(app.Id,vm.Demo?"":app.Id=="codex"?"":app.File,35));dock.Children.Add(row);
            var btn=Hit(dock,()=>AppDetails(app),"Transparent",9,60,0,null,app.Name);
            btn.HorizontalContentAlignment=HorizontalAlignment.Stretch;apps.Children.Add(btn);
        }
        if(selected.Length<4){
            apps.Children.Add(Rule().Space(t:5));
            if(selected.Length==1){
                var empty=T("为其他应用分别选择本地代理",12.5,Soft,400,true);
                empty.TextAlignment=TextAlignment.Center;
                apps.Children.Add(empty.Space(t:42));
            }
            apps.Children.Add(Btn("添加应用","Add",()=>EditApp(null),plain:true).Space(t:9));
        }
        var appCard=Card(apps,0);appCard.Padding=new(small?15:21,15,small?15:21,14);Grid.SetColumn(appCard,2);grid.Children.Add(appCard);Put(grid,0);
    }
    UIElement Metric(string glyph,string label,string val,string suffix,string color,int destination){
        var valText=H(T(val,val.Length>=3&&!char.IsDigit(val[0])?20:26,Ink,620),T(suffix,14,Soft,500).Space(5,7)).Space(t:2);
        var h=H(Square(glyph,color,small?35:42).Space(r:small?9:13),V(T(label,13,Soft),valText).Mid());
        return Hit(h,()=>Go(destination),"Transparent",11,76,0,null,label);
    }
    Border Metrics(){
        var i=vm.Info;var g=new Grid();
        UIElement[] items=[
            Metric("Pulse","接口延迟",vm.Last?.ToString()??"—","ms",Blue,3),
            Metric("PlugConnected","代理连接",i.Via.ToString(),"条",Purple,1),
            Metric("ShieldCheckmark","防直连",vm.Protection,"",vm.Protected?Green:Orange,4),
            Metric("ArrowRepeatAll","15 分钟重试",i.Retry?.ToString()??"—","次",Orange,5)];
        for(int n=0;n<4;n++){
            g.ColumnDefinitions.Add(new());Grid.SetColumn(items[n],n);g.Children.Add(items[n]);
            if(n==0)continue;var line=new Border{Width=1,Height=43,Background=B(Line),HorizontalAlignment=HorizontalAlignment.Left};
            Grid.SetColumn(line,n);g.Children.Add(line);
        }
        return Card(g,9);
    }
    static readonly int[] durations=[15,60,1440,10080];
    Border Graph(bool big){
        if(!big&&span>2)span=0;
        string[] labels=big?["15 分钟","1 小时","24 小时","7 天"]:["15 分钟","1 小时","24 小时"];
        var head=Pair(T("延迟趋势",17,Ink,630),Seg(labels,span,k=>{span=k;Draw();},big?73:small?56:63));
        var minutes=durations[span];
        var now=DateTime.Now;var from=now.AddMinutes(-minutes);
        var series=vm.Data.Where(d=>d.At>=from&&d.At<=now).ToArray();
        var good=series.Where(d=>d.Ms.HasValue).ToArray();
        var panel=V(head.Space(b:14));
        if(good.Length>0){
            panel.Children.Add(H(Led(Blue,8).Space(r:7),T("平均",13,Soft),T($"{good.Average(d=>d.Ms):0} ms",13.5,Ink,550).Space(6,0,19),T("最高",13,Soft),T($"{good.Max(d=>d.Ms)} ms",13.5,Ink,550).Space(6)));
        }else panel.Children.Add(T("仅记录当前代理的接口响应时间",13,Soft));
        var area=new Grid{Height=big?277:187,Margin=new(0,17,0,0)};
        if(good.Length==0){
            var hint=V(I("Pulse",33,Blue),T("还没有测速记录",14,Soft).Space(t:7),Btn("立即测速",null,()=>_=TestNow(),plain:true)).Mid();
            hint.HorizontalAlignment=HorizontalAlignment.Center;area.Children.Add(hint);
        }else{
            var pts=series.GroupBy(d=>(int)Math.Floor((d.At-from).TotalMinutes*130/minutes)).Select(g=>new ObservablePoint((g.Last().At-from).TotalMinutes,g.Average(x=>(double?)x.Ms))).ToArray();
            double top=Math.Max(30,Math.Ceiling(good.Max(s=>s.Ms!.Value)*1.08/30)*30);
            double low=good.Min(s=>s.Ms)!.Value>top*.40?top*.4:0;
            var stroke=SKColor.Parse("#1283FF");
            var l=new LineSeries<ObservablePoint>{
                Name="ms",Values=pts,LineSmoothness=.68,GeometrySize=pts.Length>1?0:8,GeometryFill=new SolidColorPaint(stroke),GeometryStroke=null,
                Stroke=new SolidColorPaint(stroke,2.6f),
                Fill=new LinearGradientPaint(new SKColor(20,139,255,88),new SKColor(20,139,255,3),new(0,0),new(0,1))
            };
            var end=new ScatterSeries<ObservablePoint>{Values=new[]{pts.Last(p=>p.Y!=null)},GeometrySize=9,Fill=new SolidColorPaint(stroke),Stroke=new SolidColorPaint(SKColors.White,2),IsHoverable=false};
            var paint=new SolidColorPaint(SKColor.Parse(Muted));
            string fmt=span==3?"M/d":"HH:mm";
            var chart=new CartesianChart{
                Background=B(White),AnimationsSpeed=TimeSpan.Zero,Series=new ISeries[]{l,end},
                XAxes=new[]{new Axis{MinLimit=-minutes*.01,MaxLimit=minutes*1.018,MinStep=minutes/5d,ForceStepToMin=true,LabelsPaint=paint,TextSize=11.5,SeparatorsPaint=null,Labeler=x=>from.AddMinutes(x).ToString(fmt),Padding=new(0,10,0,0)}},
                YAxes=new[]{new Axis{MinLimit=low,MaxLimit=top,MinStep=(top-low)/3,ForceStepToMin=true,LabelsPaint=paint,TextSize=11.5,SeparatorsPaint=new SolidColorPaint(SKColor.Parse(Line),1),Labeler=x=>x.ToString("0"),Padding=new(0,0,10,0)}}};
            area.Children.Add(chart);
        }
        panel.Children.Add(area);var card=Card(panel,0);card.Padding=new(small?15:22,20,small?15:22,18);return card;
    }
    void Monitor(){
        Put(Metrics());Put(Graph(true));
        Put(Card(Pair(V(T("定时测速",16,Ink,600),T($"每 {vm.C.Interval} 秒通过当前代理访问 Codex 接口，保存近 7 天数据。",13,Soft,400,true).Space(t:5)),Toggle(vm.C.Monitoring,ToggleMonitor,"定时测速"))));
        Put(Card(Pair(V(T("其他远端 TCP 443 连接",15,Ink,550),T("包含 IPv4 和 IPv6，需结合代理与防火墙设置判断。",13,Soft).Space(t:5)),T(vm.Info.Other+" 条",16,vm.Info.Other>0?Orange:Green,550))));
    }
}
