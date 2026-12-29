$ErrorActionPreference='Stop'
$a=[System.Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Annex.ps1'),[ref]$null,[ref]$null)
. ([scriptblock]::Create($a.Find({param($n)$n -is [System.Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Wait-Annex'},$true).Extent.Text))
function Start-AnnexClock {'mock'}
function AnnexElapsed($clock){$script:seconds}
function Start-Sleep([int]$Milliseconds){if($Milliseconds -ne 2500){throw 'Wrong pace'};$script:pauses++;$script:seconds+=$script:paceSeconds}
function Advance([int]$ticks){if($ticks -ne 120){throw 'Wrong step'};$script:steps++}
function Log([string]$p){
    if($p -match 'READY' -and $script:steps -ge $script:readyStep){return $true}
    if($p -match 'END' -and $script:steps -ge $script:terminalStep){return @{Line='NPC_ANNEX052_END pass=True twoExactNativePlans=True walked=False custodyAuthorized=False readOnly=True'}}
}
function Run([int]$r,[int]$t,[int]$p,[int]$steps,[int]$sleeps,[string]$want){
    $script:readyStep=$r;$script:terminalStep=$t;$script:paceSeconds=$p
    $script:steps=$script:pauses=$script:seconds=0
    $result=Wait-Annex
    if($result.Status -cne $want -or $script:steps -ne $steps -or $script:pauses -ne $sleeps){throw "Incorrect pacing $($result.Status) steps=$script:steps waits=$script:pauses"}
}
Run 3 6 3 6 3 'path-queries-only'
Run 0 999 3 39 0 'bounded-native-route-no-terminal'
Run 999 999 3 16 16 'bounded-native-readiness-not-reached'
Run 999 999 61 3 4 'native-readiness-wall-timeout'
'PASS: actual paced runner with mock clock/backend: readiness split, both tick caps, wall cap; no game'
