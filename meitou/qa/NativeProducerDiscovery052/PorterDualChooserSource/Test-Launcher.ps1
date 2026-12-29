$ErrorActionPreference='Stop'
$errs=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Isolated.ps1'),[ref]$null,[ref]$errs)
if($errs){throw 'Launcher parse errors'}
foreach($fn in 'Start-Stage','Cmd'){
    $found=@($ast.FindAll({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $fn},$true))
    if($found.Count -ne 1){throw "Not exactly one $fn"}
    . ([scriptblock]::Create($found[0].Extent.Text))
}
$stage=[pscustomobject]@{Run='D:\dummy';Profile='D:\dummy\profile';Config='D:\dummy\mods.cfg';Game='D:\dummy\game';Exe='NEVER.exe'}
$Port=38471;$lim=[long]3;$VerifyOnly=$false;$LaunchApproved=$true;$dLabLease='offline-only'
$script:starts=0;$script:connected=0
function Assert-LEB052DLabIdle {if($args[0] -cne 'offline-only'){throw 'wrong lease'}}
function Test-Path {if($args[1] -like '*save'){return $script:mode -eq 'save'};return $true}
function Start-Sleep {throw 'No sleep in mock'}
function Listen {
    if($script:mode -eq 'occupied'){return [pscustomobject]@{OwningProcess=9000}}
    if($script:startedNow){return [pscustomobject]@{OwningProcess=if($script:mode -eq 'foreign'){9000}else{777}}}
}
function Log([string]$p){if($script:mode -eq 'mods' -and $p -match '3 enabled, 3 loaded'){return $false};return $true}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:starts++;$script:startedNow=$true
    if($FilePath -cne 'NEVER.exe' -or ($ArgumentList -contains '--load') -or !($ArgumentList -contains '--no-gpu') -or
       $ArgumentList[[Array]::IndexOf($ArgumentList,'--new-game')+1] -cne '"LEB QA City Porter Dual Scout"' -or
       $env:LEB052_PORTERDUAL_CHOOSER_OPT -cne 'EXACT-AUTHORED-DUAL-PORTER-NO-CUSTODY'){
        throw 'wrong exact authored startup'
    }
    $proc=[pscustomobject]@{Id=777;HasExited=$false;ProcessorAffinity=[IntPtr]0}
    if($script:mode -eq 'limits'){
        $proc|Add-Member -MemberType ScriptProperty -Name PriorityClass -Value {[Diagnostics.ProcessPriorityClass]::Normal} -SecondValue {param($value)}
    }else{
        $proc|Add-Member -NotePropertyName PriorityClass -NotePropertyValue ([Diagnostics.ProcessPriorityClass]::Normal)
    }
    return $proc
}
function Connect-Control {$script:connected++}
function Check([string]$mode,[string]$want){
    $script:startedNow=$false;$script:mode=$mode
    try{Start-Stage $stage}catch{if($_.Exception.Message -like "$want*"){return};throw};throw 'Expected refusal'
}
$VerifyOnly=$true;Check good 'No authorized CityPorter';$VerifyOnly=$false
Check save 'Fresh authored start'
Check occupied 'D QA loopback port'
Check foreign 'Unexpected D QA native'
Check mods 'Unexpected D QA native'
Check limits 'CityPorterDual child process failed CPU limits'
if($script:starts -ne 3 -or $script:connected){throw 'Invalid stage connected or launched'}
$script:startedNow=$false;$script:mode='good'
Start-Stage $stage
if($script:starts -ne 4 -or $script:connected -ne 1 -or $script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
   [long]$script:owned.ProcessorAffinity -ne 3){throw 'Exact success path did not read back limits'}
'PASS: exact mocked authored boot/no GPU/owned port and refuse save/foreign port/limit/VerifyOnly'
$script:tcp='offline';$script:seq=0
$script:writer=[IO.StringWriter]::new()
$script:reader=[IO.StringReader]::new((@('{"id":"porter-dual-1","ok":true}','{"id":"porter-dual-2","ok":true}','{"id":"porter-dual-3","ok":true}') -join [Environment]::NewLine))
$utf=[Text.UTF8Encoding]::new($false)
$script:responses=Join-Path 'D:\Kenshi-LEB-Test' ('EyeWater052-Mock-'+[Guid]::NewGuid()+'.jsonl')
function Reject([string]$cmd){try{$null=Cmd $cmd}catch{if($_.Exception.Message -like '*parameter*'){return};throw};throw 'unexpected prohibited command accepted'}
try{
    foreach($cmd in 'quicksave bad','order move 1 1','door open','tp 1 1','speed 1','step 999'){Reject $cmd}
    if($script:writer.ToString()){throw 'Forbidden command reached mocked writer'}
    foreach($cmd in 'speed 0','step 240','quit'){$null=Cmd $cmd}
    if((($script:writer.ToString().Trim() -split '\r?\n') -join ';') -cne 'porter-dual-1 speed 0;porter-dual-2 step 240;porter-dual-3 quit'){throw 'wrong exact allowlist writes'}
    'PASS: actual Cmd allows native pause/fixed step/quit only'
}finally{
    Microsoft.PowerShell.Management\Remove-Item -LiteralPath $script:responses -ErrorAction SilentlyContinue
}
. ([scriptblock]::Create($ast.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Volunteer-Status'},$true).Extent.Text))
$pass=@(
 'mod: PORTERDUAL052_OFFER tick=10 actor=31.2 nonce=1 slot=0 sku=native-record stock=1 expires=610'
 'mod: PORTERDUAL052_START tick=11 actor=31.2 nonce=1 nativeCallback=True holdPending=True'
 'mod: PORTERDUAL052_HOLD tick=11 actor=31.2 nonce=1 nativeHeld=True chooserAccepted=True'
 'mod: PORTERDUAL052_NATIVE_END tick=13 actor=31.2 nonce=1 reason=Displaced'
 'mod: PORTERDUAL052_END pass=True tick=13 actor=31.2 nonce=1 reason=native-chooser-start-hold-end-no-custody nativeChooserOnly=True custody=False stockMutation=False'
)
if((Volunteer-Status $true $pass) -cne 'native-chooser-hold-end-no-custody'){throw 'exact native trace refused'}
foreach($rows in @(@(),@($pass[1..4]),@($pass[0],$pass[0],$pass[1..4]),@($pass[0..1],$pass[2].Replace('nativeHeld=True','nativeHeld=False'),$pass[3..4]),@($pass[0..3],$pass[4].Replace('nonce=1','nonce=2')))){
    if((Volunteer-Status $true $rows) -cne 'native-negative'){throw 'false trace accepted'}
}
if((Volunteer-Status $false $pass) -cne 'native-negative'){throw 'unarmed trace accepted'}
'PASS: exact distinct native Offer/Start/Hold/End receipt and negative false-hold/foreign nonce/unarmed controls'
. ([scriptblock]::Create($ast.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Dual-Status'},$true).Extent.Text))
$dual=@(
 'mod: PORTERDUAL052_VIRGIN tick=1 stock=0 input=0'
 'mod: PORTERDUAL052_MINER tick=3 actor=30.1 nativeOperate=True'
 'mod: PORTERDUAL052_STOCK tick=9 miner=30.1 stock=1 existingNativeOutput=True'
)+$pass
if((Dual-Status $true $dual) -cne 'native-chooser-hold-end-no-custody'){throw 'exact dedicated-role receipt rejected'}
foreach($rows in @(@(),@($dual[1..7]),@($dual[0..1],$dual[2].Replace('30.1','30.2'),$dual[3..7]),
    @($dual[0..2],($dual[3..7]|ForEach-Object {$_.Replace('31.2','30.1')})),@($dual[0..1],$dual[2].Replace('stock=1','stock=0'),$dual[3..7]))){
    if((Dual-Status $true $rows) -cne 'native-negative'){throw 'false dual role trace'}
}
if((Dual-Status $false $dual) -cne 'native-negative'){throw 'unarmed dual trace'}
'PASS: exact distinct miner -> nonzero physical source -> different porter receipt, wrong/same-generation/zero-stock controls refused'
