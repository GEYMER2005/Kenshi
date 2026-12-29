$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot Evidence.ps1)
function Row($kind,$d){"NPC_SHOP_EXIT052 $kind "+($d|ConvertTo-Json -Compress)}
$a=Row ARMED @{site='43.11:12-Newwworld-INGAME'}
$p=@{Tick=80;actor='9.0';Site='fixture';Record='test-item';Units=1;Price=40;Delivered=$true;
 buyerBefore=100;buyerAfter=60;sellerBefore=50;sellerAfter=90;stockBefore=2;stockAfter=1;bagBefore=0;bagAfter=1;digest=('A'*64)}
$x=@{tick=100;paidTick=80;actor='9.0';record='test-item';digest=('A'*64);bag=1;buyerMoney=60;distance=18;nativeOutdoor=$true}
$z=@{tick=100;pass=$true;reason='native-paid-retained-same-buyer-exit';actor='9.0';readOnly=$true;writes=$false}
function Test-Set($want){if((Confirm-NativeNpcShopExit @($a;(Row PAID $p);(Row EXIT $x);(Row END $z))) -cne $want){throw 'Unexpected receipt decision'}}
Test-Set 'native-paid-retained-same-buyer-exit'
$p.buyerAfter=61;Test-Set 'native-negative';$p.buyerAfter=60
$p.stockAfter=2;Test-Set 'native-negative';$p.stockAfter=1
$x.actor='10.0';Test-Set 'native-negative';$x.actor='9.0'
$x.nativeOutdoor=$false;Test-Set 'native-negative';$x.nativeOutdoor=$true
$p.Delivered=$false;$z.pass=$false;Test-Set 'native-measured-payment-consumed-no-cargo'
'Synthetic receipt/cash/stock/actor/exit/consumed cases passed. No native launch.'
