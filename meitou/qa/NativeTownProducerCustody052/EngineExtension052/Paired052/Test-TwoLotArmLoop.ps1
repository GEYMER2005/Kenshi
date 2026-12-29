$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot TwoLotArmLoop.ps1)
$log=Join-Path $PSScriptRoot ('mock-two-'+[Guid]::NewGuid().ToString('N')+'.txt')
try{
    function Check($arm,$kind,$positive){
        [IO.File]::WriteAllText($log,"DRY2_052 ARMED {`"Tick`":1,`"mode`":`"$arm`"}`n")
        $script:calls=[Collections.Generic.List[string]]::new()
        $callback={
            param($cmd)
            $script:calls.Add($cmd)
            if($cmd -ceq 'step 1'){
                $flag=$positive.ToString().ToLowerInvariant()
                [IO.File]::AppendAllText($log,"DRY2_052 $kind {`"Tick`":2,`"pass`":$flag}`nconsole  stepped 1 ticks to 3`n")
                return @{tick=3L}
            }
            return @{tick=3L;paused=$true}
        }
        $r=Invoke-DryTwo052ArmLoop -LogPath $log -Arm $arm -InitialTick 2 -AbsoluteTickCap 12 -ControlHorizonTick $(if($arm -ceq 'control-two'){2L}else{0L}) -WallSeconds 3 -Ask $callback
        if($r.pass -ne $positive -or ($script:calls -join ',') -cne 'step 1,observe --radius 1800'){throw 'Terminal advanced another step.'}
    }
    # Control horizon must follow initial tick, so exercise its own two-step sequence.
    Check active-two END $true
    Check active-two END $false
    [IO.File]::WriteAllText($log,"DRY2_052 ARMED {`"Tick`":1,`"mode`":`"control-two`"}`n")
    $script:mockTick=2L
    $control=Invoke-DryTwo052ArmLoop -LogPath $log -Arm control-two -InitialTick 2 -AbsoluteTickCap 12 -ControlHorizonTick 3 -WallSeconds 3 -Ask {
        param($cmd)
        if($cmd -ceq 'step 1'){
            $script:mockTick++
            if($script:mockTick -eq 4){[IO.File]::AppendAllText($log,"DRY2_052 CONTROL {`"Tick`":3}`n")}
            [IO.File]::AppendAllText($log,"console  stepped 1 ticks to $script:mockTick`n")
        }
        return @{tick=$script:mockTick;paused=$true}
    }
    if(!$control.pass -or $script:mockTick -ne 4){throw 'Control horizon failed.'}
    [IO.File]::WriteAllText($log,"DRY2_052 ARMED {`"Tick`":1,`"mode`":`"active-two`"}`nDRY2_052 EN")
    $blocked=$false
    try{Invoke-DryTwo052ArmLoop -LogPath $log -Arm active-two -InitialTick 2 -AbsoluteTickCap 12 -WallSeconds 3 -Ask {throw 'No callback allowed'}|Out-Null}
    catch{$blocked=$_.Exception.Message -like 'Incomplete native stdout*'}
    if(!$blocked){throw 'Partial native line did not block next tick.'}
    foreach($fail in $false,$true){
        [IO.File]::WriteAllText($log,"DRY2_052 ARMED {`"Tick`":1,`"mode`":`"control-two`"}`n")
        $script:mockTick=2L
        $script:stepCuts=[Collections.Generic.List[int]]::new()
        $batched=Invoke-DryTwo052ArmLoop -LogPath $log -Arm control-two -InitialTick 2 -AbsoluteTickCap 155 -ControlHorizonTick 154 -WallSeconds 3 -Ask {
            param($cmd)
            if($cmd -match '^step (1|150)$'){
                $n=[int]$Matches[1];$script:stepCuts.Add($n);$script:mockTick+=$n
                if($fail -and $n -eq 150){[IO.File]::AppendAllText($log,"DRY2_052 END {`"Tick`":20,`"pass`":false}`n")}
                if(!$fail -and $script:mockTick -eq 155){[IO.File]::AppendAllText($log,"DRY2_052 CONTROL {`"Tick`":154}`n")}
                [IO.File]::AppendAllText($log,"console  stepped $n ticks to $script:mockTick`n")
            }
            return @{tick=$script:mockTick;paused=$true}
        }
        if($fail){
            if($batched.pass -or !$batched.terminal.BatchedFailure -or ($script:stepCuts -join ',') -cne '150'){
                throw 'Negative control event inside batch did not seal failure without a further step.'
            }
        }elseif(!$batched.pass -or ($script:stepCuts -join ',') -cne '150,1,1,1'){
            throw 'Passive batch overshot the sealed horizon or lost final one-tick cut.'
        }
    }
    foreach($pairKind in 'missing','same','wrong'){
        [IO.File]::WriteAllText($log,"DRY2_052 ARMED {`"Tick`":1,`"mode`":`"active-two`"}`n")
        $script:calls=[Collections.Generic.List[string]]::new()
        $callback={
            param($cmd)
            $script:calls.Add($cmd)
            if($cmd -ceq 'step 1'){
                if($script:calls.Count -gt 1){throw 'Unexpected step past legacy END'}
                [IO.File]::AppendAllText($log,"DRY_CARRY052 END {`"Tick`":2,`"mode`":`"active-two`",`"pass`":true}`n")
                if($pairKind -cne 'missing'){
                    $t=if($pairKind -ceq 'same'){2}else{1}
                    [IO.File]::AppendAllText($log,"DRY2_052 END {`"Tick`":$t,`"pass`":false}`n")
                }
                [IO.File]::AppendAllText($log,"console  stepped 1 ticks to 3`n")
            }
            return @{tick=3L;paused=$true}
        }
        try{
            $r=Invoke-DryTwo052ArmLoop -LogPath $log -Arm active-two -InitialTick 2 -AbsoluteTickCap 12 -WallSeconds 3 -Ask $callback
            if($pairKind -cne 'same' -or $r.pass -or ($script:calls -join ',') -cne 'step 1,observe --radius 1800'){
                throw 'Legacy marker unexpectedly overrode the authoritative result.'
            }
        }catch{
            if($pairKind -ceq 'same' -or $_.Exception.Message -notlike '*without same-tick DRY2_052 END*' -or
               ($script:calls -join ',') -cne 'step 1'){throw}
        }
    }
    'Synthetic active, passive, and legacy END terminal boundaries passed.'
}finally{Remove-Item -LiteralPath $log -ErrorAction SilentlyContinue}
