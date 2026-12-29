using Microsoft.Extensions.Hosting;
namespace Manager;

public partial class App : Application {
    EventWaitHandle? activation;
    RegisteredWaitHandle? subscription;
    protected override void OnStartup(StartupEventArgs e){
        base.OnStartup(e);
        if(e.Args.SequenceEqual(new[]{"--protect-codex"})){
            try{Shutdown(InstallCodexRules());}catch{Shutdown(1);}return;
        }
        if(e.Args.Length==2&&e.Args[0] is "--block" or "--unblock"){
            try{Shutdown(RuleTool(e.Args[1],e.Args[0]=="--unblock"));}catch{Shutdown(1);}return;
        }
        bool capture=e.Args.Contains("--render");
        DispatcherUnhandledException+=(_,a)=>{
            if(capture){File.WriteAllText(Path.Combine(e.Args[Array.IndexOf(e.Args,"--render")+1],"exception.log"),a.Exception.ToString());a.Handled=true;Shutdown(1);return;}
            Log.Error(a.Exception,"UI");MessageBox.Show(a.Exception.Message,"Codex Manager",MessageBoxButton.OK,MessageBoxImage.Warning);a.Handled=true;
        };
        if(!capture){
            activation=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\CodexManagerV2.Open",out bool first);
            if(!first){activation.Set();Shutdown();return;}
        }
        if(e.Args.SequenceEqual(new[]{"--configure-local"})){
            try{Discovery.Configure(new Store());Shutdown(0);}catch(Exception ex){Log.Error(ex,"Configure");Shutdown(1);}
            return;
        }
        var window=new Shell(e.Args);window.Show();
        if(activation!=null)subscription=ThreadPool.RegisterWaitForSingleObject(activation,(_,_)=>Dispatcher.InvokeAsync(window.Reveal),null,Timeout.Infinite,false);
    }
    protected override void OnExit(ExitEventArgs e){subscription?.Unregister(null);activation?.Dispose();Log.CloseAndFlush();base.OnExit(e);}
}
public class Watcher(Func<Task> tick) : BackgroundService {
    protected override async Task ExecuteAsync(CancellationToken token){
        using var timer=new PeriodicTimer(TimeSpan.FromSeconds(15));
        while(await timer.WaitForNextTickAsync(token)){
            try{await tick();}catch(Exception ex){Log.Warning("Watcher {Type}",ex.GetType().Name);}
        }
    }
}
