. "$PSScriptRoot\Evidence.ps1"
function Row($k,$d){'NATCAR_ROUTE052 '+$k+' '+($d|ConvertTo-Json -Compress)}
$a=Row ARMED @{origin='155-rebirth-INGAME';readOnly=$true;nativeTime=$true}
$o=Row ORIGIN @{tick=10;site='155-rebirth-INGAME';actor='184.0';squad=43;cloth=9;physicalRows=20}
$d=@{tick=15;stage='Departed';target='other';targetIndex=8;actualTownIndex=-1;actor='184.0';squad=43;sameCargo=$true;continuous=$true;cloth=9;physicalRows=20}
$r=@{tick=45;stage='Arrived';target='other';targetIndex=8;actualTownIndex=8;actualTown='other';boardTown=8;statusTown=8;travel=500;actor='184.0';squad=43;sameCargo=$true;continuous=$true;cloth=9;physicalRows=20}
$e=@{tick=45;pass=$true;reason='same-loaded-native-cargo-origin-departure-arrival';actor='184.0';readOnly=$true;writes=$false;spawned=$false;payment=$false;continuousLoaded=$true}
function Evidence {@($a,$o,(Row CUT $d),(Row CUT $r),(Row END $e))}
function Check($expected){$got=Confirm-NaturalCaravanRoute (Evidence);if($got -cne $expected){throw "unexpected $got expected $expected"};Write-Host "PASS $got"}
Check 'native-same-loaded-caravan-town-to-town-cargo-only'
$r.actor='184.1';Check native-negative;$r.actor='184.0'
$r.cloth=10;Check native-negative;$r.cloth=9
$d.actualTownIndex=7;Check native-negative;$d.actualTownIndex=-1
$r.actualTown='another';Check native-negative;$r.actualTown='other'
$r.statusTown=7;Check native-negative;$r.statusTown=8
$r.continuous=$false;Check native-negative;$r.continuous=$true
$r.travel=0;Check native-negative;$r.travel=500
$e.payment=$true;Check native-negative;$e.payment=$false
