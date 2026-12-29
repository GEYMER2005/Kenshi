# Extension to the already-owned paused active arm, after old raw terminal and exact console cut.
# Caller authenticates the unchanged D lease/process, selected spectator and loopback; no independent launch or command surface.
function Invoke-WarehouseRouteProspectiveLoop {
    param([Parameter(Mandatory)][string]$LogPath,[Parameter(Mandatory)][long]$RawNativeCut,[ValidateRange(1,180)][int]$WallSeconds=90,[Parameter(Mandatory)][scriptblock]$Ask)
    if($RawNativeCut -lt 1){throw 'Missing actual raw native console cut'}
    $last=$RawNativeCut;$wall=[DateTime]::UtcNow.AddSeconds($WallSeconds)
    while($true){
        $f=[IO.File]::Open($LogPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
        try{
            $size=$f.Length;if($size -lt 1 -or $size -gt 33554432){throw 'Native product route log length invalid'}
            $bytes=[byte[]]::new([int]$size);$read=0;while($read -lt $size){$n=$f.Read($bytes,$read,[int]($size-$read));if(!$n){throw 'Native product route log truncated'};$read+=$n}
            if($bytes[-1] -ne 10){throw 'Incomplete native product route line before next action'}
            $lines=([Text.UTF8Encoding]::new($false,$true).GetString($bytes) -split '\r?\n')
        }finally{$f.Dispose()}
        $rows=@(Read-WarehouseRoute052 $lines)
        if(@($rows|Where-Object {$_.D.Tick -ge $last}).Count){throw 'Native product route marker beyond actual console cut'}
        $end=@($rows|Where-Object Kind -CEQ END)
        if($end.Count){
            if($end.Count -ne 1 -or $end[0].D.Tick+1 -ne $last -or $end[0].D.pass -isnot [bool]){throw 'Wrong native product route terminal boundary'}
            $final=& $Ask 'observe --radius 1800';if([long]$final.tick -ne $last -or $final.paused -ne $true){throw 'Native product route final pause/cut lost'}
            return [pscustomobject]@{pass=[bool]$end[0].D.pass;terminal=$end[0].D;final=$final;rawNativeCut=$RawNativeCut}
        }
        if($last -ge $RawNativeCut+300 -or [DateTime]::UtcNow -gt $wall){throw 'Prospective product route terminal not reached within reviewed cap'}
        $next=& $Ask 'step 1';if([long]$next.tick -ne $last+1){throw 'Lost exact native one-tick continuity after raw production'};$last=[long]$next.tick
    }
}
