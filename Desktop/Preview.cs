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
            sampledAt=DateTime.Now;
            foreach(var item in vm.Counts){
                traffic[item.Key]=new(item.Value,0,0);
                byPort[item.Key]=new(){{vm.C.Resolve(vm.C.Apps.First(a=>a.Id==item.Key)).Port,item.Value}};
            }
            foreach(var p in vm.C.Profiles)latest[p.Url]=new(sampledAt,p.Id=="default"?86:p.Id=="clash"?120:null);
            messages=[
                new(3,DateTime.Now.AddMinutes(-3),2,L("默认代理已切换至 Clash Verge，重新启动应用后生效。","Switched to Clash Verge. Restart apps to apply."),false,false),
                new(2,DateTime.Now.AddMinutes(-7),5,L("检测到连接重试，请检查代理节点。","Connection retries detected. Check your proxy."),true,false,2),
                new(1,DateTime.Now.AddHours(-1),8,L("已测 3 个账号，全部响应成功。","All three accounts responded."),false,true)];
            for(int n=0;n<10;n++){
                Go(n);if(n==5)await Diagnose();await Capture(n.ToString());
            }
            Go(1);ConfirmRemoval(vm.C.Apps[1]);await Capture("remove");HideForm();
            Go(0);vm.C.Apps[0]=vm.C.Apps[0] with{ProfileId="node:1",NodeName=L("东京 · 专用线路","Tokyo")};NodeDialog();await Capture("node");vm.C.Apps[0]=vm.C.Apps[0] with{ProfileId="",NodeName=null};HideForm();SwitchProxy();await Capture("switch");HideForm();
            CommandMenu();await Capture("commands");HideForm();
            Go(7);FontDialog();await Capture("font");HideForm();
            foreach(string face in new[]{"Microsoft YaHei UI","Noto Sans SC","MiSans"}){
                TypeSettings.Set(face,1);sampledAt=DateTime.Now;Go(0);Rebuild();await Capture(face.Split(' ')[0]);
            }
            TypeSettings.Set("Auto",1);Rebuild();
            var codex=vm.C.Apps[0];vm.C.Apps[0]=codex with{ProfileId="clash"};
            vm.Counts["codex"]=2;vm.Info=vm.Info with{Via=vm.Counts.Values.Sum()};byPort["codex"][7890]=2;sampledAt=DateTime.Now;Go(0);await Capture("pinned");
            byPort["codex"].Remove(7890);vm.C.Apps[0]=codex;vm.Counts["codex"]=7;vm.Info=vm.Info with{Via=vm.Counts.Values.Sum()};
            vault=new("demo1",[new("demo1","Primary","https://api.example.test/v1",Wire.Chat,"model-a","",false),
                new("demo2","Local","http://localhost:11434/v1",Wire.Chat,"local-model","",false)]);
            stats["demo1"]=new(true,DateTime.UtcNow,218);stats["demo2"]=new(false,null,null,TestFailure.Permission);
            picked.Add("demo1");Go(8);await Capture("accounts");UsageDialog();await Capture("usage");HideForm();ScanApps();await Capture("localApps");HideForm();vault=null;picked.Clear();stats.Clear();
            for(int tab=1;tab<=4;tab++){settingsTab=tab;Go(7);await Capture("settings"+tab);}
            settingsTab=0;
            Go(2);ConfigureRoutes();await Capture("routes");HideForm();Go(8);
            EditProvider(null,Preset.All.First(p=>p.App=="codex"&&p.Code=="zhipu"));await Capture("provider");HideForm();
            sampledAt=DateTime.Now;Go(1);EditApp(vm.C.Apps[1]);await Capture("editor");HideForm();Go(0);Theme();await Capture("night");
            Theme();Width=925;Height=650;await Capture("compact");
            TypeSettings.Set("Auto",2);sampledAt=DateTime.Now;Rebuild();await Capture("large");
            Go(3);await Capture("large3");Go(8);await Capture("large8");Go(2);await Capture("large2");Go(7);await Capture("large7");FontDialog();await Capture("largeFont");HideForm();
            TypeSettings.Set("Auto",1);Rebuild();
            if(inspect){
                Width=1150;Height=754;
                InitLocal();
                scan=await Task.Run(()=>Inspect(vm.C));vm.Info=scan.Info;vm.Counts=scan.Counts;vm.Running=scan.Running;
                byPort=scan.ByPort;traffic=scan.Details;sampledAt=DateTime.Now;Go(2);await Capture("profiles");Go(3);await Capture("live");Go(0);await Capture("local");Go(4);await Capture("localrules");Go(7);await Capture("settings");
                File.WriteAllText(Path.Combine(output!,"scan.txt"),$"Paths {scan.Paths.Count}, rules {scan.Info.Covered}/{scan.Info.Total}, listening {scan.Info.Listening}, proxy {vm.Current.Name} {vm.Current.Port}");
            }
            Application.Current.Shutdown(0);
        }catch(Exception e){File.WriteAllText(Path.Combine(output!,"error.log"),e.ToString());Application.Current.Shutdown(1);}
    }
}
