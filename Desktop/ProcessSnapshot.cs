using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.ComponentModel;
using System.Text;

namespace Manager;
internal readonly record struct AppProcess(int Id,int Parent,string Name,string Path);
internal static class ProcessSnapshot {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Entry32 {
        public uint Size,Usage,Id;
        public UIntPtr Heap;
        public uint Module,Threads,Parent;
        public int Priority;
        public uint Flags;
        [MarshalAs(UnmanagedType.ByValTStr,SizeConst=260)] public string Name;
    }
    [DllImport("kernel32.dll",SetLastError=true)]
    static extern SafeFileHandle CreateToolhelp32Snapshot(uint flags,uint id);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool Process32FirstW(SafeFileHandle snapshot,ref Entry32 entry);
    [DllImport("kernel32.dll",SetLastError=true,ExactSpelling=true)]
    static extern bool Process32NextW(SafeFileHandle snapshot,ref Entry32 entry);
    [DllImport("kernel32.dll")]
    static extern bool ProcessIdToSessionId(uint pid,out uint session);
    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(uint access,bool inherit,uint id);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true)]
    static extern bool QueryFullProcessImageNameW(SafeProcessHandle process,uint flags,StringBuilder buffer,ref int size);
    static string ImagePath(uint id){
        using var handle=OpenProcess(0x1000,false,id);
        if(handle.IsInvalid)return "";
        var buffer=new StringBuilder(1024);int size=buffer.Capacity;
        return QueryFullProcessImageNameW(handle,0,buffer,ref size)?buffer.ToString():"";
    }
    internal static List<AppProcess> Read(Config cfg,out Dictionary<int,string> proxies){
        var files=cfg.Apps.Where(a=>a.Id!="codex").Select(a=>Path.GetFileName(a.File)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        proxies=new();
        var matches=new List<AppProcess>();
        using var snapshot=CreateToolhelp32Snapshot(2,0);
        if(snapshot.IsInvalid)throw new Win32Exception(Marshal.GetLastWin32Error());
        if(!ProcessIdToSessionId((uint)Environment.ProcessId,out var session))throw new IOException();
        var entry=new Entry32{Size=(uint)Marshal.SizeOf<Entry32>()};
        if(!Process32FirstW(snapshot,ref entry))throw new Win32Exception(Marshal.GetLastWin32Error());
        do{
            // A service can own a local proxy even when it runs in another session.
            if(ProxyDiscovery.Family(entry.Name) is string family)proxies[(int)entry.Id]=family;
            bool path=files.Contains(entry.Name);
            var name=entry.Name.ToLowerInvariant();
            if(!path&&name is not ("chatgpt.exe" or "codex.exe" or "v2rayn.exe"))continue;
            if(ProcessIdToSessionId(entry.Id,out var owner)&&owner==session)
                matches.Add(new((int)entry.Id,(int)entry.Parent,name,path?ImagePath(entry.Id):""));
        }while(Process32NextW(snapshot,ref entry));
        int error=Marshal.GetLastWin32Error();
        if(error!=18)throw new Win32Exception(error);
        return matches;
    }
}
