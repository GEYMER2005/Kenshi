[CmdletBinding()]
param([string]$Package='D:\Kenshi-LEB-Test\DryWarehouse052-Observer-20261230-014740712')
$ErrorActionPreference='Stop'
$runner=Join-Path $PSScriptRoot 'Run-ColdRoundtrip.ps1'
$t=$null;$e=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($runner,[ref]$t,[ref]$e)
if($e){throw 'Cold runner parse error.'}
$fn=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-ColdEvidence'},$true)
. ([scriptblock]::Create($fn.Extent.Text))
$disk=[pscustomobject]@{Tick=60;pass=$true;storage='44.11:18205540-LEBDryWarehouse052QA-INGAME';owner='18205532-LEBDryWarehouse052QA.mod';
    disk=[pscustomobject]@{ExactPlacement=$true;ExactOwner=$true;BuildingState='authored-state';InventoryRecords=0;Items=0}}
$grid=[pscustomobject]@{Tick=75;storage=$disk.storage;owner=$disk.owner;registered=$false;valid=$true;logicalMachine=("townwork:"+$disk.storage);units=0;aliases=0}
$end=[pscustomobject]@{Tick=75;pass=$true;registered=$false;outcome='native-cold-empty-grid-present'}
if(!(Test-ColdEvidence $disk $grid $end)){throw 'Valid joined cold proof rejected.'}
if(Test-ColdEvidence $disk $null $end){throw 'Disk-only empty grid treated as live.'}
$grid.registered=$true
if(Test-ColdEvidence $disk $grid $end){throw 'Cold re-registration accepted.'}
$grid.registered=$false;$grid.aliases=1
if(Test-ColdEvidence $disk $grid $end){throw 'Alternate fixture accepted.'}
$grid.aliases=0;$disk.disk.Items=1
if(Test-ColdEvidence $disk $grid $end){throw 'Nonempty disk accepted.'}
& $runner -Package $Package -VerifyOnly
if($LASTEXITCODE){throw 'VerifyOnly failed.'}
'PASS cold mock acceptance, strict negative cases, exact package hash; no save or child.'
