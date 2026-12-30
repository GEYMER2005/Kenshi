. (Join-Path $PSScriptRoot 'Evidence.ps1')
function Row($route,$tick,$buyer,$seller){
 $keep=$route -ceq 'AlreadyCountedNativeDelivered'
 @{tick=[long]$tick;beforeTick=$tick-1;callbackTick=$tick;endTick=$tick;route=$route;Town='native-town';building='native-home';townRecord='native-town-record';ownerRecord='native-owner';buildingRecord='native-building';actor='1.0';buyerSquad=$buyer;sellerSquad=$seller;owner=9;members=@('1.0','2.0');site='native-grid';counter='native-counter';record='native-item';Units=1;price=25;digest=('A'*64);buyerBefore=100;buyerAfter=75;sellerBefore=1000;sellerAfter=1025;playerBefore=750;playerAfter=750;stockBefore=3;stockAfter=2;bagBefore=0;bagAfter=[int]$keep;sameGrid=$true;sameBag=$true;sameWorld=$true;sameContact=$true;sameObject=$keep;confounded=$false;delivered=$keep;retained=$keep;readOnly=$true;writes=$false;delivery=$false;marketWrites=0}
}
function Frame($kind,$data){"NATIVE_PAID_FLOW052 $kind "+($data|ConvertTo-Json -Compress -Depth 10)}
$arm=Frame ARMED @{tick=0;generic=$true;systemLast=$true;readOnly=$true}
$end=@{tick=61;reason='native-both-paid-routes-witnessed';pass=$true;consumed=1;retained=1;qualified=2;callbacks=2;readOnly=$true;writes=$false;marketWrites=0;orders=0;delivery=$false}
$a=Row 'EligibleConsumedOnly' 60 20 17;$b=Row 'AlreadyCountedNativeDelivered' 61 20 17
function Status($x,$y,$e){Confirm-NativePaidFlow052 @($arm,(Frame PAID $x),(Frame PAID $y),(Frame END $e))}
if((Status $a $b $end) -cne 'native-both-paid-routes-witnessed'){throw 'both exact paid routes rejected'}
foreach($wrong in @(@{buyerAfter=74},@{stockAfter=3},@{bagAfter=1},@{marketWrites=1},@{beforeTick=58},@{confounded=$true})){
 $x=$a.Clone();foreach($k in $wrong.Keys){$x[$k]=$wrong[$k]}
 if((Status $x $b $end) -cne 'native-negative'){throw "False consumed acceptance: $wrong"}
}
foreach($wrong in @(@{bagAfter=0},@{sameObject=$false},@{route='EligibleConsumedOnly'},@{delivery=$true})){
 $x=$b.Clone();foreach($k in $wrong.Keys){$x[$k]=$wrong[$k]}
 if((Status $a $x $end) -cne 'native-negative'){throw "False retained acceptance: $wrong"}
}
$b2=Row 'AlreadyCountedNativeDelivered' 60 21 17
if((Status $a $b2 $end) -cne 'native-negative'){throw 'same tick shared seller accepted'}
$partial=$end.Clone();$partial.pass=$false;$partial.reason='native-one-paid-route-timeout';$partial.retained=0;$partial.qualified=1
if((Confirm-NativePaidFlow052 @($arm,(Frame PAID $a),(Frame END $partial))) -cne 'native-one-paid-route-witnessed'){throw 'partial is not distinguished'}
if((Confirm-NativePaidFlow052 @($arm,(Frame PAID $a))) -cne 'native-negative'){throw 'missing terminal accepted'}
'PASS generic paid evidence positives + 13 negative or partial cases.'
