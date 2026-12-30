using System.Windows.Threading;
namespace Manager;
public partial class Shell {
    async Task RenderSet(bool inspect){
        try{
            Directory.CreateDirectory(output!);
            async Task Capture(string id){
                UpdateLayout();await Task.Delay(480);await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
                var rt=new RenderTargetBitmap((int)Frame.ActualWidth*2,(int)Frame.ActualHeight*2,192,192,PixelFormats.Pbgra32);
                rt.Render(Frame);var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(rt));
                using var stream=File.Create(Path.Combine(output!,id+".png"));enc.Save(stream);
            }
            for(int n=0;n<9;n++){
                Go(n);if(n==5)await Diagnose();await Capture(n.ToString());
            }
            EditProvider(null,Preset.All[3]);await Capture("provider");HideForm();
            Go(1);EditApp(vm.C.Apps[1]);await Capture("editor");HideForm();Go(0);Theme();await Capture("night");
            Theme();Width=925;Height=650;await Capture("compact");
            if(inspect){
                Width=1150;Height=754;
                InitLocal();
                scan=await Task.Run(()=>Inspect(vm.C));vm.Info=scan.Info;vm.Counts=scan.Counts;vm.Running=scan.Running;
                Go(0);await Capture("local");Go(4);await Capture("localrules");Go(7);await Capture("settings");
                File.WriteAllText(Path.Combine(output!,"scan.txt"),$"Paths {scan.Paths.Count}, rules {scan.Info.Covered}/{scan.Info.Total}, listening {scan.Info.Listening}, proxy {vm.Current.Name} {vm.Current.Port}");
            }
            Application.Current.Shutdown(0);
        }catch(Exception e){File.WriteAllText(Path.Combine(output!,"error.log"),e.ToString());Application.Current.Shutdown(1);}
    }
}
