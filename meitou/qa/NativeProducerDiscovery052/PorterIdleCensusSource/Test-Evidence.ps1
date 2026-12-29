. "$PSScriptRoot\Evidence.ps1"
function Row($k,$d){'PORTERIDLE052 '+$k+' '+($d|ConvertTo-Json -Compress)}
$a=Row ARMED @{nativeGoal=37211;desire=0;readOnly=$true;startsPermitted=$false};$v=Row VIRGIN @{tick=1;virgin=$true;stock=0};$m=Row MINER @{tick=2;actor='2.0';nativeOperate=$true};$s=Row STOCK @{tick=3;miner='2.0';stock=1}
$e=@{tick=24000;pass=$true;reason='bounded-census-complete';readOnly=$true;startsPermitted=$false;unexpected=0;virgin=$true;stockNoted=$true;minerWitness=$true;porter='1.0';sourceSamples=100;maxStock=2;admission=$false;walked=$false;custody=$false;strictSchedule=4;patrolSchedule=40;aligned30=0;askTotal=50;askStrict=1;askPatrol=20;askNoExactStamp=1;askStateChanged=0}
function Evidence {@($a,$v,$m,$s,(Row END $e))}
function Check($expected){$got=Confirm-IdleCensus (Evidence);if($got -cne $expected){throw "unexpected $got expected $expected"};Write-Host "PASS $got"}
Check 'native-passive-census-observed-exact-patrol-asks-no-admission';$e.askPatrol=0;Check 'native-passive-census-no-exact-patrol-ask-no-admission';$e.askPatrol=20
$e.unexpected=1;Check native-negative;$e.unexpected=0
$e.admission=$true;Check native-negative;$e.admission=$false
$e.porter='2.0';Check native-negative;$e.porter='1.0'
$e.askPatrol=51;Check native-negative;$e.askPatrol=20
$e.reason='porter-generation-changed';Check native-negative;$e.reason='bounded-census-complete'
