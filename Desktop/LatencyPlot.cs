using System.Globalization;
using System.Windows.Automation;

namespace Manager;

// No graphics runtime needed. Keep raw samples for pointer inspection and
// split the line at failed probes instead of drawing through missing data.
internal sealed class LatencyPlot : FrameworkElement {
    readonly Sample[] samples,plot;
    readonly DateTime start;
    readonly int minutes;
    readonly string format;
    readonly double min,max;
    double pointer=double.NaN;
    const double Left=36,Right=21,Top=10,Bottom=27;
    internal LatencyPlot(Sample[] series,DateTime start,int minutes,bool days){
        this.start=start;this.minutes=minutes;
        samples=Ordered(series);
        format=days?"M/d":"HH:mm";
        (min,max)=Range(samples);plot=Reduce(samples,start,minutes).ToArray();
        SnapsToDevicePixels=true;Cursor=Cursors.Cross;
        AutomationProperties.SetName(this,L("延迟趋势，单位毫秒","Latency over time in milliseconds"));
        MouseMove+=(_,e)=>{pointer=e.GetPosition(this).X;InvalidateVisual();};
        MouseLeave+=(_,_)=>{pointer=double.NaN;InvalidateVisual();};
    }
    internal static Sample[] Ordered(Sample[] data){
        for(int i=1;i<data.Length;i++)
            if(data[i].At<data[i-1].At)return data.OrderBy(x=>x.At).ToArray();
        return data;
    }
    internal static Sample Nearest(Sample[] data,DateTime time){
        int lo=0,hi=data.Length;
        while(lo<hi){
            int mid=lo+(hi-lo)/2;
            if(data[mid].At<time)lo=mid+1;else hi=mid;
        }
        if(lo==0)return data[0];
        if(lo==data.Length||time-data[lo-1].At<=data[lo].At-time)return data[lo-1];
        return data[lo];
    }
    internal static (double Min,double Max) Range(IEnumerable<Sample> source){
        int low=int.MaxValue,high=int.MinValue;
        foreach(var sample in source)if(sample.Ms is int ms){low=Math.Min(low,ms);high=Math.Max(high,ms);}
        if(high==int.MinValue)return(0,30);
        double top=Math.Max(30,Math.Ceiling(high*1.08/30)*30);
        return(low>top*.4?Math.Floor(top*.4/3)*3:0,top);
    }
    internal static IEnumerable<Sample> Reduce(IEnumerable<Sample> series,DateTime start,int minutes){
        // Preserve local extremes and failed tests at their actual times.
        foreach(var bucket in series.GroupBy(x=>(int)((x.At-start).TotalMinutes*150/minutes))){
            if(bucket.Count()<=4){foreach(var sample in bucket)yield return sample;continue;}
            if(bucket.Any(x=>!x.Ms.HasValue)){
                foreach(var sample in bucket)yield return sample;
                continue;
            }
            var keep=new HashSet<Sample>{bucket.First(),bucket.Last()};
            if(bucket.MaxBy(x=>x.Ms) is Sample high)keep.Add(high);
            if(bucket.MinBy(x=>x.Ms) is Sample low)keep.Add(low);
            foreach(var item in keep.OrderBy(x=>x.At))yield return item;
        }
    }
    DrawingGroup? cached;
    (Size Size,double Dpi,bool Dark) cacheKey;
    protected override void OnRender(DrawingContext dc){
        double width=ActualWidth-Left-Right,height=ActualHeight-Top-Bottom;
        if(width<80||height<30)return;
        double bottom=Top+height;
        double X(Sample s)=>Left+Math.Clamp((s.At-start).TotalMinutes/minutes,0,1)*width;
        double Y(double ms)=>Top+height*(max-ms)/(max-min);
        var dpi=VisualTreeHelper.GetDpi(this).PixelsPerDip;
        FormattedText Caption(string s,string color,double size=11.5)=>new(s,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
            new Typeface("Segoe UI"),size,B(color),dpi);
        var stroke=B(Blue);
        var ring=new Pen(B(White),1.6);
        var key=(RenderSize,dpi,Dark);
        if(cached==null||key!=cacheKey){
            var drawing=new DrawingGroup();
            using(var layer=drawing.Open()){
                layer.DrawRectangle(Brushes.Transparent,null,new Rect(RenderSize));
                var grid=new Pen(B(Line),.9);
                for(int i=0;i<=3;i++){
                    double v=min+(max-min)*i/3;
                    double y=Y(v);var text=Caption(v.ToString("0"),Soft);
                    layer.DrawText(text,new(Math.Max(0,Left-text.Width-8),y-text.Height/2));
                    layer.DrawLine(grid,new(Left,y),new(Left+width,y));
                }
                int steps=Math.Clamp((int)(width/67),2,6);
                for(int i=0;i<=steps;i++){
                    double fraction=i/(double)steps;
                    var label=Caption(start.AddMinutes(minutes*fraction).ToString(format),Soft);
                    layer.DrawText(label,new(Left+fraction*width-label.Width*.5,bottom+7));
                }
                var pen=new Pen(stroke,2.3){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
                var fill=Grad("#423781FF","#013781FF");
                var points=new List<Point>();Point? last=null;
                void DrawSegment(){
                    if(points.Count==1)layer.DrawEllipse(stroke,null,points[0],2.8,2.8);
                    if(points.Count>1){
                        var path=new StreamGeometry();
                        using(var ctx=path.Open()){
                            ctx.BeginFigure(points[0],true,true);
                            for(int i=1;i<points.Count;i++){
                                var a=points[i-1];var b=points[i];
                                double dx=(b.X-a.X)*.32;
                                ctx.BezierTo(new(a.X+dx,a.Y),new(b.X-dx,b.Y),b,true,true);
                            }
                            ctx.LineTo(new(points[^1].X,bottom),false,false);
                            ctx.LineTo(new(points[0].X,bottom),false,false);
                            ctx.LineTo(points[0],false,false);
                        }
                        path.Freeze();layer.DrawGeometry(fill,pen,path);
                    }
                    points.Clear();
                }
                foreach(var sample in plot){
                    if(sample.Ms is int ms){last=new Point(X(sample),Y(ms));points.Add(last.Value);}
                    else DrawSegment();
                }
                DrawSegment();
                if(last.HasValue)layer.DrawEllipse(stroke,ring,last.Value,4.6,4.6);
            }
            drawing.Freeze();cached=drawing;cacheKey=key;
        }
        dc.DrawDrawing(cached);
        if(double.IsNaN(pointer)||samples.Length==0)return;
        var nearest=Nearest(samples,start.AddMinutes(Math.Clamp((pointer-Left)/width,0,1)*minutes));
        double x=X(nearest);double y1=nearest.Ms is int n?Y(n):bottom;
        dc.DrawLine(new Pen(B(Muted),1){DashStyle=DashStyles.Dot},new(x,Top),new(x,bottom));
        dc.DrawEllipse(nearest.Ms.HasValue?stroke:B(Orange),ring,new(x,y1),5,5);
        var caption=Caption(nearest.At.ToString(minutes>=1440?"MM-dd HH:mm":"HH:mm:ss")+"   "+
            (nearest.Ms is int value?value+" ms":"—"),White,12);
        double tx=Math.Clamp(x-caption.Width/2-9,0,Math.Max(0,ActualWidth-caption.Width-18));
        double ty=y1>Top+40?y1-38:y1+9;
        dc.DrawRoundedRectangle(B(Ink),null,new(tx,ty,caption.Width+18,caption.Height+8),7,7);
        dc.DrawText(caption,new(tx+9,ty+4));
    }
}
