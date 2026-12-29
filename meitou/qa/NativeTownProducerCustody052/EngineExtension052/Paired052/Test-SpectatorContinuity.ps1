$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot SpectatorContinuity.ps1)
function Frame($t,$z){
    [pscustomobject]@{tick=$t;actor='0.0';zone='44.11';player=$true;soleSelected=$true;alive=$true;
        inCombat=$false;awake=$true;outdoors=$true;nativeIdle=$true;nativeOrderCount=0;nativeMoveOrder=$false;
        nativeFollowOrder=$false;playerCommandsIssued=0;floorAttested=$true;position=@(56300,972.3,$z)}
}
# Explicitly synthetic walk-free settlement-shaped receipt; not a replay of a real session.
$f=@((Frame 0 -94020);(Frame 30 -94021.7);(Frame 60 -94023.4);(Frame 90 -94025.1);
    (Frame 120 -94025.2);(Frame 150 -94025.2);(Frame 180 -94025.2);(Frame 210 -94025.2))
$start=@(56300,972.3,-94020);$end=@(56300,972.3,-94025.2)
function Check($rows){Confirm-DryTwo052SpectatorContinuity $rows c:0.0 0 211 $start $end}
if(!(Check $f).pass){throw 'Synthetic native settlement should qualify.'}
function Deny([scriptblock]$probe){try{&$probe|Out-Null}catch{return};throw 'Unexpected invalid receipt accepted.'}
Deny {Check @($f[0],$f[-1])}
$f[4].nativeOrderCount=1;Deny {Check $f};$f[4].nativeOrderCount=0
$f[4].floorAttested=$false;Deny {Check $f};$f[4].floorAttested=$true
$f[4].actor='1.0';Deny {Check $f};$f[4].actor='0.0'
$f[4].zone='44.12';Deny {Check $f};$f[4].zone='44.11'
$f[4].position=@(56300,972.3,-94030);Deny {Check $f}
'Prospective native spectator receipt synthetic checks passed. No runtime or old result override.'
