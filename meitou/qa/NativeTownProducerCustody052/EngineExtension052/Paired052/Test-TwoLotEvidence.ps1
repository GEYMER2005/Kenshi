$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot TwoLotEvidence.ps1)
$t='18205330-LEBDryWorkshop052QA-INGAME';$o='18205332-LEBDryWorkshop052QA.mod'
$s='44.11:18205333-LEBDryWorkshop052QA-INGAME';$d='44.11:18205334-LEBDryWorkshop052QA-INGAME'
$r='1515-gamedata.base';$product='580-gamedata.base';$actor='2.0'
function Mark($label,$row){ "$label "+($row|ConvertTo-Json -Compress -Depth 8) }
$armed=@{Tick=1;mode='active-two';town=$t;owner=$o;source=$s;target=$d;raw=$r;product=$product;rate=2}
$op=Mark 'WORKSHOP052 OPERATOR' @{Tick=2;actor=$actor;record='18205335-LEBDryWorkshop052QA.mod';squad='18205336-LEBDryWorkshop052QA.mod';post=$s;nativeClass='Civilian';orders=0}
function Cut($tick,$version,$stock,$bag,$targetCount){@{Tick=$tick;Version=$version;Source=$stock;Bag=$bag;Target=$targetCount}}
$chain=@(Mark 'DRY2_052 ARMED' $armed;$op)
for($lot=1;$lot -le 2;$lot++){
  $b=10*$lot
  $id=@{actor=$actor;lot=$lot;source=$s;target=$d;raw=$r}
  $chain+=Mark 'DRY2_052 MINED' ($id+@{Tick=$b;stockBefore=0;stockAfter=1;targetCount=($lot-1)})
  $chain+=Mark 'DRY2_052 PICKUP' ($id+@{Tick=$b+1;token="lot-$lot";before=(Cut ($b+1) $b 1 0 ($lot-1));after=(Cut ($b+1) ($b+1) 0 1 ($lot-1))})
  $chain+=Mark 'DRY2_052 WALK' @{Tick=$b+2;actor=$actor;lot=$lot;holdingGoal=$true;walkFrames=2}
  $chain+=Mark 'DRY2_052 PUT' ($id+@{Tick=$b+3;token="lot-$lot";before=(Cut ($b+3) ($b+1) 0 1 ($lot-1));after=(Cut ($b+3) ($b+2) 0 0 $lot)})
}
$recipe=@{actor=$actor;site=$d;raw=$r;product=$product}
$chain+=Mark 'DRY2_052 ACCUMULATED' @{Tick=23;actor=$actor;units=2;targetCount=2;targetLevel=0;output=0}
$chain+=Mark 'DRY2_052 WORK' ($recipe+@{Tick=30;nativeRow='OperateMachinery';operators=1;count=0;level=.01;progress=.99;output=0})
$chain+=Mark 'DRY2_052 WORK' ($recipe+@{Tick=31;nativeRow='OperateMachinery';operators=1;count=0;level=.002;progress=0;output=1})
$chain+=Mark 'DRY2_052 OUTPUT' ($recipe+@{Tick=31;beforeTick=30;countBefore=0;countAfter=0;levelBefore=.01;levelAfter=.002;outputBefore=0;outputAfter=1})
$chain+=Mark 'DRY2_052 END' @{Tick=31;pass=$true;outcome='native-refinery-output';save=$false;npcOrders=0;delivered=2;output=1;residual=.002}
$pass=Confirm-DryTwo052Evidence $chain active-two 32 -CleanExit -NoSaves
if(!$pass.pass){throw 'Expected synthetic positive.'}
function Deny([scriptblock]$probe){try{&$probe|Out-Null}catch{return};throw 'Unexpected invalid acceptance.'}
Deny {Confirm-DryTwo052Evidence $chain active-two 32 -CleanExit}
Deny {Confirm-DryTwo052Evidence $chain active-two 33 -CleanExit -NoSaves}
Deny {Confirm-DryTwo052Evidence ($chain+$chain[-1]) active-two 32 -CleanExit -NoSaves}
Deny {Confirm-DryTwo052Evidence ($chain -replace 'lot-2','lot-1') active-two 32 -CleanExit -NoSaves}
Deny {Confirm-DryTwo052Evidence ($chain -notmatch 'DRY2_052 OUTPUT') active-two 32 -CleanExit -NoSaves}
Deny {Confirm-DryTwo052Evidence ($chain -replace '0.002','0.003') active-two 32 -CleanExit -NoSaves}
$armed.mode='control-two'
$control=@(Mark 'DRY2_052 ARMED' $armed;$op;Mark 'DRY2_052 MINED' @{Tick=10;actor=$actor;lot=1;source=$s;target=$d;raw=$r;stockBefore=0;stockAfter=1;targetCount=0};Mark 'DRY2_052 CONTROL' @{Tick=36;actor=$actor;source=$s;target=$d;raw=$r;product=$product;quarryStock=2;targetCount=0;targetLevel=0;output=0;npcOrders=0})
$pass=Confirm-DryTwo052Evidence $control control-two 37 -CleanExit -NoSaves -ControlHorizonTick 36
if(!$pass.pass){throw 'Expected control.'}
Deny {Confirm-DryTwo052Evidence $control control-two 37 -CleanExit -NoSaves -ControlHorizonTick 35}
'Synthetic two-lot and control strict evidence tests passed (no runtime).'
