$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot SpectatorContinuity.ps1)
function Frame($t,$z){
    [pscustomobject]@{tick=$t;actor='0.0';record='1533661-rebirth.mod';writes=$false;zone='44.11';player=$true;soleSelected=$true;alive=$true;
        inCombat=$false;awake=$true;outdoors=$true;nativeIdle=$true;nativeOrderCount=0;nativeMoveOrder=$false;
        nativeFollowOrder=$false;nativePendingWorldCommands=0;floorAttested=$true;position=@(56300,972.3,$z)}
}
# Explicitly synthetic walk-free settlement-shaped receipt; not a replay of a real session.
$f=@((Frame 0 -94020);(Frame 30 -94021.7);(Frame 60 -94023.4);(Frame 90 -94025.1);
    (Frame 120 -94025.2);(Frame 150 -94025.2);(Frame 180 -94025.2);(Frame 210 -94025.2))
$start=@(56300,972.3,-94020);$end=@(56300,972.3,-94025.2)
function Check($rows){Confirm-DryTwo052SpectatorContinuity $rows c:0.0 0 211 $start $end -RunnerCommandScopeVerified}
if(!(Check $f).pass){throw 'Synthetic native settlement should qualify.'}
function Deny([scriptblock]$probe){try{&$probe|Out-Null}catch{return};throw 'Unexpected invalid receipt accepted.'}
Deny {Check @($f[0],$f[-1])}
$f[4].nativeOrderCount=1;Deny {Check $f};$f[4].nativeOrderCount=0
$f[4].floorAttested=$false;Deny {Check $f};$f[4].floorAttested=$true
$f[4].actor='1.0';Deny {Check $f};$f[4].actor='0.0'
$f[4].zone='44.12';Deny {Check $f};$f[4].zone='44.11'
$f[4].position=@(56300,972.3,-94030);Deny {Check $f}
$line='DRY2_SPECTATOR052 FRAME '+((Frame 0 -94020)|ConvertTo-Json -Compress)
if(@(Read-DryTwo052SpectatorFrames @($line)).Count -ne 1){throw 'Native wire fixture parsing failed.'}
Deny {Read-DryTwo052SpectatorFrames @('DRY2_SPECTATOR052 INVALID {"tick":0}') }
Deny {Confirm-DryTwo052SpectatorContinuity $f c:0.0 0 211 $start $end}
'Prospective native spectator receipt synthetic checks passed. No runtime or old result override.'

$bootstrapFrames=@(0,30,60,90,120|ForEach-Object {
    $q=Frame $_ -94020
    $q|Add-Member -NotePropertyName zoneActive -NotePropertyValue ($_ -ne 0)
    $q|Add-Member -NotePropertyName zoneLoaded -NotePropertyValue ($_ -ne 0)
    $q|Add-Member -NotePropertyName zoneRequested -NotePropertyValue $true
    $q|Add-Member -NotePropertyName meshPending -NotePropertyValue ($_ -eq 0)
    $q|Add-Member -NotePropertyName navReady -NotePropertyValue ($_ -ne 0)
    $q.floorAttested=$_ -ne 0
    $q
})
function Bootstrap($rows){Confirm-DryTwo052SpectatorContinuity -Frames $rows -ConsoleActor c:0.0 -InitialTick 0 -FinalTick 121 -InitialPosition $start -FinalPosition $start -RunnerCommandScopeVerified -AllowExactBootstrap}
$ok=Bootstrap $bootstrapFrames
if(!$ok.pass -or !$ok.bootstrapFloorPending -or $ok.settledTick -ne 90){throw 'Expected one tick-zero navigation bootstrap.'}
Deny {Confirm-DryTwo052SpectatorContinuity -Frames $bootstrapFrames -ConsoleActor c:0.0 -InitialTick 0 -FinalTick 121 -InitialPosition $start -FinalPosition $start -RunnerCommandScopeVerified}
$bootstrapFrames[1].floorAttested=$false; Deny {Bootstrap $bootstrapFrames};$bootstrapFrames[1].floorAttested=$true
$bootstrapFrames[1].position=@(56300,972.3,-94020.5);Deny {Bootstrap $bootstrapFrames};$bootstrapFrames[1].position=$start
$bootstrapFrames[2].floorAttested=$false;Deny {Bootstrap $bootstrapFrames};$bootstrapFrames[2].floorAttested=$true
$bootstrapFrames[0].actor='1.0';Deny {Bootstrap $bootstrapFrames};$bootstrapFrames[0].actor='0.0'
$bootstrapFrames[0].meshPending=$false;$bootstrapFrames[0].zoneActive=$true;$bootstrapFrames[0].zoneLoaded=$true;$bootstrapFrames[0].navReady=$true
Deny {Bootstrap $bootstrapFrames}
'Synthetic startup-floor allowance and strict denial cases passed; no archived reinterpretation.'
