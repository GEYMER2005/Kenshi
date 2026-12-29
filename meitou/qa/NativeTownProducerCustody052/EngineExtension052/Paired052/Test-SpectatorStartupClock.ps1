[CmdletBinding()]
param([string]$FailedArchive,[string]$PassedArchive)
$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot SpectatorContinuity.ps1)
function Receipt($path,[long]$expectedInitial) {
    $observed=@(Get-Content -LiteralPath (Join-Path $path 'control.jsonl') |
        ForEach-Object {$_|ConvertFrom-Json} |
        Where-Object {$_.data.squadCount -eq 1})
    if($observed.Count -ne 2 -or $observed[0].data.tick -ne $expectedInitial){
        throw 'Historical fixture does not match expected bootstrap console tick.'
    }
    $start=$observed[0].data;$end=$observed[-1].data
    $frames=@(Read-DryTwo052SpectatorFrames (Get-Content -LiteralPath (Join-Path $path 'stdout.txt')))
    $r=Confirm-DryTwo052SpectatorContinuity -Frames $frames -ConsoleActor $start.squad[0].id -InitialTick $start.tick -FinalTick $end.tick `
        -InitialPosition $start.squad[0].position -FinalPosition $end.squad[0].position -RunnerCommandScopeVerified -AllowExactBootstrap
    if(!$r.pass -or $r.oneBootTickJoin -ne ($expectedInitial -eq 1)){throw 'Unexpected prospective receipt predicate.'}
    function Deny([scriptblock]$probe){try{&$probe|Out-Null}catch{return};throw 'Unexpected invalid bootstrap accepted.'}
    Deny {Confirm-DryTwo052SpectatorContinuity -Frames $frames -ConsoleActor $start.squad[0].id -InitialTick 2 -FinalTick $end.tick `
        -InitialPosition $start.squad[0].position -FinalPosition $end.squad[0].position -RunnerCommandScopeVerified -AllowExactBootstrap}
    function Replay {
        Confirm-DryTwo052SpectatorContinuity -Frames $frames -ConsoleActor $start.squad[0].id -InitialTick $start.tick -FinalTick $end.tick `
            -InitialPosition $start.squad[0].position -FinalPosition $end.squad[0].position -RunnerCommandScopeVerified -AllowExactBootstrap
    }
    $originalActor=$frames[0].actor;$frames[0].actor='999.0';Deny {Replay};$frames[0].actor=$originalActor
    $frames[0].nativeOrderCount=1;Deny {Replay};$frames[0].nativeOrderCount=0
    $frames[0].position[0]+=1;Deny {Replay};$frames[0].position[0]-=1
    if($expectedInitial -eq 1){
        Deny {Confirm-DryTwo052SpectatorContinuity -Frames $frames -ConsoleActor $start.squad[0].id -InitialTick $start.tick -FinalTick $end.tick `
           -InitialPosition $start.squad[0].position -FinalPosition $end.squad[0].position -RunnerCommandScopeVerified}
    }
}
if($FailedArchive){Receipt $FailedArchive 1}
if($PassedArchive){Receipt $PassedArchive 0}
'Archived observations replayed as prospective predicate fixtures only; original run results unchanged.'
