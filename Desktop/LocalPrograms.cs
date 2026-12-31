using Microsoft.Win32;
using System.Runtime.InteropServices;
namespace Manager;

internal record LocalProgram(string Name,string File);
internal static class LocalPrograms {
    internal static List<LocalProgram> Collect(IEnumerable<LocalProgram> candidates,IEnumerable<Target> managed){
        var seen=managed.Select(x=>x.File).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(Environment.ProcessPath!=null)seen.Add(Environment.ProcessPath);
        var result=new List<LocalProgram>();
        foreach(var p in candidates)try{
            string path=Environment.ExpandEnvironmentVariables(p.File.Trim().Trim('"'));
            if(!Path.IsPathFullyQualified(path)||path.StartsWith(@"\\")||!path.EndsWith(".exe",StringComparison.OrdinalIgnoreCase))continue;
            path=Path.GetFullPath(path);
            if(!seen.Add(path)||new DriveInfo(Path.GetPathRoot(path)!).DriveType!=DriveType.Fixed||!File.Exists(path))continue;
            var file=Path.GetFileNameWithoutExtension(path);
            if(file.StartsWith("unins",StringComparison.OrdinalIgnoreCase)||file.Equals("CodexManager",StringComparison.OrdinalIgnoreCase))continue;
            var title=string.IsNullOrWhiteSpace(p.Name)?file:p.Name.Trim();
            result.Add(new(title[..Math.Min(36,title.Length)],path));
        }catch{}
        return result.OrderBy(x=>x.Name,StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    internal static List<LocalProgram> Scan(Target[] managed){
        var items=new List<LocalProgram>();
        foreach(var p in Process.GetProcesses())using(p)try{
            if(p.MainWindowHandle!=0&&p.MainModule?.FileName is string file)
                items.Add(new(p.ProcessName,file));
        }catch{}
        foreach(var hive in new[]{RegistryHive.CurrentUser,RegistryHive.LocalMachine})
        foreach(var view in new[]{RegistryView.Registry64,RegistryView.Registry32})try{
            using var key=RegistryKey.OpenBaseKey(hive,view);
            using var paths=key.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths");
            if(paths==null)continue;
            foreach(var n in paths.GetSubKeyNames())try{
                using var app=paths.OpenSubKey(n);
                if(app?.GetValue("") is string exe)items.Add(new(Path.GetFileNameWithoutExtension(n),exe));
            }catch{}
        }catch{}
        object? shell=null;
        try{
            shell=Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!);
            foreach(var folder in new[]{Environment.SpecialFolder.Programs,Environment.SpecialFolder.CommonPrograms,Environment.SpecialFolder.DesktopDirectory,Environment.SpecialFolder.CommonDesktopDirectory}){
                var dir=Environment.GetFolderPath(folder);
                if(string.IsNullOrEmpty(dir)||dir.StartsWith(@"\\")||!Directory.Exists(dir))continue;
                var opt=new EnumerationOptions{IgnoreInaccessible=true,RecurseSubdirectories=folder is Environment.SpecialFolder.Programs or Environment.SpecialFolder.CommonPrograms,AttributesToSkip=FileAttributes.ReparsePoint};
                foreach(var link in Directory.EnumerateFiles(dir,"*.lnk",opt)){
                    object? shortcut=null;
                    try{
                        shortcut=((dynamic)shell!).CreateShortcut(link);
                        string file=((dynamic)shortcut).TargetPath;
                        if(!string.IsNullOrWhiteSpace(file)&&string.IsNullOrEmpty((string)((dynamic)shortcut).Arguments))
                            items.Add(new(Path.GetFileNameWithoutExtension(link),file));
                    }catch{}finally{if(shortcut!=null)Marshal.ReleaseComObject(shortcut);}
                }
            }
        }catch{}finally{if(shell!=null)Marshal.ReleaseComObject(shell);}
        return Collect(items,managed);
    }
}
public partial class Shell {
    void ScanApps(){
        Modal(L("扫描本地应用","Scan local apps"));
        var field=Field("");var status=T("",12.5,Soft,450,true);var rows=V();
        var items=new List<LocalProgram>();bool scanning=false;
        void Filter(){
            rows.Children.Clear();var term=field.Text.Trim();
            var visible=items.Where(x=>x.Name.Contains(term,StringComparison.OrdinalIgnoreCase)||x.File.Contains(term,StringComparison.OrdinalIgnoreCase)).ToList();
            status.Text=L($"已找到 {items.Count} 个可添加程序 · 匹配 {visible.Count} 个",$"{items.Count} available · {visible.Count} matches");
            foreach(var app in visible){
                var b=Hit(Pair(V(T(app.Name,14,Ink,550),T(app.File,12,Soft)),I("ChevronRight",16,Blue)),()=>EditApp(null,app),Back,12,54,12,null,app.File);
                b.HorizontalContentAlignment=HorizontalAlignment.Stretch;rows.Children.Add(b.Space(b:5));
            }
        }
        async Task Read(){
            if(scanning)return;scanning=true;
            status.Text=L("正在读取本机程序…","Scanning local apps…");
            var managed=vm.C.Apps.ToArray();
            try{
                items=render?[new("Example",@"C:\Example\Example.exe")]:await Task.Run(()=>LocalPrograms.Scan(managed));
                if(status.IsLoaded||render)Filter();
            }catch{status.Text=L("扫描失败，可手动添加","Scan failed. Add manually.");}
            finally{scanning=false;}
        }
        Form.Children.Add(T(L("扫描运行窗口、注册表、开始菜单和桌面。只列出本地 EXE，排除已添加路径。请核对路径后保存。","Checks open windows, App Paths, Start menu and desktop. Review the local EXE before saving."),13,Soft,400,true));
        Form.Children.Add(Pair(field.Space(r:8),Btn(L("重新扫描","Rescan"),"ArrowSync",()=>_=Read(),plain:true)).Space(t:11));
        Form.Children.Add(status.Space(t:9,b:9));
        Form.Children.Add(new ScrollViewer{Content=rows,Height=compactHeight?207:310,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled});
        Form.Children.Add(Pair(T(L("按名称或路径搜索","Search name or path"),13,Soft),Btn(L("手动添加","Add manually"),"Folder",()=>EditApp(null),true)).Space(t:12));
        field.TextChanged+=(_,_)=>{if(!scanning)Filter();};
        field.Loaded+=async (_,_)=>{field.Focus();await Read();};
    }
}
