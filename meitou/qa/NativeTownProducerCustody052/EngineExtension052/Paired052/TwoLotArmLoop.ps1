# Separate control loop. Caller owns the approved D process, lease, pinned packet,
# exact loopback channel and cleanup; this file never opens or starts a process.
function New-DryTwo052Cursor([string]$Path) {
    $stream=[IO.File]::Open($Path,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
    @{Stream=$stream;Tail=[Collections.Generic.List[byte]]::new();
      Lines=[Collections.Generic.List[string]]::new();Terminal=$null;LegacyEnd=$null;Armed=$false;ConsoleStepTick=-1L;ConsoleStepCount=0;StartupFloor=$null}
}
function Read-DryTwo052Cursor($Cursor,[string]$Arm) {
    $s=$Cursor.Stream
    if($s.Length -lt $s.Position){throw 'Native log truncated during exact arm.'}
    if($s.Length -gt 33554432){throw 'Native paired stream exceeds 32 MiB.'}
    $left=$s.Length-$s.Position # one immutable byte horizon; never wait on writer
    $buffer=[byte[]]::new(8192)
    $utf=[Text.UTF8Encoding]::new($false,$true)
    while($left -gt 0){
        $n=$s.Read($buffer,0,[int][Math]::Min($buffer.Length,$left))
        if(!$n){throw 'Native log shrank during read.'}
        $left-=$n
        for($i=0;$i -lt $n;$i++){
            $c=$buffer[$i]
            if($c -ne 10){
                $Cursor.Tail.Add($c)
                if($Cursor.Tail.Count -gt 65536){throw 'Native log record exceeds 64 KiB.'}
                continue
            }
            $line=$utf.GetString($Cursor.Tail.ToArray()).TrimEnd([char]13)
            $Cursor.Tail.Clear()
            if($line -cmatch 'DRY2_SPECTATOR052 FRAME (?<json>\{"tick":30,.*\})\s*$'){
                if($Cursor.StartupFloor){throw 'Duplicate exact native startup floor sample.'}
                $Cursor.StartupFloor=$Matches.json|ConvertFrom-Json -AsHashtable
            }
            if($line -cmatch '\Aconsole\s+stepped (?<count>1|150) ticks? to (?<tick>[0-9]+)\s*\z'){
                $Cursor.ConsoleStepTick=[long]$Matches.tick;$Cursor.ConsoleStepCount=[int]$Matches.count
            }
            if($line -cmatch 'DRY2_052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'){
                $kind=$Matches.kind;$d=$Matches.json|ConvertFrom-Json -AsHashtable
                if($d.Tick -isnot [long] -or $d.Tick -lt 0 -or
                   ($d.Contains('mode') -and $d.mode -cne $Arm)){throw 'Invalid native clock or mixed arm marker.'}
                if($Cursor.Terminal){throw 'Native two-lot marker after terminal.'}
                if($kind -ceq 'ARMED'){
                    if($Cursor.Armed -or $d.mode -cne $Arm){throw 'Invalid/duplicate exact arm.'}
                    $Cursor.Armed=$true
                }elseif(!$Cursor.Armed){throw 'Native event before exact arm.'}
                if($kind -ceq 'END' -or $kind -ceq 'CONTROL'){
                    if($kind -ceq 'END' -and $d.pass -isnot [bool]){throw 'END missing explicit boolean disposition.'}
                    if($kind -ceq 'CONTROL' -and $Arm -cne 'control-two'){throw 'CONTROL in active arm.'}
                    if($kind -ceq 'END' -and $Arm -ceq 'control-two' -and $d.pass){throw 'Control positive requires exact CONTROL witness.'}
                    $Cursor.Terminal=@{Kind=$kind;Data=$d;BatchedFailure=$false;Pass=($kind -ceq 'CONTROL' -or $d.pass -eq $true)}
                }
                $Cursor.Lines.Add($line)
            }elseif($line -cmatch 'DRY2_052 '){throw 'Malformed native two-lot marker.'}
            elseif($Arm -ceq 'active-two' -and $line -cmatch 'DRY_CARRY052 END(?:\s|$)'){
                if($Cursor.LegacyEnd -or $line -cnotmatch 'DRY_CARRY052 END (?<json>\{.*\})\s*$'){
                    throw 'Malformed or repeated legacy DRY_CARRY052 END in the two-lot active arm.'
                }
                $legacy=$Matches.json|ConvertFrom-Json -AsHashtable
                if($legacy.Tick -isnot [long] -or $legacy.Tick -lt 0 -or
                   ($legacy.Contains('mode') -and $legacy.mode -cne $Arm)){
                    throw 'Invalid legacy DRY_CARRY052 END clock or arm in two-lot active.'
                }
                $Cursor.LegacyEnd=$legacy
            }
            elseif($line -cmatch 'WORKSHOP052 OPERATOR '){$Cursor.Lines.Add($line)}
        }
    }
}

function Assert-DryTwo052TerminalPair($Cursor){
    if($Cursor.LegacyEnd -and (!$Cursor.Terminal -or $Cursor.Terminal.Kind -cne 'END' -or
        $Cursor.Terminal.Data.Tick -ne $Cursor.LegacyEnd.Tick)){
        throw "Unexpected legacy DRY_CARRY052 END without same-tick DRY2_052 END at native tick $($Cursor.LegacyEnd.Tick)."
    }
}

# Exact command callback signature: invoke with 'step 1' or 'observe --radius 1800'
# and return the validated loopback response DATA (not the envelope).
function Invoke-DryTwo052ArmLoop {
    param([string]$LogPath,[ValidateSet('active-two','control-two')][string]$Arm,
          [long]$InitialTick,[long]$AbsoluteTickCap,[long]$ControlHorizonTick,
          [ValidateRange(1,1800)][int]$WallSeconds,[scriptblock]$Ask,[switch]$PaceNativeStartup,[ValidateRange(0,1000)][int]$StartupDelayMilliseconds=250)
    if($InitialTick -lt 0 -or $AbsoluteTickCap -le $InitialTick -or !$Ask -or
       ($Arm -ceq 'control-two' -and ($ControlHorizonTick -le $InitialTick -or $ControlHorizonTick -ge $AbsoluteTickCap))){
        throw 'Invalid explicit native arm budget.'
    }
    if($PaceNativeStartup -and $InitialTick -gt 1){throw 'Native startup pace requires exact tick zero or one.'}
    $cursor=New-DryTwo052Cursor $LogPath
    $time=[Diagnostics.Stopwatch]::StartNew();$tick=$InitialTick
    try {
        Read-DryTwo052Cursor $cursor $Arm
        Assert-DryTwo052TerminalPair $cursor
        if(!$cursor.Armed){throw 'Exact arm not present in the owned native stream.'}
        while(!$cursor.Terminal){
            if($tick -ge $AbsoluteTickCap -or $time.Elapsed.TotalSeconds -ge $WallSeconds){
                throw 'No exact terminal within opted-in native/wall budget.'
            }
            # Only inert control may batch. Final control handoff, and every
            # active cut, retain the exactly one-tick native barrier.
            if($cursor.Tail.Count){throw 'Incomplete native stdout record before a new tick.'}
            $startup=$PaceNativeStartup -and $tick -le 30
            if($startup -and $StartupDelayMilliseconds){Start-Sleep -Milliseconds $StartupDelayMilliseconds}
            $count=if(!$startup -and $Arm -ceq 'control-two' -and $tick+150 -le $ControlHorizonTick){150}else{1}
            $batchStart=$tick
            $reply=&$Ask "step $count"
            if($reply.tick -isnot [long] -or $reply.tick -ne ($tick+$count)){
                throw 'Owned native control did not advance exactly the authorized step size.'
            }
            $tick=$reply.tick
            $flush=[Diagnostics.Stopwatch]::StartNew()
            do{
                Read-DryTwo052Cursor $cursor $Arm
                if($cursor.ConsoleStepTick -eq $tick -and $cursor.ConsoleStepCount -eq $count -and !$cursor.Tail.Count){break}
                if($cursor.ConsoleStepTick -gt $tick -or $flush.Elapsed.TotalSeconds -ge 3){
                    throw 'Owned native stdout did not complete the matching authorized control cut.'
                }
                Start-Sleep -Milliseconds 10
            }while($true)
            Assert-DryTwo052TerminalPair $cursor
            # Do not relax the independent spectator validator or skip a bad frame.
            # Native tick 30 must have an exact ready, attested floor; stop early if the
            # asynchronous zone loader has not finished by then despite paced startup.
            if($startup -and $tick -eq 31){
                $f=$cursor.StartupFloor
                if(!$f -or $f.tick -ne 30 -or $f.floorAttested -ne $true -or $f.navReady -ne $true -or
                   $f.zoneActive -ne $true -or $f.zoneLoaded -ne $true -or $f.zoneRequested -ne $true -or $f.meshPending -ne $false){
                    throw 'Paced startup did not attest the exact native floor at tick 30.'
                }
            }
            if($cursor.Terminal -and $count -gt 1){
                $cut=$cursor.Terminal
                if($cut.Pass -or $cut.Kind -cne 'END' -or
                   $cut.Data.Tick -lt $batchStart -or $cut.Data.Tick -ge $tick){
                    throw 'Unexpected early or false-clock terminal in passive batch.'
                }
                $cut.BatchedFailure=$true
            }
        }
        $terminal=$cursor.Terminal
        if((!$terminal.BatchedFailure -and $tick -ne ($terminal.Data.Tick+1)) -or
           ($terminal.Kind -ceq 'CONTROL' -and $terminal.Data.Tick -ne $ControlHorizonTick)){
            throw 'Native terminal and no-next-tick or control-horizon boundary disagree.'
        }
        $final=&$Ask 'observe --radius 1800'
        if($final.tick -isnot [long] -or $final.tick -ne $tick -or $final.paused -ne $true){
            throw 'Exact terminal observation moved the native clock or was not paused.'
        }
        Read-DryTwo052Cursor $cursor $Arm
        Assert-DryTwo052TerminalPair $cursor
        if($cursor.Tail.Count){throw 'Incomplete native record at final pause.'}
        [pscustomobject]@{arm=$Arm;pass=$terminal.Pass;terminal=$terminal;final=$final;
            elapsedSeconds=$time.Elapsed.TotalSeconds;lines=$cursor.Lines.ToArray()}
    }finally{$cursor.Stream.Dispose()}
}
