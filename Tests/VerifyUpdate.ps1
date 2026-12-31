$ErrorActionPreference='Stop'
$root=Join-Path ([IO.Path]::GetTempPath()) ('Manager-update-'+[guid]::NewGuid().ToString('N'))
$null=New-Item -ItemType Directory -Path $root
$module=[IO.File]::ReadAllText((Join-Path $PSScriptRoot '..\Desktop\UpdateRunner.ps1'))
. ([scriptblock]::Create($module.Substring(0,$module.IndexOf('# Run after'))))
$code=@"
using System;
using System.IO;
using System.Threading;
class TestBuild {
    public static void Main(){
        var folder=AppDomain.CurrentDomain.BaseDirectory;
        var mode=File.ReadAllText(Path.Combine(folder,"mode.txt"));
        var ready=Environment.GetEnvironmentVariable("CM_READY");
        if(String.IsNullOrEmpty(ready)){File.WriteAllText(Path.Combine(folder,"prior.txt"),"ok");return;}
        if(mode=="Pending"){Thread.Sleep(2000);return;}
        if(mode=="RolledBack"){File.WriteAllText(Path.Combine(folder,"settings.json"),"broken");return;}
        using(var handle=EventWaitHandle.OpenExisting(ready))handle.Set();
    }
}
"@
Add-Type -TypeDefinition $code -OutputAssembly "$root\fake.exe" -OutputType WindowsApplication
foreach($mode in 'Ready','RolledBack','Pending','Mismatch'){
    $dir=(New-Item -ItemType Directory -Path "$root\$mode").FullName
    $target="$dir\CodexManager.exe"
    $source="$dir\payload.download"
    $cfg="$dir\settings.json"
    Copy-Item "$root\fake.exe" $target
    Copy-Item "$root\fake.exe" $source
    [IO.File]::AppendAllText($source,'new')
    $old=(Get-FileHash $target).Hash
    $hash=(Get-FileHash $source).Hash
    [IO.File]::WriteAllText("$dir\mode.txt",$mode)
    [IO.File]::WriteAllText($cfg,'original')
    if($mode -eq 'Mismatch'){
        try{Invoke-ManagerUpgrade $target $source $old $cfg 500;throw 'Hash check bypassed'}
        catch{if($_.Exception.Message -ne 'Checksum mismatch'){throw}}
        if((Get-FileHash $target).Hash -ne $old){throw 'Bad swap'}
    }else{
        $timeout=if($mode -eq 'Pending'){300}else{6000}
        $outcome=Invoke-ManagerUpgrade $target $source $hash $cfg $timeout
        if($outcome -ne $mode){throw "$mode returned $outcome"}
        if($mode -eq 'RolledBack'){
            for($n=0;$n -lt 40 -and !(Test-Path "$dir\prior.txt");$n++){Start-Sleep -Milliseconds 100}
            if(!(Test-Path "$dir\prior.txt") -or (Get-FileHash $target).Hash -ne $old){throw 'Prior build not restored'}
        }elseif((Get-FileHash $target).Hash -ne $hash -or (Get-FileHash "$target.bak").Hash -ne $old){throw 'Build mismatch'}
        if([IO.File]::ReadAllText($cfg) -ne 'original'){throw 'Settings mismatch'}
    }
    "PASS $mode"
}
