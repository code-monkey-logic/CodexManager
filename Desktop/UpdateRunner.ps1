$ErrorActionPreference='Stop'

function Start-ManagerBuild([string]$File,[string]$ReadyEvent){
    $start=New-Object System.Diagnostics.ProcessStartInfo
    $start.FileName=$File
    $start.WorkingDirectory=[IO.Path]::GetDirectoryName($File)
    $start.UseShellExecute=$false
    $start.EnvironmentVariables['CM_READY']=$ReadyEvent
    return [Diagnostics.Process]::Start($start)
}

function Invoke-ManagerUpgrade([string]$Target,[string]$Source,[string]$Expected,[string]$Settings,[int]$Timeout=45000){
    $backup=$Target+'.bak'
    $configBackup=$Settings+'.before-update'
    $hasSettings=[IO.File]::Exists($Settings)
    $sha=[Security.Cryptography.SHA256]::Create()
    $stream=[IO.File]::OpenRead($Source)
    try { $actual=[BitConverter]::ToString($sha.ComputeHash($stream)).Replace('-','') }
    finally { $stream.Dispose(); $sha.Dispose() }
    if($actual -ne $Expected){throw 'Checksum mismatch'}
    if($hasSettings){[IO.File]::Copy($Settings,$configBackup,$true)}
    $name='Local\CodexManager.Ready.'+[Guid]::NewGuid().ToString('N')
    $signal=New-Object Threading.EventWaitHandle($false,[Threading.EventResetMode]::ManualReset,$name)
    try {
        [IO.File]::Replace($Source,$Target,$backup)
        $child=$null
        try {
            $child=Start-ManagerBuild $Target $name
            $clock=[Diagnostics.Stopwatch]::StartNew()
            while($clock.ElapsedMilliseconds -lt $Timeout){
                if($signal.WaitOne(100)){return 'Ready'}
                if($child.HasExited){break}
            }
            if(!$child.HasExited){return 'Pending'}
        } catch {
            if($child -and !$child.HasExited){throw}
        }
        [IO.File]::Replace($backup,$Target,$Source)
        if($hasSettings){
            $restore=$Settings+'.'+[Guid]::NewGuid().ToString('N')+'.tmp'
            [IO.File]::Copy($configBackup,$restore)
            if([IO.File]::Exists($Settings)){[IO.File]::Replace($restore,$Settings,$Settings+'.failed-update')}
            else{[IO.File]::Move($restore,$Settings)}
        }
        $null=Start-ManagerBuild $Target ''
        return 'RolledBack'
    } finally { $signal.Dispose() }
}

# Run after the original manager exits.
try {
    $old=Get-Process -Id $env:CM_PID -ErrorAction SilentlyContinue
    if($old -and !$old.WaitForExit(30000)){throw 'Exit timeout'}
    $result=Invoke-ManagerUpgrade $env:CM_TARGET $env:CM_SRC $env:CM_HASH $env:CM_SETTINGS
    if($result -ne 'Ready'){
        Add-Type -AssemblyName PresentationFramework
        $message=if($result -eq 'Pending'){$env:CM_PENDING}else{$env:CM_RESTORED}
        [System.Windows.MessageBox]::Show($message,'Codex Manager')
    }
} catch {
    Add-Type -AssemblyName PresentationFramework
    [System.Windows.MessageBox]::Show($_.Exception.Message,$env:CM_FAILURE)
    exit 1
}
