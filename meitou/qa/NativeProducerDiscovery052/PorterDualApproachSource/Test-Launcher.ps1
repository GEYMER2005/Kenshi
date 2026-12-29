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
$Port=38473;$lim=[long]3;$VerifyOnly=$false;$LaunchApproved=$true;$dLabLease='offline-only'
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
       $env:LEB052_PORTERDUAL_APPROACH_OPT -cne 'EXACT-AUTHORED-DUAL-PORTER-EMPTY-APPROACH'){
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
Check limits 'CityPorterApproach child process failed CPU limits'
if($script:starts -ne 3 -or $script:connected){throw 'Invalid stage connected or launched'}
$script:startedNow=$false;$script:mode='good'
Start-Stage $stage
if($script:starts -ne 4 -or $script:connected -ne 1 -or $script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
   [long]$script:owned.ProcessorAffinity -ne 3){throw 'Exact success path did not read back limits'}
'PASS: exact mocked authored boot/no GPU/owned port and refuse save/foreign port/limit/VerifyOnly'
$script:tcp='offline';$script:seq=0
$script:writer=[IO.StringWriter]::new()
$script:reader=[IO.StringReader]::new((@('{"id":"porter-approach-1","ok":true}','{"id":"porter-approach-2","ok":true}','{"id":"porter-approach-3","ok":true}') -join [Environment]::NewLine))
$utf=[Text.UTF8Encoding]::new($false)
$script:responses=Join-Path 'D:\Kenshi-LEB-Test' ('EyeWater052-Mock-'+[Guid]::NewGuid()+'.jsonl')
function Reject([string]$cmd){try{$null=Cmd $cmd}catch{if($_.Exception.Message -like '*parameter*'){return};throw};throw 'unexpected prohibited command accepted'}
try{
    foreach($cmd in 'quicksave bad','order move 1 1','door open','tp 1 1','speed 1','step 999'){Reject $cmd}
    if($script:writer.ToString()){throw 'Forbidden command reached mocked writer'}
    foreach($cmd in 'speed 0','step 240','quit'){$null=Cmd $cmd}
    if((($script:writer.ToString().Trim() -split '\r?\n') -join ';') -cne 'porter-approach-1 speed 0;porter-approach-2 step 240;porter-approach-3 quit'){throw 'wrong exact allowlist writes'}
    'PASS: actual Cmd allows native pause/fixed step/quit only'
}finally{
    Microsoft.PowerShell.Management\Remove-Item -LiteralPath $script:responses -ErrorAction SilentlyContinue
}
. ([scriptblock]::Create($ast.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Dual-Status'},$true).Extent.Text))
$pass=@(
 'mod: PORTERAPPROACH052_VIRGIN tick=1 stock=0 input=0'
 'mod: PORTERAPPROACH052_MINER tick=3 actor=30.1 nativeOperate=True'
 'mod: PORTERAPPROACH052_STOCK tick=9 miner=30.1 stock=1 existingNativeOutput=True'
 'mod: PORTERAPPROACH052_OFFER tick=10 actor=31.2 nonce=1 slot=0 sku=native-record stock=1 expires=610'
 'mod: PORTERAPPROACH052_START tick=11 actor=31.2 nonce=1 nativeCallback=True holdPending=True'
 'mod: PORTERAPPROACH052_HOLD tick=11 actor=31.2 nonce=1 nativeHeld=True chooserAccepted=True'
 'mod: PORTERAPPROACH052_DONOR_REQUEST tick=12 actor=31.2 site=44.11:18205503-LEBCityPorterDual052QA-INGAME from=<1 2 3> to=<101 2 3>'
 'mod: PORTERAPPROACH052_DONOR_PATH tick=13 actor=31.2 site=44.11:18205503-LEBCityPorterDual052QA-INGAME complete=True exact=True'
 'mod: PORTERAPPROACH052_WALK tick=13 actor=31.2 site=44.11:18205503-LEBCityPorterDual052QA-INGAME nativeGoal=True empty=True'
 'mod: PORTERAPPROACH052_DONOR_ARRIVAL tick=30 actor=31.2 site=44.11:18205503-LEBCityPorterDual052QA-INGAME movedFrames=10 from=<1 2 3> actual=<101 2 3> nativeContact=True empty=True'
 'mod: PORTERAPPROACH052_RECIPIENT_PLAN tick=31 actor=31.2 site=44.11:18205504-LEBCityPorterDual052QA-INGAME from=<101 2 3> to=<241 2 3> complete=True walked=False pickup=False'
 'mod: PORTERAPPROACH052_APPROACH_COMPLETE tick=31 actor=31.2 nonce=1 donorWalked=True recipientPlanOnly=True cargo=False'
 'mod: PORTERAPPROACH052_NATIVE_END tick=40 actor=31.2 nonce=1 reason=Displaced'
 'mod: PORTERAPPROACH052_END pass=True tick=40 actor=31.2 nonce=1 reason=native-donor-walk-contact-recipient-plan-no-custody nativeOwnedApproach=True custody=False stockMutation=False'
)
if((Dual-Status $true $pass) -cne 'native-donor-walk-recipient-plan-no-custody'){throw 'exact native approach trace refused'}
foreach($rows in @(@(),@($pass[1..13]),@($pass[0..6],$pass[8..13]),@($pass[0..1],$pass[2].Replace('30.1','30.2'),$pass[3..13]),
    @($pass[0..2],($pass[3..13]|ForEach-Object {$_.Replace('31.2','30.1')})),@($pass[0..6],$pass[7].Replace('exact=True','exact=False'),$pass[8..13]),
    @($pass[0..8],$pass[9].Replace('movedFrames=10','movedFrames=1'),$pass[10..13]),
    @($pass[0..8],$pass[9].Replace('nativeContact=True','nativeContact=False'),$pass[10..13]),
    @($pass[0..9],$pass[10].Replace('walked=False','walked=True'),$pass[11..13]),
    @($pass[0..9],$pass[10].Replace('pickup=False','pickup=True'),$pass[11..13]),
    @($pass[0..12],$pass[13].Replace('nonce=1','nonce=2')))){
    if((Dual-Status $true $rows) -cne 'native-negative'){throw 'false approach trace'}
}
if((Dual-Status $false $pass) -cne 'native-negative'){throw 'unarmed approach trace'}
'PASS: exact distinct miner + held porter, complete donor path/native walk+contact, recipient plan only; reject omitted/partial/one-frame/foreign/recipient-walk/pickup traces'
