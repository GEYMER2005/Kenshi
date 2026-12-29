$ErrorActionPreference='Stop';. (Join-Path $PSScriptRoot 'WarehouseCustodyEvidence.ps1')
function P($x){@{X=$x;Y=0;Z=0}}
function Cut($t,$v,$s,$b,$g){@{Tick=$t;Version=$v;Stock=$s;Bag=$b;Grid=$g}}
function Row($kind,$d){'WAREHOUSE_CUSTODY052 '+$kind+' '+($d|ConvertTo-Json -Depth 10 -Compress)}
$actor='1.0';$miner='2.0';$sku='580-gamedata.base'
$lines=@(('WAREHOUSE_ROUTE052 REQUEST '+(@{Tick=90;origin=(P 0);source=(P 60);warehouse=(P 120)}|ConvertTo-Json -Compress)),('WAREHOUSE_ROUTE052 END '+(@{Tick=100;pass=$true;outputTick=80;miner=$miner;porter=$actor}|ConvertTo-Json -Compress)))
$lines+=@(Row BEGIN @{Tick=100;miner=$miner;porter=$actor;source='townwork:44.11:18205504-LEBWarehousePorter052QA-INGAME';warehouse='townwork:44.11:18205514-LEBWarehousePorter052QA-INGAME';product=$sku;sourceCount=1;bag=0;grid=0;routeHeld=$true})
$lines+=@(Row WALK_ISSUED @{Tick=101;porter=$actor;leg=1;goal=37211;row=37213;from=(P 0);to=(P 60);nativeAccepted=$true})
$lines+=@(Row ARRIVED @{Tick=110;porter=$actor;leg=1;frames=8;position=(P 60);distance=60;actualContact=$true;heldGoal=$true})
$lines+=@(Row PICKUP @{Tick=110;porter=$actor;token='product-1';product=$sku;before=(Cut 110 50 1 0 0);after=(Cut 110 51 0 1 0);sameObject=$true})
$lines+=@(Row WALK_ISSUED @{Tick=111;porter=$actor;leg=2;goal=37211;row=37213;from=(P 60);to=(P 120);nativeAccepted=$true})
$lines+=@(Row ARRIVED @{Tick=120;porter=$actor;leg=2;frames=8;position=(P 120);distance=60;actualContact=$true;heldGoal=$true})
$lines+=@(Row PUT @{Tick=120;porter=$actor;token='product-1';product=$sku;before=(Cut 120 60 0 1 0);after=(Cut 120 61 0 0 1);sameObject=$true;serializedUnits=1;x=0;y=0})
$lines+=@(Row END @{Tick=120;pass=$true;outcome='one-native-produced-product-stored';miner=$miner;porter=$actor;sourceCount=0;bagUnits=0;gridUnits=1;transfers=2;actualMovement=$true;npcOrders=0;save=$false})
function Check($l){Confirm-WarehouseCustody052 -Lines $l -RouteTick 101 -FinalTick 121 -CleanExit -NoSaves}
if(!(Check $lines).pass){throw 'Synthetic positive refused'}
foreach($case in @(@{i=4;k='actualContact';v=$false},@{i=4;k='frames';v=1},@{i=5;k='token';v='other'},@{i=5;k='sameObject';v=$false},@{i=6;k='porter';v='8.0'},@{i=7;k='heldGoal';v=$false},@{i=8;k='serializedUnits';v=0},@{i=9;k='transfers';v=3},@{i=9;k='gridUnits';v=0})){
    $l=@($lines);$r=$l[$case.i] -split ' ',3;$data=$r[2]|ConvertFrom-Json -AsHashtable;$data[$case.k]=$case.v;$l[$case.i]=Row $r[1] $data;$accepted=$false;try{$accepted=(Check $l).pass}catch{};if($accepted){throw "Synthetic invalid accepted $($case.k)"}
}
$accepted=$false;try{$accepted=(Check ($lines+@($lines[-1]))).pass}catch{};if($accepted){throw 'Duplicate terminal accepted'}
'PASS synthetic physical receipt positive and 10 strict negatives; no game run.'
