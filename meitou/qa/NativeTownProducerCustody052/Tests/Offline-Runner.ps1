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
    if($env:LEB052_TOWN_CUSTODY_DRY_MATERIAL -ceq '1'){
        $vars=[Environment]::GetEnvironmentVariables()
        if($env:LEB052_TOWN_CUSTODY_OPT -cne 'OBSERVE-NATIVE-92-93-ONLY' -or
           $env:LEB052_TOWN_CUSTODY_TOWN -cne '187-rebirth-INGAME' -or
           $env:LEB052_TOWN_CUSTODY_OWNER -cne '1084-gamedata.base' -or
           $env:LEB052_TOWN_CUSTODY_PREQUALIFY -cne '1' -or
           $env:LEB052_TOWN_CUSTODY_CAMERA_ONLY -cne '0' -or
           $vars.Contains('LEB052_TOWN_CUSTODY_HOLY_EXACT') -or
           $vars.Contains('LEB052_TOWN_CUSTODY_SOURCE') -or $vars.Contains('LEB052_TOWN_CUSTODY_TARGET')){
            throw 'BAD DRY NATIVE PREQUALIFIER ENV'
        }
        throw 'MOCK ONLY DRY PROCESS INTERCEPT'
    }
    if($env:LEB052_TOWN_CUSTODY_HOLY_EXACT -ceq '1'){
        if($env:LEB052_TOWN_CUSTODY_TOWN -cne '7-Newwworld-INGAME' -or
           $env:LEB052_TOWN_CUSTODY_OWNER -cne '1083-gamedata.base' -or
           $env:LEB052_TOWN_CUSTODY_SOURCE -cne '24.25:2948-Newwworld-INGAME' -or
           $env:LEB052_TOWN_CUSTODY_TARGET -cne '24.25:2748-Newwworld-INGAME' -or
           [Environment]::GetEnvironmentVariables().Contains('LEB052_TOWN_CUSTODY_PREQUALIFY')){
            throw 'BAD HOLY EXACT ENV'
        }
        throw 'MOCK ONLY HOLY EXACT PROCESS INTERCEPT'
    }
    if($env:LEB052_TOWN_CUSTODY_PREQUALIFY -ceq '1'){
        if($env:LEB052_TOWN_CUSTODY_OPT -cne 'OBSERVE-NATIVE-92-93-ONLY' -or
           $env:LEB052_TOWN_CUSTODY_TOWN -cne '7-Newwworld-INGAME' -or
           $env:LEB052_TOWN_CUSTODY_OWNER -cne '1083-gamedata.base' -or
           $env:LEB052_TOWN_CUSTODY_CAMERA_ONLY -cne '0' -or
           [Environment]::GetEnvironmentVariables().Contains('LEB052_TOWN_CUSTODY_SOURCE') -or
           [Environment]::GetEnvironmentVariables().Contains('LEB052_TOWN_CUSTODY_TARGET')){
            throw 'BAD HOLY PREQUALIFIER ENV'
        }
        throw 'MOCK ONLY HOLY PROCESS INTERCEPT'
    }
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
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 0 -or $script:leases -ne 0 -or $script:stages -ne 1){throw 'PrepareOnly staging boundary failed'}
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
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 2 -or $script:leases -ne 2){throw 'NativeStart PrepareOnly boundary failed'}
Expect 'MOCK ONLY PROCESS INTERCEPT*' @{Package=$nativePkg;LaunchApproved=$true;NativeStart=$true}
if($script:starts -ne 3 -or $script:bootMode -cne '0' -or $script:argList[[Array]::IndexOf($script:argList,'--new-game')+1] -cne '"LEB QA Eyesocket Start"'){throw 'NativeStart CLI interception failed'}
$NativeStart=$true;$CameraOnly=$PlaceObserver=$false;$script:tcp='mock'
foreach($command in @('tp 52075 -9675','camera focus 52075 -9675')){
    try{Ask $command;throw 'native-start relocation was not rejected'}catch{if($_.Exception.Message -notlike 'NativeStart forbids post-start relocation*'){throw}}
}
'PASS: exact native authored-start package exclusive hashes, no PrepareOnly process, exact native CLI start intercepted, denies both relocation paths.'


$holyPkg="$root\TownCustody052-Package-20261229-003511390\LEBTownProducerCustody052QA"
$demandPkg="$root\TownCustody052-Package-20261229-002401388\LEBTownProducerCustody052QA"
Expect 'HolyPrequalify is an exclusive*' @{Package=$holyPkg;PrepareOnly=$true;HolyPrequalify=$true;ObserveDemand=$true}
Expect 'HolyPrequalify is an exclusive*' @{Package=$holyPkg;LaunchApproved=$true;HolyPrequalify=$true;CameraOnly=$true}
Expect 'ObserveDemand requires NativeStart*' @{Package=$demandPkg;PrepareOnly=$true;ObserveDemand=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$demandPkg;PrepareOnly=$true;HolyPrequalify=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$holyPkg;PrepareOnly=$true;NativeStart=$true;ObserveDemand=$true}
$out=& $run -Package $holyPkg -HolyPrequalify -PrepareOnly
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 3 -or $script:leases -ne 3){throw 'Holy PrepareOnly acquired lease or process'}
$prefix='LEB052_TOWN_CUSTODY_'
$restore=@{}
foreach($key in 'SOURCE','TARGET','PREQUALIFY'){$name=$prefix+$key;$restore[$name]=[Environment]::GetEnvironmentVariable($name)}
try{
    [Environment]::SetEnvironmentVariable($prefix+'SOURCE','stale-source')
    [Environment]::SetEnvironmentVariable($prefix+'TARGET','stale-target')
    [Environment]::SetEnvironmentVariable($prefix+'PREQUALIFY','old-mode')
    Expect 'MOCK ONLY HOLY PROCESS INTERCEPT*' @{Package=$holyPkg;LaunchApproved=$true;HolyPrequalify=$true}
    if($script:starts -ne 4 -or $script:leases -ne 4 -or
       $script:argList[[Array]::IndexOf($script:argList,'--new-game')+1] -cne '"LEB QA Holy Farm Scout"' -or
       [Environment]::GetEnvironmentVariable($prefix+'SOURCE') -cne 'stale-source' -or
       [Environment]::GetEnvironmentVariable($prefix+'TARGET') -cne 'stale-target' -or
       [Environment]::GetEnvironmentVariable($prefix+'PREQUALIFY') -cne 'old-mode'){
        throw 'Holy CLI start or parent env restoration failed'
    }
}finally{
    foreach($name in $restore.Keys){
        if($null -eq $restore[$name]){[Environment]::SetEnvironmentVariable($name,[NullString]::Value)}
        else{[Environment]::SetEnvironmentVariable($name,$restore[$name])}
    }
}
'PASS: exact Holy Farm native boot is exclusive; source and target removed before process creation, and inherited settings restored.'


$anchorsPkg="$root\TownCustody052-Package-20261229-004008841\LEBTownProducerCustody052QA"
Expect 'HolyContactAnchors requires HolyPrequalify*' @{Package=$anchorsPkg;PrepareOnly=$true;HolyContactAnchors=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$anchorsPkg;PrepareOnly=$true;HolyPrequalify=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$holyPkg;PrepareOnly=$true;HolyPrequalify=$true;HolyContactAnchors=$true}
$out=& $run -Package $anchorsPkg -HolyPrequalify -HolyContactAnchors -PrepareOnly
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 4 -or $script:leases -ne 4){throw 'Contact probe PrepareOnly acquired lease or process'}
'PASS: prior and contact-based Holy observers have exclusive pinned packages'

$exactPkg="$root\TownCustody052-Package-20261229-004927398\LEBTownProducerCustody052QA"
Expect 'HolyExactCustody is an exclusive*' @{Package=$exactPkg;PrepareOnly=$true;HolyExactCustody=$true;HolyPrequalify=$true}
Expect 'HolyExactCustody is an exclusive*' @{Package=$exactPkg;LaunchApproved=$true;HolyExactCustody=$true;PlaceObserver=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$anchorsPkg;PrepareOnly=$true;HolyExactCustody=$true}
$out=& $run -Package $exactPkg -HolyExactCustody -PrepareOnly
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 4 -or $script:leases -ne 4){throw 'Holy exact PrepareOnly acquired lease or process'}
Expect 'MOCK ONLY HOLY EXACT PROCESS INTERCEPT*' @{Package=$exactPkg;LaunchApproved=$true;HolyExactCustody=$true}
if($script:starts -ne 5 -or $script:leases -ne 5 -or
   $script:argList[[Array]::IndexOf($script:argList,'--new-game')+1] -cne '"LEB QA Holy Farm Scout"'){
    throw 'Wrong exact scoped Holy native boot arguments.'
}
'PASS: exact Holy pair/witness hash and exclusive native start; no executable launched by mock.'
$waterPkg="$root\TownCustody052-Package-20261229-035530824\LEBTownProducerCustody052QA"
Expect 'HolyWaterState requires HolyExactCustody*' @{Package=$waterPkg;PrepareOnly=$true;HolyWaterState=$true}
Expect 'HolyWaterState is a bounded diagnostic*' @{Package=$waterPkg;PrepareOnly=$true;HolyExactCustody=$true;HolyWaterState=$true;MaxTicks=81000}
Expect 'Exact D QA hash mismatch*' @{Package=$waterPkg;PrepareOnly=$true;HolyExactCustody=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$exactPkg;PrepareOnly=$true;HolyExactCustody=$true;HolyWaterState=$true}
$out=& $run -Package $waterPkg -HolyExactCustody -HolyWaterState -PrepareOnly
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 5 -or $script:leases -ne 5){throw 'Holy Water PrepareOnly acquired lease or process'}
'PASS: exact distinct Holy water diagnostics pin, finite budget, no process.'

$dryPkg="$root\TownCustody052-Package-20261229-040437453\LEBTownProducerCustody052QA"
Expect 'DryStonePrequalify is an exclusive*' @{Package=$dryPkg;DryStonePrequalify=$true;NativeStart=$true;PrepareOnly=$true}
Expect 'DryStonePrequalify is an exclusive*' @{Package=$dryPkg;DryStonePrequalify=$true;PlaceObserver=$true;LaunchApproved=$true}
Expect 'DryStonePrequalify is an exclusive*' @{Package=$dryPkg;DryStonePrequalify=$true;HolyPrequalify=$true;PrepareOnly=$true}
Expect 'DryStonePrequalify is bounded*' @{Package=$dryPkg;DryStonePrequalify=$true;PrepareOnly=$true;MaxTicks=36000}
Expect 'Exact D QA hash mismatch*' @{Package=$dryPkg;PrepareOnly=$true}
Expect 'Exact D QA hash mismatch*' @{Package=$waterPkg;DryStonePrequalify=$true;PrepareOnly=$true}
$out=& $run -Package $dryPkg -DryStonePrequalify -PrepareOnly
if($out -notlike '*PREPARED virgin D native observer*' -or $script:starts -ne 5 -or $script:leases -ne 5){throw 'Dry PrepareOnly reached lease/process'}
Expect 'MOCK ONLY DRY PROCESS INTERCEPT*' @{Package=$dryPkg;DryStonePrequalify=$true;LaunchApproved=$true}
if($script:starts -ne 6 -or $script:leases -ne 6 -or
   $script:argList[[Array]::IndexOf($script:argList,'--new-game')+1] -cne '"LEB QA Stone Camp Scout"'){
    throw 'Wrong dry native startup interception'
}
$DryStonePrequalify=$true;$NativeStart=$true;$CameraOnly=$PlaceObserver=$false;$script:tcp='mock'
foreach($command in @('tp 52075 -9675','camera focus 52075 -9675','town Eyesocket','speed 1')){
    try{Ask $command;throw 'Dry command not rejected'}catch{if($_.Exception.Message -notlike 'Dry native prequalification only allows*'){throw}}
}
'PASS: exact distinct dry native startup pin, 18000 ticks, no lease or client in PrepareOnly, process intercepted and no relocation/camera/unbounded speed.'
