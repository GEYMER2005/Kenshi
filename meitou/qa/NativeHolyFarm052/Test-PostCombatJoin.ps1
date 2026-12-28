[CmdletBinding()]
param([string]$HistoricalObservation)
$ErrorActionPreference='Stop'
$t=$null;$e=$null
$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Offscreen.ps1'),[ref]$t,[ref]$e)
if($e.Count){throw ($e -join ', ')}
$fn=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq 'Join-SouthPostCombatAbsence'},$true)
. ([scriptblock]::Create($fn.Extent.Text))
$d=@{tick=11800;actor='0.0';priorEdge26DidNotAdvance=$true;firstAuthorizedEdge=27}
$a=@{tick=12600;firstAbsent=12300;actor='0.0';priorEdge26DidNotAdvance=$true;unchangedPhysicalStock=$true;
    fullyUnloadedProduction=$false;active=$false;loaded=$false;requested=$false;confirmedThrough=27}
$edges=@(15..25)+@(27)|ForEach-Object {$before=if($_ -eq 27){11900}else{7000+$_*100}; @{
    beforeOrderTick=$before;orderResponseId="farm-$_";arrived=@{index=$_;actor='0.0';tick=$before+80};consoleArrival=@{tick=$before+100}
}}
if(!(Join-SouthPostCombatAbsence $d $a $edges)){throw 'synthetic exact sample not joined'}
$a.requested=$true;if(Join-SouthPostCombatAbsence $d $a $edges){throw 'requested-only accepted'};$a.requested=$false
$a.unchangedPhysicalStock=$false;if(Join-SouthPostCombatAbsence $d $a $edges){throw 'changed stock accepted'};$a.unchangedPhysicalStock=$true
$a.actor='1.0';if(Join-SouthPostCombatAbsence $d $a $edges){throw 'different actor accepted'};$a.actor='0.0'
$edges[-1].beforeOrderTick=11800;if(Join-SouthPostCombatAbsence $d $a $edges){throw 'pre-declaration order accepted'};$edges[-1].beforeOrderTick=11900
$edges[-1].arrived.index=26;if(Join-SouthPostCombatAbsence $d $a $edges){throw 'old edge 26 accepted'};$edges[-1].arrived.index=27
$edges[-1].consoleArrival.tick=12140;if(Join-SouthPostCombatAbsence $d $a $edges){throw 'stale console arrival accepted'};$edges[-1].consoleArrival.tick=12000
$a.tick=12599;if(Join-SouthPostCombatAbsence $d $a $edges){throw 'incomplete sample window accepted'};$a.tick=12600
if($HistoricalObservation){
    $historical=Get-Content -LiteralPath $HistoricalObservation -Raw|ConvertFrom-Json
    if(Join-SouthPostCombatAbsence $null $a $historical.southEdgeEvidence){throw 'historical terminal combat log credited as a continuation'}
}
'Offline continuation output join checks passed; no native scene launched.'
