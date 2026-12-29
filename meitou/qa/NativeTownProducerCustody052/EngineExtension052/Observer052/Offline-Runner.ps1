$ErrorActionPreference='Stop'
$root='D:\Kenshi-LEB-Test'
$p="$root\DryWorkshop052-Observer-20261229-043236157"
$text=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'Run-Isolated.ps1') -Raw
$errors=$null;$tokens=$null
$ast=[System.Management.Automation.Language.Parser]::ParseInput($text,[ref]$tokens,[ref]$errors)
if($errors){throw $errors}
$stage=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Stage'},$true)
$cut=$stage.Extent.Text.IndexOf('    $run=Join-Path')
if($cut -lt 0){throw 'Missing mock stage boundary.'}
$replacement=$stage.Extent.Text.Substring(0,$cut)+'    return (MockStage)'+[Environment]::NewLine+'}'
$text=$text.Remove($stage.Extent.StartOffset,$stage.Extent.EndOffset-$stage.Extent.StartOffset).Insert($stage.Extent.StartOffset,$replacement)
$text=$text.Replace(". (Join-Path `$PSScriptRoot '..\..\..\Shared052\DLabSlot.ps1')",'# Mock D lease; do not dot-source a live helper')
if($text -notmatch 'Mock D lease'){throw 'Mock failed to substitute lease boundary.'}
$launches=0;$leases=0;$stages=0
function Enter-LEB052DLabSlot {$script:leases++;'mock'}
function Assert-LEB052DLabIdle {}
function Stop-LEB052OwnedDChild {}
function Exit-LEB052DLabSlot {}
function Get-NetTCPConnection {}
function MockStage {
    $script:stages++
    [pscustomobject]@{Run=$root;Exe="$root\NEVER.exe";Game="$root\mockGame";Profile="$root\mockProfile";Config="$root\mockCfg"}
}
function Start-Process {
    param($FilePath,$WorkingDirectory,$ArgumentList,$WindowStyle,$RedirectStandardOutput,$RedirectStandardError,[switch]$PassThru)
    $script:launches++
    $i=[Array]::IndexOf($ArgumentList,'--new-game')
    if($env:LEB052_DRY_WORKSHOP -cne 'OBSERVE-QUARRY-ONLY' -or $FilePath -cne "$root\NEVER.exe" -or
       $i -lt 0 -or $ArgumentList[$i+1] -cne '"LEB QA Dry Workshop Scout"' -or
       $ArgumentList -contains '--load'){throw 'Bad isolated mock launch.'}
    throw 'MOCK ONLY PROCESS INTERCEPT'
}
$run=[scriptblock]::Create($text)
function Refuse([string]$match,[hashtable]$options){
    try{& $run @options;throw 'missing refusal'}catch{if($_.Exception.Message -notlike $match){throw}}
}
Refuse 'Choose exactly one*' @{Package=$p}
Refuse 'Choose exactly one*' @{Package=$p;PrepareOnly=$true;LaunchApproved=$true}
Refuse 'Exact isolated D two-mod package required*' @{Package="$root\game";PrepareOnly=$true}
Refuse 'Exact isolated D two-mod package required*' @{Package="$root\DryWorkshop052-Package-20261229-043121753";PrepareOnly=$true}
$prep=& $run -Package $p -PrepareOnly
if($prep -notlike 'PREPARED two-mod D dry workshop observer*' -or $script:launches -ne 0 -or $script:leases -ne 0 -or $script:stages -ne 1){
    throw 'PrepareOnly crossed side-effect boundary.'
}
Refuse 'MOCK ONLY PROCESS INTERCEPT' @{Package=$p;LaunchApproved=$true}
if($script:launches -ne 1 -or $script:leases -ne 1 -or $script:stages -ne 2){throw 'Exact explicit LaunchApproved not intercepted.'}
$ask=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Ask'},$true)
. ([scriptblock]::Create($ask.Extent.Text))
foreach($cmd in 'tp 56300 -94020','give raw stone','save','order move 56300 -94020','speed 1','step 18000'){
    try{Ask $cmd;throw 'forbidden command not filtered'}catch{if($_.Exception.Message -notlike "*parameter 'cmd'*"){throw}}
}
'PASS: exact two-mod FCS+stock SDK fingerprints, PrepareOnly no lease/client, exact native start process mocked, six mutating/unbounded commands rejected.'
