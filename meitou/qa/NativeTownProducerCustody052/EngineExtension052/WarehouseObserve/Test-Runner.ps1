[CmdletBinding()]
param([string]$Package='D:\Kenshi-LEB-Test\DryWarehouse052-Observer-20261230-012229847')
$ErrorActionPreference='Stop'
$runner=Join-Path $PSScriptRoot 'Run-Isolated.ps1'
$tok=$null;$errors=$null
$ast=[Management.Automation.Language.Parser]::ParseFile($runner,[ref]$tok,[ref]$errors)
if($errors){throw "Runner parse errors: $errors"}
$fn=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-WarehouseEvidence'},$true)
if(!$fn){throw 'Missing pure evidence evaluator.'}
. ([scriptblock]::Create($fn.Extent.Text))
$arm=[pscustomobject]@{registerOnly=$false}
$grid=[pscustomobject]@{storage='44.11:18205540-LEBDryWarehouse052QA-INGAME';owner='18205532-LEBDryWarehouse052QA.mod';gridKind='container-fixture';fixtureAlias='authored-grid';Width=6;Height=3;units=0;serializedUnits=0;didRegister=$false;quarry=0;refinery=0;raw=0;Tick=15}
$geo=[pscustomobject]@{storage=$grid.storage;exterior=$true;prospectiveContact=$true;actualContact=$false;routeProved=$false;Tick=15}
$end=[pscustomobject]@{pass=$true;Tick=15;ordersIssued=0;transfers=0;stockStaged=0;didRegister=$false}
if(!(Test-WarehouseEvidence $arm $grid $geo $end $false)){throw 'Valid empty observation rejected.'}
if(Test-WarehouseEvidence $arm $grid $geo $end $true){throw 'Registration accepted in observe-only proof.'}
$grid.gridKind='town-machine'
if(Test-WarehouseEvidence $arm $grid $geo $end $false){throw 'Non-authoritative machine accepted.'}
$grid.gridKind='container-fixture';$grid.serializedUnits=1
if(Test-WarehouseEvidence $arm $grid $geo $end $false){throw 'Nonempty serialized grid accepted.'}
$grid.serializedUnits=0;$geo.Tick=16
if(Test-WarehouseEvidence $arm $grid $geo $end $false){throw 'Unjoined timestamp accepted.'}
$registerFn=$ast.Find({param($n)$n -is [Management.Automation.Language.FunctionDefinitionAst] -and $n.Name -eq 'Test-RegisteredEvidence'},$true)
. ([scriptblock]::Create($registerFn.Extent.Text))
$arm.registerOnly=$true;$grid.gridKind='town-machine';$grid.fixtureAlias=$null;$grid|Add-Member -NotePropertyName machineAlias -NotePropertyValue ("townwork:"+$grid.storage)
$grid.didRegister=$true;$grid.Tick=60;$geo.Tick=60;$end.Tick=60;$end.didRegister=$true
$end|Add-Member -NotePropertyName outcome -NotePropertyValue 'native-explicit-empty-town-machine-registration-only'
$absence=@([pscustomobject]@{Tick=15;firstTick=15;storage=$grid.storage;owner=$grid.owner;physicalAliases=0;machineAliases=0},
    [pscustomobject]@{Tick=45;firstTick=15;storage=$grid.storage;owner=$grid.owner;physicalAliases=0;machineAliases=0})
$registration=[pscustomobject]@{Tick=45;storage=$grid.storage;kind='native-empty-grid-constructor-only'}
if(!(Test-RegisteredEvidence $arm $grid $geo $end $absence $registration)){throw 'Valid explicit registration evidence rejected.'}
$absence[1].physicalAliases=1
if(Test-RegisteredEvidence $arm $grid $geo $end $absence $registration){throw 'Registration accepted with physical alias.'}
$absence[1].physicalAliases=0;$grid.fixtureAlias='late-alias'
if(Test-RegisteredEvidence $arm $grid $geo $end $absence $registration){throw 'Registration accepted with later physical alias.'}
$grid.fixtureAlias=$null;$grid.Tick=59;$geo.Tick=59;$end.Tick=59
if(Test-RegisteredEvidence $arm $grid $geo $end $absence $registration){throw 'Registration accepted before repeated alias check.'}
& $runner -Package $Package -VerifyOnly
if($LASTEXITCODE){throw 'VerifyOnly failed.'}
'PASS pure observation checks, exact package seals and parser; no child/lease/mount.'
