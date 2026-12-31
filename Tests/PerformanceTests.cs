using Manager;
using System;
using System.Diagnostics;
using System.Linq;
using Xunit;
using Xunit.Abstractions;

[Collection("Language")]
public class PerformanceTests(ITestOutputHelper output) {
    [Fact] public void ScanCopyIsIndependent(){
        var cfg=new Config{Priority=["default"],Monitoring=true,Interval=120};
        var copy=cfg.Copy();
        Assert.Equal(System.Text.Json.JsonSerializer.Serialize(cfg),System.Text.Json.JsonSerializer.Serialize(copy));
        copy.Apps.Clear();copy.Profiles.Clear();copy.Priority.Clear();
        Assert.Single(cfg.Apps);Assert.Single(cfg.Profiles);Assert.Single(cfg.Priority);
    }
    [Fact] public void HoverFindsNearestAcrossSevenDays(){
        var start=new DateTime(2026,1,1);
        var series=Enumerable.Range(0,20160).Select(i=>new Sample(start.AddSeconds(i*30),i%3==0?null:10)).ToArray();
        Assert.Same(series,LatencyPlot.Ordered(series));
        var ordered=LatencyPlot.Ordered(series.Reverse().ToArray());
        foreach(int second in new[]{-5,0,15,16,300,4035,91555,604800})
            Assert.Same(series.MinBy(x=>Math.Abs((x.At-start).TotalSeconds-second)),LatencyPlot.Nearest(ordered,start.AddSeconds(second)));
    }
    [Fact] public void SharedBrushIsFrozen(){
        var a=UI.B("#FFFFFF");Assert.True(a.IsFrozen);Assert.Same(a,UI.B("#FFFFFF"));
    }
    [Fact] public void LocalScanBenchmark(){
        if(Environment.GetEnvironmentVariable("CM_SCAN_BENCH")!="1")return;
        var cfg=new Config();
        cfg.Apps.Add(new("self","Test",Environment.ProcessPath!,""));
        var first=Native.Inspect(cfg);
        Assert.Contains(Environment.ProcessId,first.Pids["self"]);
        var times=new double[9];var sizes=new long[9];
        for(int i=0;i<times.Length;i++){
            long bytes=GC.GetAllocatedBytesForCurrentThread();
            var sw=Stopwatch.StartNew();
            var result=Native.Inspect(cfg);
            sw.Stop();
            sizes[i]=GC.GetAllocatedBytesForCurrentThread()-bytes;
            times[i]=sw.Elapsed.TotalMilliseconds;
            Assert.Contains(Environment.ProcessId,result.Pids["self"]);
        }
        output.WriteLine($"Scan median {times.Order().ElementAt(4):F2} ms, allocated {sizes.Order().ElementAt(4)} bytes; ports {first.Ports.Count}, running {first.Running.Count}, rules {first.Info.Covered}/{first.Info.Total}");
    }
}
