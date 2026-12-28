# One Windows session-wide lease for the exact independent D game lab.
# Do not call Enter for PrepareOnly. Never use this for ordinary profiles.
function Get-LEB052MutexAttempt([Threading.Mutex]$Mutex){
    try{
        return [pscustomobject]@{Acquired=$Mutex.WaitOne(0);Abandoned=$false}
    }catch{
        $why=$_.Exception
        while($why -and $why -isnot [Threading.AbandonedMutexException]){$why=$why.InnerException}
        if(!$why){throw}
        # WaitOne grants this thread ownership on AbandonedMutexException.
        return [pscustomobject]@{Acquired=$true;Abandoned=$true}
    }
}
function Enter-LEB052DLabSlot([string]$LabRoot){
    $canonical='D:\Kenshi-LEB-Test'
    if(![IO.Path]::IsPathFullyQualified($LabRoot) -or
       [IO.Path]::TrimEndingDirectorySeparator([IO.Path]::GetFullPath($LabRoot)) -ine $canonical){
        throw 'This lease is only for the exact independent D QA lab.'
    }
    $item=Get-Item -LiteralPath $canonical -Force
    if(!$item.PSIsContainer -or $item.FullName -ine $canonical -or
       ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        throw 'Redirected or invalid independent D lab root.'
    }
    $mutex=[Threading.Mutex]::new($false,'Local\KenshiLEBDQA052Exclusive')
    $attempt=$null
    try{
        $attempt=Get-LEB052MutexAttempt $mutex
        if(!$attempt.Acquired){throw 'The independent D QA slot is occupied. No client was started or stopped.'}
        return [pscustomobject]@{Root=$canonical;Mutex=$mutex;Abandoned=$attempt.Abandoned}
    }finally{
        if(!$attempt -or !$attempt.Acquired){$mutex.Dispose()}
    }
}
function Assert-LEB052DLabIdle($Lease){
    if(!$Lease){throw 'Missing the independent D QA slot lease.'}
    # Covers older/manual orphaned clients too; examine only process name and
    # executable path. Do not query command lines, users, or ordinary sessions.
    foreach($p in Get-Process -Name MeitouClient,kenshi_x64 -ErrorAction SilentlyContinue){
        try{$path=$p.Path}catch{continue}
        if($path -and $path.StartsWith($Lease.Root+'\',[StringComparison]::OrdinalIgnoreCase)){
            throw 'An existing D lab game client is still running. No process was stopped.'
        }
    }
}
function Stop-LEB052OwnedDChild($Lease,[Diagnostics.Process]$Child,[string]$ExpectedExecutable){
    if(!$Child -or $Child.HasExited){return}
    if(!$Lease -or ![IO.Path]::IsPathFullyQualified($ExpectedExecutable)){
        throw 'Refusing to stop a child without an exact owned D executable.'
    }
    $expected=[IO.Path]::GetFullPath($ExpectedExecutable)
    if(!$expected.StartsWith($Lease.Root+'\',[StringComparison]::OrdinalIgnoreCase) -or
       [IO.Path]::GetFileName($expected) -ine 'MeitouClient.exe'){
        throw 'Refusing to stop a process outside the exact independent D client scope.'
    }
    try{$actual=$Child.MainModule.FileName}catch{if($Child.HasExited){return};throw}
    if($actual -ine $expected){throw 'Owned process executable did not match; no process was stopped.'}
    # Use the exact handle returned by Start-Process, not a new PID lookup.
    try{$Child.Kill()}catch{if(!$Child.HasExited){throw}}
    if(!$Child.WaitForExit(10000)){throw 'The exact owned D child did not exit; leaving the D slot guarded.'}
}
function Exit-LEB052DLabSlot($Lease,[Diagnostics.Process]$OwnedChild){
    if(!$Lease){return}
    if($OwnedChild -and !$OwnedChild.HasExited){
        throw 'The D QA slot is not being released while its owned child still runs.'
    }
    try{$Lease.Mutex.ReleaseMutex()}finally{$Lease.Mutex.Dispose()}
}
