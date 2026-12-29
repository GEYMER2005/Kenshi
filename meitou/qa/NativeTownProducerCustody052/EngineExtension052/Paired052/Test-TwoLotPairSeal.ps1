$ErrorActionPreference='Stop'
$t=$null;$e=$null;$ast=[Management.Automation.Language.Parser]::ParseFile((Join-Path $PSScriptRoot 'Run-Pair.ps1'),[ref]$t,[ref]$e)
if($e.Count){throw ($e -join ', ')}
$fn=$ast.Find({param($n) $n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -ceq 'Validate-DryTwo052Seal'},$true)
. ([scriptblock]::Create($fn.Extent.Text))
$seal=@{host='A'*64;observer='B'*64;simulation='C'*64;protocol='DRY2_052/1';nativeTickCap=36001L;controlHorizonTick=36000L;wallSeconds=1440L}
Validate-DryTwo052Seal $seal ('D'*64)
function Deny([scriptblock]$probe){try{&$probe}catch{return};throw 'Unexpected invalid seal acceptance'}
Deny {Validate-DryTwo052Seal @{host='A';observer='B';simulation='C'} ('D'*64)}
Deny {Validate-DryTwo052Seal $seal $seal.simulation}
$seal.controlHorizonTick=35999L;Deny {Validate-DryTwo052Seal $seal ('D'*64)};$seal.controlHorizonTick=36000L
$seal.protocol='unreviewed';Deny {Validate-DryTwo052Seal $seal ('D'*64)};$seal.protocol='DRY2_052/1'
$seal.protocol='DRY2_052/3';Validate-DryTwo052Seal $seal ('D'*64) 'DRY2_052/3'
Deny {Validate-DryTwo052Seal $seal ('D'*64)}
$seal.protocol='DRY2_052/1'
$seal.wallSeconds=1441L;Deny {Validate-DryTwo052Seal $seal ('D'*64)}
'Offline two-lot seal/AST tests passed; no stage or lease.'
