$ErrorActionPreference='Stop'
. (Join-Path $PSScriptRoot 'TwoLotArmLoop.ps1')
$log=Join-Path $PSScriptRoot ('mock-startup-'+[Guid]::NewGuid().ToString('N')+'.txt')
try{
    foreach($kind in 'ready','false','missing','duplicate'){
        [IO.File]::WriteAllText($log,"DRY2_052 ARMED {`"Tick`":0,`"mode`":`"control-two`"}`n")
        $script:mockTick=0L;$script:steps=[Collections.Generic.List[int]]::new()
        $callback={
            param($cmd)
            if($cmd -match '^step (1|150)$'){
                $n=[int]$Matches[1];$script:steps.Add($n);$script:mockTick+=$n
                if($script:mockTick -eq 31 -and $kind -cne 'missing'){
                    $f=[ordered]@{tick=30L;floorAttested=($kind -cne 'false');navReady=($kind -cne 'false');zoneActive=$true;zoneLoaded=$true;zoneRequested=$true;meshPending=$false}
                    $line='DRY2_SPECTATOR052 FRAME '+($f|ConvertTo-Json -Compress)+"`n"
                    [IO.File]::AppendAllText($log,$line);if($kind -ceq 'duplicate'){[IO.File]::AppendAllText($log,$line)}
                }
                if($script:mockTick -eq 182){[IO.File]::AppendAllText($log,"DRY2_052 CONTROL {`"Tick`":181}`n")}
                [IO.File]::AppendAllText($log,"console  stepped $n ticks to $script:mockTick`n")
            }
            return @{tick=$script:mockTick;paused=$true}
        }
        try{
            $r=Invoke-DryTwo052ArmLoop -LogPath $log -Arm control-two -InitialTick 0 -AbsoluteTickCap 182 -ControlHorizonTick 181 -WallSeconds 10 -Ask $callback -PaceNativeStartup -StartupDelayMilliseconds 0
            if($kind -cne 'ready' -or !$r.pass -or $script:steps.Count -ne 33 -or @($script:steps[0..30]|Where-Object {$_ -ne 1}).Count -or $script:steps[31] -ne 150 -or $script:steps[32] -ne 1){throw 'Wrong paced startup terminal or step policy.'}
        }catch{
            if($kind -ceq 'ready' -or ($_.Exception.Message -notlike '*Paced startup did not attest*' -and $_.Exception.Message -notlike '*Duplicate exact native startup*') -or $script:mockTick -ne 31 -or @($script:steps|Where-Object {$_ -ne 1}).Count){throw}
        }
    }
    'PASS native startup pacing: one positive, three strict negatives; no batching before tick 31.'
}finally{Remove-Item -LiteralPath $log -ErrorAction SilentlyContinue}