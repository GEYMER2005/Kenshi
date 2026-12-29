[CmdletBinding()]param([string]$Driver='D:\Kenshi-LEB-Test\WarehouseTwo052-Driver-20261230-022619523')
$ErrorActionPreference='Stop'
. (Join-Path $Driver 'TwoLotArmLoop.ps1');. (Join-Path $Driver 'TwoLotEvidence.ps1');. (Join-Path $Driver 'WarehouseEvidence.ps1')
$original='D:\Kenshi-LEB-Test\WarehouseTwo052-Paired-20261230-022351266-control-two\stdout.txt';$hash=(Get-FileHash -LiteralPath $original).Hash
$cursor=New-DryTwo052Cursor $original
try{Read-DryTwo052Cursor $cursor 'control-two';$prefix=@($cursor.Lines|Where-Object {$_ -cmatch 'DRY2_052 '});if(!$cursor.Armed||$cursor.Terminal||$prefix.Count -ne 4||($prefix|Where-Object {$_ -match 'WAREHOUSE_GRID.*"Tick":61'}).Count -ne 1){throw 'Actual interrupted native prefix not exact'}}finally{$cursor.Stream.Dispose()}
if((Get-FileHash -LiteralPath $original).Hash -cne $hash){throw 'Actual history changed'}
'PASS read-only actual prefix ARMED0/ABSENCE16/REGISTER46/GRID61, no terminal'
function Mark($label,$row){"$label "+($row|ConvertTo-Json -Compress -Depth 8)}
$t='18205500-LEBWarehousePorter052QA-INGAME';$o='18205502-LEBWarehousePorter052QA.mod';$s='44.11:18205503-LEBWarehousePorter052QA-INGAME';$d='44.11:18205504-LEBWarehousePorter052QA-INGAME';$store='44.11:18205514-LEBWarehousePorter052QA-INGAME';$r='1515-gamedata.base';$product='580-gamedata.base';$actor='2.0';$porter='1.0'
$op=Mark 'WORKSHOP052 OPERATOR' @{Tick=65;actor=$actor;record='18205510-LEBWarehousePorter052QA.mod';squad='18205511-LEBWarehousePorter052QA.mod';post=$s;nativeClass='Civilian';orders=0}
function Cut($tick,$version,$stock,$bag,$targetCount){@{Tick=$tick;Version=$version;Source=$stock;Bag=$bag;Target=$targetCount}}
# Following tails are explicitly synthetic mocks, not appended to original runtime history.
$active=@(($prefix[0].Replace('control-two','active-two')))+$prefix[1..3]+$op
for($lot=1;$lot -le 2;$lot++){
  $b=100+10*$lot;$id=@{actor=$actor;lot=$lot;source=$s;target=$d;raw=$r}
  $active+=Mark 'DRY2_052 MINED' ($id+@{Tick=$b;stockBefore=0;stockAfter=1;targetCount=($lot-1)})
  $active+=Mark 'DRY2_052 PICKUP' ($id+@{Tick=$b+1;token="lot-$lot";before=(Cut ($b+1) $b 1 0 ($lot-1));after=(Cut ($b+1) ($b+1) 0 1 ($lot-1))})
  $active+=Mark 'DRY2_052 WALK' @{Tick=$b+2;actor=$actor;lot=$lot;holdingGoal=$true;walkFrames=2}
  $active+=Mark 'DRY2_052 PUT' ($id+@{Tick=$b+3;token="lot-$lot";before=(Cut ($b+3) ($b+1) 0 1 ($lot-1));after=(Cut ($b+3) ($b+2) 0 0 $lot)})
}
$recipe=@{actor=$actor;site=$d;raw=$r;product=$product}
$active+=Mark 'DRY2_052 ACCUMULATED' @{Tick=123;actor=$actor;units=2;targetCount=2;targetLevel=0;output=0}
$active+=Mark 'DRY2_052 WORK' ($recipe+@{Tick=130;nativeRow='OperateMachinery';operators=1;count=0;level=.01;progress=.99;output=0})
$active+=Mark 'DRY2_052 WORK' ($recipe+@{Tick=131;nativeRow='OperateMachinery';operators=1;count=0;level=.002;progress=0;output=1})
$active+=Mark 'DRY2_052 OUTPUT' ($recipe+@{Tick=131;beforeTick=130;countBefore=0;countAfter=0;levelBefore=.01;levelAfter=.002;outputBefore=0;outputAfter=1})
$active+=Mark 'DRY2_052 WAREHOUSE_OUTPUT' @{Tick=131;miner=$actor;porter=$porter;site=$store;units=0;serializedUnits=0;transfers=0;product=$product}
$active+=Mark 'DRY2_052 END' @{Tick=131;pass=$true;outcome='native-refinery-output';save=$false;npcOrders=0;delivered=2;output=1;residual=.002}
$control=@($prefix)+$op+(Mark 'DRY2_052 MINED' @{Tick=100;actor=$actor;lot=1;source=$s;target=$d;raw=$r;stockBefore=0;stockAfter=1;targetCount=0})+(Mark 'DRY2_052 WAREHOUSE_CONTROL' @{Tick=140;miner=$actor;porter=$porter;site=$store;units=0;serializedUnits=0;transfers=0})+(Mark 'DRY2_052 CONTROL' @{Tick=140;actor=$actor;source=$s;target=$d;raw=$r;product=$product;quarryStock=2;targetCount=0;targetLevel=0;output=0;npcOrders=0})
function TestProof($lines,$arm,$tick,$horizon){$proof=Confirm-DryTwo052Evidence $lines $arm $tick -CleanExit -NoSaves -ControlHorizonTick $horizon;if(!$proof.pass){throw 'Mock base proof refused'};Confirm-WarehouseTwo052 $lines $arm $tick}
TestProof $active active-two 132 0;TestProof $control control-two 141 140
function Deny([scriptblock]$probe){try{&$probe|Out-Null}catch{return};throw 'Unexpected invalid acceptance'}
Deny {TestProof ($active -replace 'WAREHOUSE_GRID','WAREHOUSE_UNKNOWN') active-two 132 0}
Deny {TestProof ($active -replace 'WAREHOUSE_OUTPUT','WAREHOUSE_CONTROL') active-two 132 0}
Deny {TestProof ($active -replace 'WAREHOUSE_GRID','WAREHOUSE_REGISTER') active-two 132 0}
Deny {TestProof ($active -replace '"Tick":61','"Tick":45') active-two 132 0}
Deny {TestProof ($active -replace 'DRY2_052 PUT','DRY2_052 UNKNOWN') active-two 132 0}
# Live cursor independently rejects unknown underscore, malformed JSON, and post-terminal warehouse marker.
$temp=Join-Path 'D:\Kenshi-LEB-Test' ('WarehouseMarkerMock-'+[Guid]::NewGuid().ToString('N')+'.txt')
try{
    [IO.File]::WriteAllLines($temp,[string[]]$active);$c=New-DryTwo052Cursor $temp;try{Read-DryTwo052Cursor $c active-two;if(!$c.Terminal.Pass){throw 'Synthetic native live terminal not parsed'}}finally{$c.Stream.Dispose()}
    foreach($bad in @(
       @($prefix[0],($prefix[1] -replace 'WAREHOUSE_ABSENCE','WAREHOUSE_UNKNOWN')),
       @($prefix[0],'DRY2_052 WAREHOUSE_GRID {bad}'),
       @($active+$prefix[3])
    )){[IO.File]::WriteAllLines($temp,[string[]]$bad);Deny {$x=New-DryTwo052Cursor $temp;try{Read-DryTwo052Cursor $x active-two}finally{$x.Stream.Dispose()}}}
}finally{Remove-Item -LiteralPath $temp -Force}
'PASS synthetic positive active/control plus eight strict negatives; no runtime reclassification'
