[CmdletBinding()]
param([string]$Package='D:\Kenshi-LEB-Test\DryWarehouse052-Observer-20261230-015407414')
$ErrorActionPreference='Stop'
$runner=Join-Path $PSScriptRoot 'Run-ColdBootstrap.ps1'
$t=$null;$e=$null;$ast=[Management.Automation.Language.Parser]::ParseFile($runner,[ref]$t,[ref]$e)
if($e){throw 'Cold bootstrap parse error.'}
$fn=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-BootstrapEvidence'},$true)
. ([scriptblock]::Create($fn.Extent.Text))
$disk=[pscustomobject]@{Tick=0;pass=$true;storage='44.11:18205540-LEBDryWarehouse052QA-INGAME';owner='18205532-LEBDryWarehouse052QA.mod';
    disk=[pscustomobject]@{ExactPlacement=$true;ExactOwner=$true;BuildingState='18205540-LEBDryWarehouse052QA-INGAME-State';InventoryRecords=0;InventoryState=$null;Items=0}}
$grid=[pscustomobject]@{Tick=60;storage=$disk.storage;owner=$disk.owner;registered=$true;valid=$true;logicalMachine=("townwork:"+$disk.storage);units=0;aliases=0}
$end=[pscustomobject]@{Tick=60;pass=$true;registered=$true;outcome='explicit-empty-native-bootstrap-only'}
$absence=@([pscustomobject]@{Tick=15;firstTick=15;storage=$disk.storage;owner=$disk.owner;physicalAliases=0;machineAliases=0;diskEmpty=$true},
    [pscustomobject]@{Tick=45;firstTick=15;storage=$disk.storage;owner=$disk.owner;physicalAliases=0;machineAliases=0;diskEmpty=$true})
$boot=[pscustomobject]@{Tick=45;storage=$disk.storage;owner=$disk.owner}
if(!(Test-BootstrapEvidence $disk $grid $end $absence $boot)){throw 'Valid explicit reconstruction refused.'}
$disk.disk.Items=1
if(Test-BootstrapEvidence $disk $grid $end $absence $boot){throw 'Nonempty disk wrongly bootstrapped.'}
$disk.disk.Items=0;$grid.aliases=1
if(Test-BootstrapEvidence $disk $grid $end $absence $boot){throw 'Duplicate alias accepted.'}
$grid.aliases=0;$grid.Tick=59;$end.Tick=59
if(Test-BootstrapEvidence $disk $grid $end $absence $boot){throw 'Post-bootstrap stability window skipped.'}
$grid.Tick=15;$end.Tick=15;$grid.registered=$false;$end.registered=$false;$end.outcome='native-existing-empty-grid-idempotent'
if(!(Test-BootstrapEvidence $disk $grid $end @() $null)){throw 'Existing exact empty machine should not be constructed twice.'}
& $runner -Package $Package -VerifyOnly
if($LASTEXITCODE){throw 'VerifyOnly failed.'}
'PASS cold bootstrap strict tests, exact immutable donor hashes and package seals; no native launch/save.'
