[CmdletBinding()]param([Parameter(Mandatory)][string]$Driver)
$ErrorActionPreference='Stop';$src=Split-Path -Parent $PSScriptRoot
if(!(Test-Path -LiteralPath (Join-Path $Driver 'DRIVER-SEAL.json'))){throw 'Expected previously sealed driver'}
$raw=Get-Content -LiteralPath (Join-Path $src 'Paired052\Test-TwoLotEvidence.ps1') -Raw
$raw=$raw.Replace('. (Join-Path $PSScriptRoot TwoLotEvidence.ps1)',". '$Driver\TwoLotEvidence.ps1'")
foreach($pair in @(@('18205330-LEBDryWorkshop052QA','18205500-LEBWarehousePorter052QA'),@('18205332-LEBDryWorkshop052QA','18205502-LEBWarehousePorter052QA'),@('18205333-LEBDryWorkshop052QA','18205503-LEBWarehousePorter052QA'),@('18205334-LEBDryWorkshop052QA','18205504-LEBWarehousePorter052QA'),@('18205335-LEBDryWorkshop052QA','18205510-LEBWarehousePorter052QA'),@('18205336-LEBDryWorkshop052QA','18205511-LEBWarehousePorter052QA'))){$raw=$raw.Replace($pair[0],$pair[1])}
$raw=$raw.Replace('$pass=Confirm-DryTwo052Evidence $chain active-two 32 -CleanExit -NoSaves',@'
$prefix=Confirm-DryTwo052Evidence $chain active-two 32 -IntermediateNativeCut -NoSaves
if(!$prefix.pass -or $prefix.output -ne 1 -or $prefix.delivered -ne 2){throw 'Raw prefix positive failed'}
foreach($bad in @({Confirm-DryTwo052Evidence $chain active-two 32 -IntermediateNativeCut -CleanExit -NoSaves},{Confirm-DryTwo052Evidence $chain active-two 32 -IntermediateNativeCut},{Confirm-DryTwo052Evidence $chain active-two 32 -NoSaves},{Confirm-DryTwo052Evidence ($chain -notmatch 'DRY2_052 OUTPUT') active-two 32 -IntermediateNativeCut -NoSaves})){$denied=$false;try{&$bad|Out-Null}catch{$denied=$true};if(!$denied){throw 'Invalid raw intermediate allowed'}}
$pass=Confirm-DryTwo052Evidence $chain active-two 32 -CleanExit -NoSaves
'@)
& ([scriptblock]::Create($raw))
$route=Get-Content -LiteralPath (Join-Path $src 'WarehouseProductRoute052\Test-WarehouseRouteEvidence.ps1') -Raw
$route=$route.Replace('. (Join-Path $PSScriptRoot ''WarehouseRouteEvidence.ps1'')',". '$Driver\WarehouseRouteEvidence.ps1'")
$route=$route.Replace('$proof=Confirm-WarehouseRoute052 $lines 1001 1008 -CleanExit -NoSaves',@'
$prefix=Confirm-WarehouseRoute052 $lines 1001 1008 -IntermediateNativeCut -NoSaves
if(!$prefix.pass -or $prefix.transfers -ne 0){throw 'Route prefix positive failed'}
foreach($bad in @({Confirm-WarehouseRoute052 $lines 1001 1008 -IntermediateNativeCut -CleanExit -NoSaves},{Confirm-WarehouseRoute052 $lines 1001 1008 -IntermediateNativeCut},{Confirm-WarehouseRoute052 $lines 1001 1008 -NoSaves},{Confirm-WarehouseRoute052 ($lines -replace '"frames":2','"frames":1') 1001 1008 -IntermediateNativeCut -NoSaves})){$denied=$false;try{&$bad|Out-Null}catch{$denied=$true};if(!$denied){throw 'Invalid route intermediate allowed'}}
$proof=Confirm-WarehouseRoute052 $lines 1001 1008 -CleanExit -NoSaves
'@)
& ([scriptblock]::Create($route))
'PASS independent raw and route prefix gates, both intermediate-only and final clean-exit modes; 8 extra negatives.'
