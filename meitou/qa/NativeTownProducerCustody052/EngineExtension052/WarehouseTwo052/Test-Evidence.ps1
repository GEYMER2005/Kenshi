$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'WarehouseEvidence.ps1')
$site='44.11:18205514-LEBWarehousePorter052QA-INGAME';$owner='18205502-LEBWarehousePorter052QA.mod'
function Line($kind,$tick,$extra){$data=@{Tick=[long]$tick;site=$site;miner='1.0';porter='2.0'};foreach($k in $extra.Keys){$data[$k]=$extra[$k]};"DRY2_052 $kind "+($data|ConvertTo-Json -Compress)}
$good=@((Line 'WAREHOUSE_ABSENCE' 15 @{aliases=0}),(Line 'WAREHOUSE_REGISTER' 45 @{owner=$owner;kind='native-empty-registration-only'}),(Line 'WAREHOUSE_GRID' 60 @{owner=$owner;units=0;serializedUnits=0;width=6;height=3;product='580-gamedata.base'}),'DRY2_052 MINED {"Tick":5000,"actor":"1.0"}','DRY2_052 OUTPUT {"Tick":27000,"actor":"1.0"}',(Line 'WAREHOUSE_OUTPUT' 27000 @{units=0;serializedUnits=0;transfers=0;product='580-gamedata.base'}))
Confirm-WarehouseTwo052 $good active-two 27001
$control=@($good[0..3]+(Line 'WAREHOUSE_CONTROL' 36000 @{units=0;serializedUnits=0;transfers=0}));Confirm-WarehouseTwo052 $control control-two 36001
foreach($bad in @(
    @{lines=@($good[0..2]+$good[2..5]);arm='active-two';tick=27001},
    @{lines=@($good[0..1]+(Line 'WAREHOUSE_GRID' 59 @{owner=$owner;units=0;serializedUnits=0;width=6;height=3;product='580-gamedata.base'})+$good[3..5]);arm='active-two';tick=27001},
    @{lines=@($good[0..4]+(Line 'WAREHOUSE_OUTPUT' 27000 @{units=1;serializedUnits=1;transfers=1;product='580-gamedata.base'}));arm='active-two';tick=27001},
    @{lines=@($good[0..2]+'DRY2_052 MINED {"Tick":59,"actor":"1.0"}'+$good[4..5]);arm='active-two';tick=27001},
    @{lines=$good;arm='active-two';tick=27002}
)){$failed=$false;try{Confirm-WarehouseTwo052 $bad.lines $bad.arm $bad.tick}catch{$failed=$true};if(!$failed){throw 'Negative warehouse proof accepted'}}
'PASS warehouse two-arm evidence + 5 negative controls'
