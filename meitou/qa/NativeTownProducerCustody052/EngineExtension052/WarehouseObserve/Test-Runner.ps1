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
& $runner -Package $Package -VerifyOnly
if($LASTEXITCODE){throw 'VerifyOnly failed.'}
'PASS pure observation checks, exact package seals and parser; no child/lease/mount.'
