$ErrorActionPreference='Stop'
$errs=$null
$a=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Annex.ps1'),[ref]$null,[ref]$errs)
if($errs){throw 'Runner parse errors'}
$f=@($a.FindAll({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Start-Stage'},$true))
if($f.Count -ne 1 -or $f[0].Extent.Text -match 'CohortOnly|PortalDiagnostic|--new-game|function Start-Stage.*function Start-Stage'){throw 'Not one clean load-only function'}
. ([scriptblock]::Create($f[0].Extent.Text))
$Port=38459;$lim=[long]3;$LaunchApproved=$true;$PrepareOnly=$false;$dLabLease='offline-only'
$stage=[pscustomobject]@{Name='annex';Run='D:\dummy';Profile='D:\dummy\profile';Slot='D:\dummy\save';Config='D:\dummy\mods.cfg';Game='D:\dummy\game';Exe='NEVER.exe'}
$script:starts=0;$script:connected=0;$script:mode='good'
function Assert-LEB052DLabIdle {if($args[0] -cne 'offline-only'){throw 'Wrong lease'}}
function Test-Path {return $true}
function Start-Sleep {throw 'No sleep in offline mock'}
function Listen {
    if($script:mode -eq 'occupied'){return [pscustomobject]@{OwningProcess=9000}}
    if($script:startedNow){return [pscustomobject]@{OwningProcess=if($script:mode -eq 'wrongport'){9000}else{777}}}
}
function Log([string]$p){if($script:mode -eq 'badmod' -and $p -match 'enabled, 2 loaded'){return $false};return $true}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:starts++;$script:startedNow=$true
    if($stage.Receipt -and ($RedirectStandardOutput -cne (Join-Path $stage.Receipt 'stdout.txt') -or
       $RedirectStandardError -cne (Join-Path $stage.Receipt 'stderr.txt') -or
       $WorkingDirectory -cne $stage.Profile -or $env:MEITOU_LOG_NAME -cne 'npc-freight-annex-cache-receipt.log')){throw 'Cached branch could overwrite original logs'}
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
foreach($stageName in 'annex'){
    $stage.Name=$stageName;$script:startedNow=$false;$script:mode='good'
    Start-Stage $stage
    if($script:owned.PriorityClass -ne [Diagnostics.ProcessPriorityClass]::Idle -or [long]$script:owned.ProcessorAffinity -ne 3){throw 'Expected CPU/priority readback'}
}
if($script:starts -ne 4 -or $script:connected -ne 1){throw 'Exact both-phase boot failed'}
'PASS: singleton AST; intercepted actual Start-Stage in annex phase, exact load/package/ownership/limits and four fail-closed paths; no process or sockets.'


$cmdNode=$a.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Cmd'},$true)
. ([scriptblock]::Create($cmdNode.Extent.Text))
$script:tcp='offline';$script:seq=0
$script:writer=[IO.StringWriter]::new()
$script:reader=[IO.StringReader]::new((@('{"id":"flour-1","ok":true}','{"id":"flour-2","ok":true}','{"id":"flour-3","ok":true}') -join [Environment]::NewLine))
$utf=[Text.UTF8Encoding]::new($false)
$script:responses=Join-Path 'D:\Kenshi-LEB-Test' ('NpcAnnex052-Offline-'+[Guid]::NewGuid()+'.jsonl')
function Reject([string]$cmd){try{$null=Cmd $cmd}catch{if($_.Exception.Message -like '*parameter*'){return};throw};throw 'unexpected prohibited command accepted'}
try{
    foreach($cmd in 'quicksave Bridge-QA-Freight052-PostMotion','order move 1 1','door open','tp 1 1','speed 1','step 999'){Reject $cmd}
    if($script:writer.ToString()){throw 'Forbidden command reached mocked writer'}
    foreach($cmd in 'speed 0','step 120','quit'){$null=Cmd $cmd}
    if((($script:writer.ToString().Trim() -split '\r?\n') -join ';') -cne 'flour-1 speed 0;flour-2 step 120;flour-3 quit'){throw 'wrong exact allowlist writes'}
    'PASS: actual Cmd allows pause/fixed step/quit only; save/NPC/door/TP and wider ticks denied'
}finally{
    if(Test-Path -LiteralPath $script:responses){Remove-Item -LiteralPath $script:responses}
}
$manifestNode=$a.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Validate-AnnexManifest'},$true)
. ([scriptblock]::Create($manifestNode.Extent.Text))
$manifest=Get-Content 'D:\Kenshi-LEB-Test\NpcAnnex052-ReadOnly-Package-PacedApi11\game\mods\LEBNpcFreightCold052QA\meitou.json' -Raw
Validate-AnnexManifest $manifest
foreach($bad in @($manifest.Replace(':11',':"11"'),$manifest.Replace('"apiVersion":11,',''),$manifest.Replace('LebNpcFreightCold052.Probe','Wrong.Entry'))){
    $refused=$false
    try{Validate-AnnexManifest $bad}catch{if($_.Exception.Message -notlike 'Exact annex numeric API 11*'){throw};$refused=$true}
    if(!$refused){throw 'Runner accepted wrong preflight API contract'}
}
'PASS: exact real package API 11 preflight and numeric-string/absent/wrong-entry controls'

$stage|Add-Member -NotePropertyName Receipt -NotePropertyValue 'D:\dummy-cache-receipt'
$stage|Add-Member -NotePropertyName Cached -NotePropertyValue $true
$script:startedNow=$false;$script:mode='good'
Start-Stage $stage
if($script:connected -ne 2 -or $script:responses -cne 'D:\dummy-cache-receipt\control.jsonl'){throw 'Exact same-profile replay receipt isolation failed'}
$exact=$a.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Exact-NativeCacheStage'},$true)
. ([scriptblock]::Create($exact.Extent.Text))
$lab='D:\dummy-lab';$script:receiptExists=$false;$script:mkdir=0;$script:proofs=0
function Test-Path {return $script:receiptExists}
function Verify-SameProfile($s){
    $script:proofs++
    if($s.Run -cne 'D:\Kenshi-LEB-Test\NpcFreightCold052-Run-20261229-041232014-annex' -or
       $s.Slot -cne (Join-Path $s.Profile 'save\Bridge-QA-Freight052')){throw 'wrong exact cache fixture'}
}
function New-Item {
    param($ItemType,$Path)
    if($Path -cne 'D:\dummy-lab\NpcFreightCold052-CacheReplay-041232014' -or $ItemType -cne 'Directory'){throw 'wrong mocked receipt creation'}
    $script:mkdir++;$script:receiptExists=$true
}
$PrepareOnly=$true;$null=Exact-NativeCacheStage
if($script:mkdir -ne 0 -or $script:proofs -ne 1){throw 'cache prepare wrote receipt or skipped proof'}
$PrepareOnly=$false
$dLabLease=$null
try{$null=Exact-NativeCacheStage;throw 'Accepted missing D lease'}catch{if($_.Exception.Message -notlike 'No authorized D lease*'){throw}}
$dLabLease='offline-only'; $null=Exact-NativeCacheStage
if($script:mkdir -ne 1 -or $script:proofs -ne 3){throw 'wrong single live receipt call count'}
try{$null=Exact-NativeCacheStage;throw 'Accepted repeat attempt'}catch{if($_.Exception.Message -notlike '*already been attempted*'){throw}}
'PASS: exact cached same-profile dry no writes, absent lease refused, single receipt and original boot logs isolated'
$ExteriorOnly=$true;$UseExactNativeCache=$false;$PrepareOnly=$false
$stage.Name='exterior';$stage.Receipt=$null;$stage.Cached=$false
$script:startedNow=$false;$script:mode='good'
Start-Stage $stage
if($env:LEB052_NPC_COLD_PHASE -cne 'exterior'){throw 'Exterior package did not select the exclusive exterior observer phase'}
$stage.Name='annex'
try{Start-Stage $stage;throw 'Accepted annex stage under exterior only'}catch{if($_.Exception.Message -notlike 'Exact native load-only stage required*'){throw}}
'PASS: exact mocked exterior-only boot phase and mixed phase refusal'
$UseExactExteriorNativeCache=$true;$script:receiptExists=$false;$script:mkdir=0
function Verify-SameProfile($s){
    if($s.Name -cne 'exterior' -or
       $s.Run -cne 'D:\Kenshi-LEB-Test\NpcFreightCold052-Run-20261229-042337627-exterior' -or
       !$s.Cached -or $s.Receipt -cne 'D:\dummy-lab\NpcFreightCold052-ExteriorCacheReplay-042337627'){
        throw 'wrong exterior cache source or receipt'
    }
}
function New-Item {
    param($ItemType,$Path)
    if($Path -cne 'D:\dummy-lab\NpcFreightCold052-ExteriorCacheReplay-042337627' -or $ItemType -cne 'Directory'){throw 'wrong exterior receipt'}
    $script:mkdir++;$script:receiptExists=$true
}
$PrepareOnly=$true;$null=Exact-NativeCacheStage
if($script:mkdir){throw 'Exterior dry created receipt'}
$PrepareOnly=$false
$null=Exact-NativeCacheStage
try{$null=Exact-NativeCacheStage;throw 'Accepted repeat attempt'}catch{if($_.Exception.Message -notlike '*already been attempted*'){throw}}
if($script:mkdir -ne 1){throw 'Expected one exterior receipt'}
'PASS: exact distinct exterior-cache source/phase and receipt in actual stage mock'
$BakeryPortal=$true;$UseExactExteriorNativeCache=$false;$ExteriorOnly=$false
$stage.Name='bakery';$stage.Receipt=$null;$stage.Cached=$false
$script:startedNow=$false;$script:mode='good';$script:countChecked=$false
function Log([string]$p){
    if($p -match 'enabled, .* loaded'){
        if($p -cne '1 enabled, 1 loaded, 0 problems'){throw 'Bakery loaded wrong mod count'}
        $script:countChecked=$true
    }
    return $true
}
Start-Stage $stage
if(!$script:countChecked -or $env:LEB052_NPC_COLD_PHASE -cne 'bakery'){throw 'Wrong exact bakery-only boot selection'}
'PASS: exact mocked bakery boot, native load-only, single code mod, no data layer'
