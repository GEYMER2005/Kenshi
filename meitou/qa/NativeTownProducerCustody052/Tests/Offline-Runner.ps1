param([string]$Source)
$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test'
$s=Get-Content -LiteralPath $Source -Raw
$e=$null;$t=$null;$ast=[System.Management.Automation.Language.Parser]::ParseInput($s,[ref]$t,[ref]$e)
if($e){throw $e}
$stageNode=$ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Stage'},$true)
$stageText=$stageNode.Extent.Text
$cut=$stageText.IndexOf('    $run=Join-Path')
if($cut -lt 0){throw 'Missing staging cut boundary.'}
$mockStage=$stageText.Substring(0,$cut)+'    return (MockStage)'+[Environment]::NewLine+'}'
$s=$s.Remove($stageNode.Extent.StartOffset,$stageNode.Extent.EndOffset-$stageNode.Extent.StartOffset).Insert($stageNode.Extent.StartOffset,$mockStage)
$s=$s.Replace(". (Join-Path (Split-Path -Parent `$PSScriptRoot) 'Shared052\DLabSlot.ps1')",'# Mock shared lease functions, never touch live slot')
function Enter-LEB052DLabSlot { $script:leases++;'mock-lease' }
function Assert-LEB052DLabIdle { }
function Stop-LEB052OwnedDChild {}
function Exit-LEB052DLabSlot {}
function Get-NetTCPConnection {}
function MockStage {
    $script:stages++
    [pscustomobject]@{Run=$root;Exe="$root\NEVER.exe";Game="$root\mockGame";Profile="$root\mockProfile";Config="$root\mockCfg"}
}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:argList=$ArgumentList
    $script:starts++
    $script:bootMode=$env:LEB052_TOWN_CUSTODY_CAMERA_ONLY
    if($env:LEB052_TOWN_CUSTODY_OPT -cne 'OBSERVE-NATIVE-92-93-ONLY' -or
       $env:LEB052_TOWN_CUSTODY_TOWN -cne '158-rebirth-INGAME' -or
       $env:LEB052_TOWN_CUSTODY_OWNER -cne '1084-gamedata.base' -or
       $env:LEB052_TOWN_CUSTODY_SOURCE -cne '43.29:2175-Newwworld-INGAME' -or
       $env:LEB052_TOWN_CUSTODY_TARGET -cne '43.29:2299-rebirth-INGAME'){throw 'BAD EXACT OBSERVER ENV'}
    throw 'MOCK ONLY PROCESS INTERCEPT'
}
$run=[scriptblock]::Create($s)
$pkg="$root\TownCustody052-Package-20261228-064242103\LEBTownProducerCustody052QA"
$script:starts=0;$script:leases=0;$script:stages=0
function Expect([string]$want,[hashtable]$p){try{& $run @p;throw 'missing refusal'}catch{if($_.Exception.Message -notlike $want){throw}}}
Expect 'Use exactly one*' @{Package=$pkg}
Expect 'Use exactly one*' @{Package=$pkg;PrepareOnly=$true;LaunchApproved=$true}
Expect 'PrepareOnly may not authorize placement*' @{Package=$pkg;PrepareOnly=$true;PlaceObserver=$true}
Expect 'Select exactly one live startup*' @{Package=$pkg;LaunchApproved=$true}
Expect 'Exact isolated D package required*' @{Package="$root\game";PrepareOnly=$true}
$out=& $run -Package $pkg -PrepareOnly
if($out -notlike '*PREPARED virgin D Eyesocket observer*' -or $script:starts -ne 0 -or $script:leases -ne 0 -or $script:stages -ne 1){throw 'PrepareOnly staging boundary failed'}
Expect 'MOCK ONLY PROCESS INTERCEPT*' @{Package=$pkg;LaunchApproved=$true;PlaceObserver=$true}
if($script:starts -ne 1 -or $script:leases -ne 1 -or $script:stages -ne 2){throw 'Live mock authorization boundary failed'}
$askNode=$ast.Find({param($n) $n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Ask'},$true)
. ([scriptblock]::Create($askNode.Extent.Text))
Expect 'CameraOnly forbids player placement*' @{Package=$pkg;LaunchApproved=$true;PlaceObserver=$true;CameraOnly=$true}
Expect 'MOCK ONLY PROCESS INTERCEPT*' @{Package=$pkg;LaunchApproved=$true;CameraOnly=$true}
if($script:bootMode -cne '1' -or $script:starts -ne 2 -or $script:leases -ne 2 -or $script:stages -ne 3){throw 'Camera-only authorized startup was not isolated.'}
# Exercise early second-placement guard before any loopback or file write.
$LaunchApproved=$true;$PrepareOnly=$false;$PlaceObserver=$true;$lease='mock';$script:tcp='mock';$script:placed=$true
try{Ask 'tp 52075 -9675';throw 'second placement was not rejected'}catch{if($_.Exception.Message -notlike 'Only one explicitly authorized*'){throw}}
try{Ask 'give Wheatstraw';throw 'stock mutation was not rejected'}catch{if($_.Exception.Message -notlike "*parameter 'cmd'*"){throw}}
$CameraOnly=$true;$PlaceObserver=$false;$script:focused=$true;$script:placed=$false
try{Ask 'tp 52075 -9675';throw 'camera-mode placement was not rejected'}catch{if($_.Exception.Message -notlike 'CameraOnly forbids*'){throw}}
try{Ask 'camera focus 52075 -9675';throw 'second camera focus was not rejected'}catch{if($_.Exception.Message -notlike 'Only one camera focus*'){throw}}
'PASS: exact hashes, flags, PrepareOnly no lease or client, both approved startup modes intercepted before OS call, camera mode denies TP/second focus and placement mode denies second TP/stock commands.'

$nativePkg="$root\TownCustody052-Package-20261228-070056086\LEBTownProducerCustody052QA"
Expect 'NativeStart forbids placement and camera overrides*' @{Package=$nativePkg;LaunchApproved=$true;NativeStart=$true;PlaceObserver=$true}
Expect 'NativeStart forbids placement and camera overrides*' @{Package=$nativePkg;LaunchApproved=$true;NativeStart=$true;CameraOnly=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$pkg;PrepareOnly=$true;NativeStart=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$nativePkg;PrepareOnly=$true}
$out=& $run -Package $nativePkg -PrepareOnly -NativeStart
if($out -notlike '*PREPARED virgin D Eyesocket observer*' -or $script:starts -ne 2 -or $script:leases -ne 2){throw 'NativeStart PrepareOnly boundary failed'}
Expect 'MOCK ONLY PROCESS INTERCEPT*' @{Package=$nativePkg;LaunchApproved=$true;NativeStart=$true}
if($script:starts -ne 3 -or $script:bootMode -cne '0' -or $script:argList[[Array]::IndexOf($script:argList,'--new-game')+1] -cne '"LEB QA Eyesocket Start"'){throw 'NativeStart CLI interception failed'}
$NativeStart=$true;$CameraOnly=$PlaceObserver=$false;$script:tcp='mock'
foreach($command in @('tp 52075 -9675','camera focus 52075 -9675')){
    try{Ask $command;throw 'native-start relocation was not rejected'}catch{if($_.Exception.Message -notlike 'NativeStart forbids post-start relocation*'){throw}}
}
'PASS: exact native authored-start package exclusive hashes, no PrepareOnly process, exact native CLI start intercepted, denies both relocation paths.'
