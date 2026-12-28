[CmdletBinding()]
param([Parameter(Mandatory)][string]$HistoricalRun)
$ErrorActionPreference='Stop'
$t=$null;$e=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Offscreen.ps1'),[ref]$t,[ref]$e)
if($e.Count){throw ($e -join ', ')}
foreach($name in 'CanonicalSouthCharacter','SameSouthPlayer','SouthJoinMismatches'){
    $fn=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq $name},$true)
    . ([scriptblock]::Create($fn.Extent.Text))
}
$observation=Get-Content -LiteralPath (Join-Path $HistoricalRun 'OBSERVATION.json') -Raw|ConvertFrom-Json
$blocked=$observation.southBlocked
if($blocked.edge -ne 15 -or $blocked.tickAge -ne 195){throw 'expected archived first-plan age-195 fixture'}
$snapshot=Get-Content -LiteralPath (Join-Path $HistoricalRun 'remote-focus.control.jsonl') |
    ForEach-Object {$_|ConvertFrom-Json} |
    Where-Object {$_.data.tick -eq $blocked.consoleTick -and $_.data.squadCount -eq 1} |
    Select-Object -Last 1
$southActorKey=CanonicalSouthCharacter $blocked.initialActor $true
$old=@(SouthJoinMismatches $blocked.plan $snapshot 15)
if($old.Count -ne 1 -or $old[0] -cne 'plan-snapshot-tick-window'){throw ('exact original must still reject age195: '+($old -join ','))}
# Synthetic fresh timestamp only; the captured prior console observation is not new native evidence.
$snapshot.data.tick=$blocked.plan.tick+100
$fresh=@(SouthJoinMismatches $blocked.plan $snapshot 15)
if($fresh.Count){throw ('bounded sample inputs unexpectedly denied: '+($fresh -join ','))}
$snapshot.data.squad[0].position[0]+=10
if('unchanged-player-position' -notin @(SouthJoinMismatches $blocked.plan $snapshot 15)){
    throw 'position discontinuity passed despite fresh sample'
}
'Archived exact age195 denied; synthetic age100 accepted; moved fresh snapshot denied.'
