$ErrorActionPreference='Stop'
$errs=$null
$ast=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-MarkerDetail.ps1'),[ref]$null,[ref]$errs)
if($errs){throw 'Launcher parse errors'}
foreach($fn in 'Start-Stage','Cmd'){
    $found=@($ast.FindAll({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq $fn},$true))
    if($found.Count -ne 1){throw "Not exactly one $fn"}
    . ([scriptblock]::Create($found[0].Extent.Text))
}
$stage=[pscustomobject]@{Run='D:\dummy';Profile='D:\dummy\profile';Config='D:\dummy\mods.cfg';Game='D:\dummy\game';Exe='NEVER.exe'}
$Port=38469;$lim=[long]3;$VerifyOnly=$false;$LaunchApproved=$true;$dLabLease='offline-only'
$script:starts=0;$script:connected=0
function Assert-LEB052DLabIdle {if($args[0] -cne 'offline-only'){throw 'wrong lease'}}
function Test-Path {if($args[1] -like '*save'){return $script:mode -eq 'save'};return $true}
function Start-Sleep {throw 'No sleep in mock'}
function Listen {
    if($script:mode -eq 'occupied'){return [pscustomobject]@{OwningProcess=9000}}
    if($script:startedNow){return [pscustomobject]@{OwningProcess=if($script:mode -eq 'foreign'){9000}else{777}}}
}
function Log([string]$p){if($script:mode -eq 'mods' -and $p -match '2 enabled, 2 loaded'){return $false};return $true}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:starts++;$script:startedNow=$true
    if($FilePath -cne 'NEVER.exe' -or ($ArgumentList -contains '--load') -or !($ArgumentList -contains '--no-gpu') -or
       $ArgumentList[[Array]::IndexOf($ArgumentList,'--new-game')+1] -cne '"LEB QA Holy Farm Scout"' -or
       $env:LEB052_HOLYVOL_WATER_OPT -cne 'EXACT-HOLYFARM-AUTHORED-WATER-READ-ONLY' -or
       $env:LEB052_HOLYVOL_MARKER_DETAIL -cne 'EXACT-ENDPOINT-READ-ONLY' -or
       $env:LEB052_HOLYVOL_WATER_ROUTE -cne 'EXACT-NATIVE-VOLUNTEER-PLAN-ONLY'){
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
$VerifyOnly=$true;Check good 'No authorized HolyFarm';$VerifyOnly=$false
Check save 'Fresh authored start'
Check occupied 'D QA loopback port'
Check foreign 'Unexpected D QA native'
Check mods 'Unexpected D QA native'
Check limits 'HolyFarm child process failed CPU limits'
if($script:starts -ne 3 -or $script:connected){throw 'Invalid stage connected or launched'}
$script:startedNow=$false;$script:mode='good'
Start-Stage $stage
if($script:starts -ne 4 -or $script:connected -ne 1 -or $script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or
   [long]$script:owned.ProcessorAffinity -ne 3){throw 'Exact success path did not read back limits'}
'PASS: exact mocked authored boot/no GPU/owned port and refuse save/foreign port/limit/VerifyOnly'
$script:tcp='offline';$script:seq=0
$script:writer=[IO.StringWriter]::new()
$script:reader=[IO.StringReader]::new((@('{"id":"holy-water-1","ok":true}','{"id":"holy-water-2","ok":true}','{"id":"holy-water-3","ok":true}') -join [Environment]::NewLine))
$utf=[Text.UTF8Encoding]::new($false)
$script:responses=Join-Path 'D:\Kenshi-LEB-Test' ('EyeWater052-Mock-'+[Guid]::NewGuid()+'.jsonl')
function Reject([string]$cmd){try{$null=Cmd $cmd}catch{if($_.Exception.Message -like '*parameter*'){return};throw};throw 'unexpected prohibited command accepted'}
try{
    foreach($cmd in 'quicksave bad','order move 1 1','door open','tp 1 1','speed 1','step 999'){Reject $cmd}
    if($script:writer.ToString()){throw 'Forbidden command reached mocked writer'}
    foreach($cmd in 'speed 0','step 240','quit'){$null=Cmd $cmd}
    if((($script:writer.ToString().Trim() -split '\r?\n') -join ';') -cne 'holy-water-1 speed 0;holy-water-2 step 240;holy-water-3 quit'){throw 'wrong exact allowlist writes'}
    'PASS: actual Cmd allows native pause/fixed step/quit only'
}finally{
    Microsoft.PowerShell.Management\Remove-Item -LiteralPath $script:responses -ErrorAction SilentlyContinue
}
. ([scriptblock]::Create($ast.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Volunteer-Status'},$true).Extent.Text))
$pass='mod: HOLYVOL_ROUTE052_END pass=True actor=31.2 nativeTwoLegPlanOnly=True walked=False pickupAuthorized=False readOnly=True'
if((Volunteer-Status $true @($pass)) -cne 'native-volunteer-two-leg-plan-only'){throw 'exact plan receipt refused'}
foreach($rows in @(@(),@($pass,$pass),@('HOLYVOL_WATER052_END discovery=True transfer=False'),@($pass.Replace('31.2','none')), @($pass.Replace('walked=False','walked=True')))){
    if((Volunteer-Status $true $rows) -cne 'native-negative'){throw 'false plan accepted'}
}
if((Volunteer-Status $false @($pass)) -cne 'native-negative'){throw 'unarmed plan accepted'}
'PASS: exact unique native plan-only receipt, negative missing/duplicate/unarmed/false-walking controls'
. ([scriptblock]::Create($ast.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Marker-Status'},$true).Extent.Text))
$well='mod: HOLYVOL_MARKER052 {"tick":1,"actor":"31.2","site":"24.25:2948-Newwworld-INGAME","record":"1921-gamedata.base","nodeCount":8,"rawSurface":{},"center":{},"raw":{},"routeGateUnchanged":true,"readOnly":true}'
$farm='mod: HOLYVOL_MARKER052 {"tick":1,"actor":"31.2","site":"24.25:2745-Newwworld-INGAME","record":"40548-small_changes_otto.mod","nodeCount":0,"rawSurface":{},"center":{},"raw":{},"routeGateUnchanged":true,"readOnly":true}'
if((Marker-Status $true @($well,$farm)).Count -ne 1){throw 'exact matched marker pair rejected'}
foreach($rows in @(@(),@($well),@($well,$well,$farm),@($well,$farm.Replace('31.2','31.3')),@($well,$farm.Replace('"nodeCount":0','"nodeCount":1')),@($well,$farm.Replace('"routeGateUnchanged":true','"routeGateUnchanged":false')))){
    if((Marker-Status $true $rows).Count -ne 0){throw 'false marker pair'}
}
if((Marker-Status $false @($well,$farm)).Count -ne 0){throw 'unarmed marker pair'}
'PASS: exact paired endpoint diagnostics, negative duplicate/foreign generation/wrong node count/relaxed gate/unarmed controls'
