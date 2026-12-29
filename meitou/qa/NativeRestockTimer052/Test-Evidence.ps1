. "$PSScriptRoot\Evidence.ps1"
function Row($kind,$d){'RESTOCK_TIMER052 '+$kind+' '+($d|ConvertTo-Json -Compress)}
$a=Row ARMED @{site='43.11:12-Newwworld-INGAME';readOnly=$true;daily=$false}
$before=Row CONTROL @{tick=29;site='other-native-site'}
$after=Row CONTROL @{tick=30;site='other-native-site'}
$r=@{tick=30;fill=2;passThrough=$true;initial=$false;priorCut=29;priorDue=30;priorWheat=5;generatedWheat=7;hookWheat=0}
$p=@{tick=30;beforeTick=29;beforeFill=1;afterFill=2;priorDue=30;newDue=90;beforeWheat=5;generatedWheat=7;afterWheat=7;missingWheat=1;beforeWheatRows=1;hookWheat=0;identity=$true;tradeConfound=$false;control='other-native-site'}
$e=@{tick=30;reason='native-periodic-made-wheat-and-replaced-existing-object';readOnly=$true;writes=$false;pass=$true}
function Check($expected,$actual){if($actual -cne $expected){throw "expected $expected got $actual"};Write-Host "PASS $expected"}
function Evidence { @($a,$before,(Row ROLL $r),(Row PERIODIC $p),$after,(Row END $e)) }
Check 'native-periodic-replacement-with-observed-unrelated-control' (Confirm-NativeRestockTimer (Evidence))
Check 'native-periodic-replacement-no-complete-control' (Confirm-NativeRestockTimer ((Evidence)|Where-Object {$_ -cnotmatch 'CONTROL'}))
$p.tradeConfound=$true;Check native-negative (Confirm-NativeRestockTimer (Evidence));$p.tradeConfound=$false
$p.beforeTick=28;Check native-negative (Confirm-NativeRestockTimer (Evidence));$p.beforeTick=29
$p.beforeFill=0;Check native-negative (Confirm-NativeRestockTimer (Evidence));$p.beforeFill=1
$r.passThrough=$false;Check native-negative (Confirm-NativeRestockTimer (Evidence));$r.passThrough=$true
$r.initial=$true;Check native-negative (Confirm-NativeRestockTimer (Evidence));$r.initial=$false
$p.missingWheat=0;Check native-negative (Confirm-NativeRestockTimer (Evidence));$p.missingWheat=1
$p.priorDue=31;Check native-negative (Confirm-NativeRestockTimer (Evidence));$p.priorDue=30
$p.generatedWheat=0;Check native-negative (Confirm-NativeRestockTimer (Evidence));$p.generatedWheat=7
