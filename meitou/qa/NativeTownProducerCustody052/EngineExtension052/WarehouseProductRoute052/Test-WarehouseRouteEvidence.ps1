$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'WarehouseRouteEvidence.ps1')
function M($kind,$row){"$kind "+($row|ConvertTo-Json -Compress -Depth 10)}
function V($x,$z=0){@{X=$x;Y=0;Z=$z}}
$origin=V 0;$source=V 60;$warehouse=V 60 80
function A($from,$to,$length){@{Found=$true;Unreachable=$false;Provisional=$false;DeadEnd=$false;Points=2;Exact=0;Length=$length;Straight=$length;StartResidual=0;EndResidual=0;First=$from;Last=$to;SurfaceReject=$null;RemainingLengthCouldQualify=$true}}
$audits=@((A $origin $source 60),(A $source $origin 60),(A $source $warehouse 80),(A $warehouse $source 80))
$lines=@((M 'DRY2_052 WAREHOUSE_OUTPUT' @{Tick=1000;miner='2.0';porter='1.0'}),(M 'DRY2_052 END' @{Tick=1000;pass=$true;delivered=2;output=1}),
(M 'WAREHOUSE_ROUTE052 BEGIN' @{Tick=1000;miner='2.0';porter='1.0';source='townwork:44.11:18205504-LEBWarehousePorter052QA-INGAME';warehouse='townwork:44.11:18205514-LEBWarehousePorter052QA-INGAME';product='580-gamedata.base';sourceCount=1;bag=0;grid=0;rawOutputReceipt=$true;routeOnly=$true}),
(M 'WAREHOUSE_ROUTE052 WAIT' @{Tick=1001;actor='1.0'}),(M 'WAREHOUSE_ROUTE052 REQUEST' @{Tick=1004;porter='1.0';origin=$origin;source=$source;warehouse=$warehouse;paths=4;capacity=$true;prospectiveOnly=$true}),
(M 'WAREHOUSE_ROUTE052 PATH_CERTIFIED' @{Tick=1005;porter='1.0';audits=$audits;paths=4;sourceCount=1;bag=0;grid=0;actualMovement=$false}),
(M 'WAREHOUSE_ROUTE052 START' @{Tick=1006;porter='1.0';goal=37211;wait=37212;nativeAccepted=$true;actualMovement=$false}),
(M 'WAREHOUSE_ROUTE052 HELD' @{Tick=1007;porter='1.0';goal=37211;wait=37212;frames=2;sourceCount=1;bag=0;grid=0;actualMovement=$false}),
(M 'WAREHOUSE_ROUTE052 END' @{Tick=1007;pass=$true;outcome='native-product-goal-held-and-four-prospective-paths-only';outputTick=1000;miner='2.0';porter='1.0';heldFrames=2;sourceCount=1;gridUnits=0;bagUnits=0;transfers=0;actualMovement=$false;npcOrders=0;save=$false}))
$proof=Confirm-WarehouseRoute052 $lines 1001 1008 -CleanExit -NoSaves;if(!$proof.pass -or $proof.transfers -ne 0){throw 'Expected synthetic route-only proof'}
function Deny([scriptblock]$p){try{&$p|Out-Null}catch{return};throw 'Unexpected invalid route proof acceptance'}
Deny {Confirm-WarehouseRoute052 $lines 1002 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 $lines 1001 1009 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"porter":"1.0"','"porter":"2.0"') 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"Provisional":false','"Provisional":true') 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"SurfaceReject":null','"SurfaceReject":"segment:1:1"') 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"transfers":0','"transfers":1') 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"frames":2','"frames":1') 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"actualMovement":false','"actualMovement":true') 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines+$lines[-1]) 1001 1008 -CleanExit -NoSaves}
Deny {Confirm-WarehouseRoute052 $lines 1001 1008 -NoSaves}
Deny {Confirm-WarehouseRoute052 ($lines -replace '"actualMovement":false','"actualMovement":"false"') 1001 1008 -CleanExit -NoSaves}
'PASS synthetic positive and eleven negative prospective route evidence cuts; no runtime'
