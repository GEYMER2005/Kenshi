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
    'Synthetic control and true/false active terminal step boundaries passed.'
}finally{Remove-Item -LiteralPath $log -ErrorAction SilentlyContinue}
