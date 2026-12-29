# Prospective independent receipt validator. No existing runner is wired to it.
# The proposed native samples must be produced by a reviewed in-engine observer;
# console observations alone cannot be substituted for native queue/floor state.
function Confirm-DryTwo052SpectatorContinuity {
    param([object[]]$Frames,[string]$ConsoleActor,[long]$InitialTick,[long]$FinalTick,
          [double[]]$InitialPosition,[double[]]$FinalPosition,[switch]$RunnerCommandScopeVerified,[switch]$AllowExactBootstrap)
    if(!$RunnerCommandScopeVerified){throw 'Unverified owned runner command scope.'}
    if($ConsoleActor -cnotmatch '\Ac:(?:0|[1-9][0-9]{0,9})\.(?:0|[1-9][0-9]{0,9})\z' -or
       $Frames.Count -lt 4 -or $InitialPosition.Count -ne 3 -or $FinalPosition.Count -ne 3){throw 'Missing exact receipt endpoints.'}
    $actor=$ConsoleActor.Substring(2)
    function Dist($a,$b){
        if(@($a).Count -ne 3 -or @($b).Count -ne 3){throw 'Invalid native position.'}
        $sum=0.0
        for($i=0;$i -lt 3;$i++){
            if($null -eq $a[$i] -or $null -eq $b[$i] -or
               ![double]::IsFinite([double]$a[$i]) -or ![double]::IsFinite([double]$b[$i])){
                throw 'Missing or non-finite native receipt coordinates.'
            }
            $sum+=([double]$a[$i]-[double]$b[$i])*([double]$a[$i]-[double]$b[$i])
        }
        [Math]::Sqrt($sum)
    }
    $first=$Frames[0]
    # Native bootstrap is recorded at tick 0, before the controlled pause
    # reaches the console; the live start may already be exactly tick 1.
    # This is not a general permission to use a prior position sample.
    $oneBootTickJoin=$AllowExactBootstrap -and $first.tick -eq 0 -and $InitialTick -eq 1 -and $first.floorAttested -eq $false
    if(($first.tick -lt $InitialTick -and !$oneBootTickJoin) -or $first.tick-$InitialTick -gt 30 -or
       (Dist $first.position $InitialPosition) -gt .5){throw 'No independent near-start native sample.'}
    $previous=$null;$anchor=$null;$settledTick=$null;$candidate=$null;$stable=0;$bootstrap=$false;$bootstrapNav=$null;$awaitBootstrapFloor=$false
    foreach($f in $Frames){
        foreach($key in 'player','soleSelected','alive','inCombat','awake','outdoors','nativeIdle',
                      'nativeMoveOrder','nativeFollowOrder','floorAttested'){
            if($f.$key -isnot [bool]){throw "Missing exact native flag $key."}
        }
        foreach($key in 'tick','nativeOrderCount','nativePendingWorldCommands'){
            if($f.$key -isnot [int] -and $f.$key -isnot [long]){throw "Missing exact native integer $key."}
        }
        if($f.actor -cne $actor -or $f.record -cne '1533661-rebirth.mod' -or $f.writes -ne $false -or $f.zone -cne '44.11' -or
           $f.player -ne $true -or $f.soleSelected -ne $true -or $f.alive -ne $true -or
           $f.inCombat -ne $false -or $f.awake -ne $true -or $f.outdoors -ne $true -or
           $f.nativeIdle -ne $true -or $f.nativeOrderCount -ne 0 -or $f.nativeMoveOrder -ne $false -or
           $f.nativeFollowOrder -ne $false -or $f.nativePendingWorldCommands -ne 0){
            throw 'Lost exact native identity, availability, outdoor floor or no-order predicate.'
        }
        if($AllowExactBootstrap){
            foreach($key in 'meshPending','navReady'){
                if($f.$key -isnot [bool]){throw "Missing exact native navigation flag $key."}
            }
            foreach($key in 'zoneActive','zoneLoaded','zoneRequested'){
                if($null -ne $f.$key -and $f.$key -isnot [bool]){throw "Invalid native zone flag $key."}
            }
            $expectedNav=$f.zoneActive -eq $true -and $f.zoneLoaded -eq $true -and $f.zoneRequested -eq $true -and !$f.meshPending
            if($expectedNav -ne $f.navReady -or ($f.floorAttested -and !$expectedNav)){throw 'Inconsistent native navigation receipt.'}
        }
        if(!$f.floorAttested){
            if(!$AllowExactBootstrap -or $previous -or ($InitialTick -ne 0 -and !$oneBootTickJoin) -or $f.tick -ne 0 -or $f.navReady -or
               !($f.meshPending -or ($f.zoneActive -is [bool] -and !$f.zoneActive) -or
                 ($f.zoneLoaded -is [bool] -and !$f.zoneLoaded) -or ($f.zoneRequested -is [bool] -and !$f.zoneRequested))){
                throw 'Unattested native floor outside exact tick-zero navigation bootstrap.'
            }
            $bootstrap=$true;$awaitBootstrapFloor=$true
            $bootstrapNav=[pscustomobject]@{zoneActive=$f.zoneActive;zoneLoaded=$f.zoneLoaded;
                zoneRequested=$f.zoneRequested;meshPending=$f.meshPending;tick=$f.tick}
            $previous=$f;continue
        }
        if($awaitBootstrapFloor){
            if($f.tick -ne 30 -or !$f.navReady -or (Dist $f.position $previous.position) -gt .35){
                throw 'Tick-zero bootstrap did not materialize the same native floor by tick 30.'
            }
            $awaitBootstrapFloor=$false
        }
        if($previous){
            if($f.tick -le $previous.tick -or $f.tick-$previous.tick -gt 30){
                throw 'Native spectator sample gap.'
            }
            if((Dist $f.position $previous.position) -gt 2){throw 'Unexplained spectator displacement between native samples.'}
        }
        if((Dist $f.position $InitialPosition) -gt 8 -or [Math]::Abs([double]$f.position[1]-[double]$InitialPosition[1]) -gt 2){
            throw 'Spectator outside narrow native spawn settlement envelope.'
        }
        if(!$anchor){
            if($f.tick-$InitialTick -gt 300){throw 'No bounded native spawn settlement.'}
            if(!$candidate -or (Dist $f.position $candidate) -gt .35){$candidate=@($f.position);$stable=1}
            else{$stable++}
            if($stable -ge 3){$anchor=@($f.position);$settledTick=$f.tick}
        }elseif((Dist $f.position $anchor) -gt 5){throw 'Spectator left the separately sampled settled native anchor.'}
        $previous=$f
    }
    if($awaitBootstrapFloor -or !$anchor -or $FinalTick -lt $previous.tick -or $FinalTick-$previous.tick -gt 30 -or
       (Dist $previous.position $FinalPosition) -gt .5 -or (Dist $FinalPosition $anchor) -gt 5){
        throw 'Missing independent final settled spectator receipt.'
    }
    [pscustomobject]@{pass=$true;actor=$ConsoleActor;settledTick=$settledTick;settledAnchor=$anchor;
        firstNativeTick=$first.tick;lastNativeTick=$previous.tick;sampleCount=$Frames.Count;
        separatelyObserved=$true;oneBootTickJoin=$oneBootTickJoin;initialConsoleTick=$InitialTick;bootstrapFloorPending=$bootstrap;bootstrapNav=$bootstrapNav;mechanismOfDisplacement='not-inferred'}
}

function Read-DryTwo052SpectatorFrames([string[]]$Lines) {
    foreach($line in $Lines){
        if($line -cmatch 'DRY2_SPECTATOR052 FRAME (?<json>\{.*\})\s*$'){
            $Matches.json|ConvertFrom-Json
        }elseif($line -cmatch 'DRY2_SPECTATOR052 '){throw 'Malformed or native INVALID spectator marker.'}
    }
}
