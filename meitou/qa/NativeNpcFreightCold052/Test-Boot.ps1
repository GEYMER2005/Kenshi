$ErrorActionPreference='Stop'
$errs=$null
$a=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Isolated.ps1'),[ref]$null,[ref]$errs)
if($errs){throw 'Runner parse errors'}
$f=@($a.FindAll({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Start-Stage'},$true))
if($f.Count -ne 1 -or $f[0].Extent.Text -match 'CohortOnly|PortalDiagnostic|--new-game|function Start-Stage.*function Start-Stage'){throw 'Not one clean load-only function'}
. ([scriptblock]::Create($f[0].Extent.Text))
$Port=38459;$lim=[long]3;$LaunchApproved=$true;$PrepareOnly=$false;$dLabLease='offline-only'
$stage=[pscustomobject]@{Name='watch';Run='D:\dummy';Profile='D:\dummy\profile';Slot='D:\dummy\save';Config='D:\dummy\mods.cfg';Game='D:\dummy\game';Exe='NEVER.exe'}
$script:starts=0;$script:connected=0;$script:mode='good'
function Assert-LEB052DLabIdle {if($args[0] -cne 'offline-only'){throw 'Wrong lease'}}
function Test-Path {return $true}
function Start-Sleep {throw 'No sleep in offline mock'}
function Listen {
    if($script:mode -eq 'occupied'){return [pscustomobject]@{OwningProcess=9000}}
    if($script:startedNow){return [pscustomobject]@{OwningProcess=if($script:mode -eq 'wrongport'){9000}else{777}}}
}
function Log([string]$p){if($script:mode -eq 'badmod' -and $p -match 'enabled, 1 loaded'){return $false};return $true}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:starts++;$script:startedNow=$true
    if($FilePath -cne 'NEVER.exe' -or ($ArgumentList -contains '--new-game') -or
       $ArgumentList[[Array]::IndexOf($ArgumentList,'--load')+1] -cne '"D:\dummy\save"' -or
       $env:LEB052_NPC_COLD_PHASE -cne $stage.Name -or
       $env:LEB052_NPC_COLD_OPT -cne 'EXACT-QA-NPC-RUM-TWO-READ-ONLY'){throw 'Wrong command, phase or opt'}
    $proc=[pscustomobject]@{Id=777;HasExited=$false;ProcessorAffinity=[IntPtr]0}
    if($script:mode -eq 'badlimits'){
        $proc|Add-Member -MemberType ScriptProperty -Name PriorityClass -Value {[Diagnostics.ProcessPriorityClass]::Normal} -SecondValue {param($value)}
    }else{
        $proc|Add-Member -MemberType NoteProperty -Name PriorityClass -Value ([Diagnostics.ProcessPriorityClass]::Normal)
    }
    return $proc
}
function Connect-Control {$script:connected++}
function Check([string]$mode,[string]$want){
    $script:startedNow=$false;$script:mode=$mode
    try{Start-Stage $stage}catch{if($_.Exception.Message -like "$want*"){return};throw};throw 'Expected refusal'
}
$PrepareOnly=$true;Check good 'Native client launch forbidden';$PrepareOnly=$false
Check occupied 'D QA loopback port'
Check wrongport 'Unexpected D QA mod count'
Check badmod 'Unexpected D QA mod count'
Check badlimits 'D QA process failed Idle'
if($script:starts -ne 3 -or $script:connected -ne 0){throw 'Started or connected on incorrect branch'}
foreach($stageName in 'watch','cold'){
    $stage.Name=$stageName;$script:startedNow=$false;$script:mode='good'
    Start-Stage $stage
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne 3){throw 'Expected CPU/priority readback'}
}
if($script:starts -ne 5 -or $script:connected -ne 2){throw 'Exact both-phase boot failed'}
'PASS: singleton AST; intercepted actual Start-Stage in both phases, exact load/package/ownership/limits and four fail-closed paths; no process or sockets.'
