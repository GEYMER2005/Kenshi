# Independent reader of the actual product stage (not route-only or raw production).
function Read-WarehouseCustody052([string[]]$Lines){
    $rows=[Collections.Generic.List[object]]::new();$last=-1L
    foreach($line in $Lines){
        if($line -cmatch 'WAREHOUSE_CUSTODY052 (?<kind>BEGIN|WALK_ISSUED|ARRIVED|PICKUP|PUT|END) (?<json>\{.*\})\s*$'){
            $kind=$Matches.kind;$d=$Matches.json|ConvertFrom-Json -AsHashtable -ErrorAction Stop
            if($d.Tick -isnot [long] -or $d.Tick -lt 0 -or $d.Tick -lt $last -or ($rows.Count -gt 0 -and $rows[-1].Kind -ceq 'END')){throw 'Wrong warehouse custody clock or postterminal marker'}
            $rows.Add(@{Kind=$kind;D=$d});$last=$d.Tick
        }elseif($line -cmatch 'WAREHOUSE_CUSTODY052 '){throw 'Malformed/unknown warehouse custody marker'}
    }
    $rows.ToArray()
}
function Confirm-WarehouseCustody052([string[]]$Lines,[long]$RouteTick,[long]$FinalTick,[switch]$CleanExit,[switch]$NoSaves){
    if(!$CleanExit -or !$NoSaves -or $RouteTick -lt 1 -or $FinalTick -le $RouteTick -or $FinalTick-$RouteTick -gt 1200){throw 'Missing exact native custody cuts/clean exit'}
    $rows=@(Read-WarehouseCustody052 $Lines)
    if(($rows.Kind -join ',') -cne 'BEGIN,WALK_ISSUED,ARRIVED,PICKUP,WALK_ISSUED,ARRIVED,PUT,END'){throw 'Missing/reordered/duplicate native custody edge'}
    $b=$rows[0].D;$w1=$rows[1].D;$a1=$rows[2].D;$p=$rows[3].D;$w2=$rows[4].D;$a2=$rows[5].D;$u=$rows[6].D;$e=$rows[7].D
    $route=@($Lines|ForEach-Object {if($_ -cmatch 'WAREHOUSE_ROUTE052 END (?<json>\{.*\})\s*$'){$Matches.json|ConvertFrom-Json -AsHashtable}})
    $req=@($Lines|ForEach-Object {if($_ -cmatch 'WAREHOUSE_ROUTE052 REQUEST (?<json>\{.*\})\s*$'){$Matches.json|ConvertFrom-Json -AsHashtable}})
    if($route.Count -ne 1 -or $req.Count -ne 1 -or $route[0].pass -isnot [bool] -or !$route[0].pass -or $route[0].Tick+1 -ne $RouteTick -or $b.Tick -ne $route[0].Tick -or $b.miner -cne $route[0].miner -or $b.porter -cne $route[0].porter -or $b.miner -ceq $b.porter -or $b.porter -cnotmatch '^\d+\.\d+$' -or $b.source -cne 'townwork:44.11:18205504-LEBWarehousePorter052QA-INGAME' -or $b.warehouse -cne 'townwork:44.11:18205514-LEBWarehousePorter052QA-INGAME' -or $b.product -cne '580-gamedata.base' -or $b.routeHeld -isnot [bool] -or !$b.routeHeld -or $b.sourceCount -ne 1 -or $b.bag -ne 0 -or $b.grid -ne 0){throw 'Missing actual uniquely held product route and native source receipt'}
    foreach($r in @($w1,$a1,$p,$w2,$a2,$u,$e)){if($r.porter -cne $b.porter){throw 'Native product actor changed'}}
    if($w1.Tick -le $b.Tick -or $a1.Tick -lt $w1.Tick+2 -or $p.Tick -ne $a1.Tick -or $p.Tick-$route[0].outputTick -gt 300 -or $w2.Tick -le $p.Tick -or $a2.Tick -lt $w2.Tick+2 -or $u.Tick -ne $a2.Tick -or $u.Tick-$p.Tick -gt 900 -or $e.Tick -ne $u.Tick -or $FinalTick -ne $e.Tick+1){throw 'Native walk/pickup/put clocks did not reconcile'}
    function Dist($a,$c){foreach($v in @($a,$c)){if(!$v -or @('X','Y','Z'|Where-Object {!$v.Contains($_) -or ($v[$_] -isnot [long] -and $v[$_] -isnot [double]) -or ![double]::IsFinite([double]$v[$_])}).Count){throw 'Missing finite native position'}};[Math]::Sqrt([Math]::Pow($a.X-$c.X,2)+[Math]::Pow($a.Y-$c.Y,2)+[Math]::Pow($a.Z-$c.Z,2))}
    $i=0;foreach($leg in @(@{w=$w1;a=$a1;from=$req[0].origin;to=$req[0].source},@{w=$w2;a=$a2;from=$req[0].source;to=$req[0].warehouse})){
        $i++;$w=$leg.w;$a=$leg.a;$distance=Dist $w.from $a.position;$direct=Dist $w.from $w.to
        if($w.leg -ne $i -or $a.leg -ne $i -or $w.goal -ne 37211 -or $w.row -ne 37213 -or $w.nativeAccepted -isnot [bool] -or !$w.nativeAccepted -or $a.actualContact -isnot [bool] -or !$a.actualContact -or $a.heldGoal -isnot [bool] -or !$a.heldGoal -or $a.frames -isnot [long] -or $a.frames -lt 2 -or $a.frames -gt $a.Tick-$w.Tick -or (Dist $w.from $leg.from) -gt $(if($i -eq 1){1}else{4}) -or (Dist $w.to $leg.to) -gt .1 -or (Dist $a.position $w.to) -gt 4 -or $distance -lt [Math]::Max(4,$direct-4) -or [Math]::Abs($a.distance-$distance) -gt .1){throw 'Native owned movement/contact proof refused'}
    }
    foreach($r in @($p,$u)){if($r.product -cne $b.product -or $r.token -cne 'product-1' -or $r.sameObject -isnot [bool] -or !$r.sameObject){throw 'Native product token changed'};foreach($c in @($r.before,$r.after)){foreach($k in 'Tick','Version','Stock','Bag','Grid'){if($c[$k] -isnot [long] -or $c[$k] -lt 0){throw 'Invalid native custody snapshot'}};if($c.Tick -ne $r.Tick){throw 'Not same-tick native mutation'}};if($r.before.Version+1 -ne $r.after.Version){throw 'Native registry version not exactly one'}}
    if($p.before.Stock -ne 1 -or $p.before.Bag -ne 0 -or $p.before.Grid -ne 0 -or $p.after.Stock -ne 0 -or $p.after.Bag -ne 1 -or $p.after.Grid -ne 0 -or $u.before.Version -lt $p.after.Version -or $u.before.Stock -ne 0 -or $u.before.Bag -ne 1 -or $u.before.Grid -ne 0 -or $u.after.Stock -ne 0 -or $u.after.Bag -ne 0 -or $u.after.Grid -ne 1 -or $u.serializedUnits -ne 1 -or $u.x -isnot [long] -or $u.y -isnot [long] -or $u.x -lt 0 -or $u.x -ge 6 -or $u.y -lt 0 -or $u.y -ge 3){throw 'Physical native stock/cargo/grid conservation failed'}
    if($e.pass -isnot [bool] -or !$e.pass -or $e.outcome -cne 'one-native-produced-product-stored' -or $e.miner -cne $b.miner -or $e.sourceCount -ne 0 -or $e.bagUnits -ne 0 -or $e.gridUnits -ne 1 -or $e.transfers -ne 2 -or $e.actualMovement -isnot [bool] -or !$e.actualMovement -or $e.npcOrders -ne 0 -or $e.save -isnot [bool] -or $e.save){throw 'Missing native final product custody terminal'}
    [pscustomobject]@{pass=$true;mode='post-output-physical-custody';routeCut=$RouteTick;finalTick=$FinalTick;miner=$b.miner;porter=$b.porter;source=0;bag=0;grid=1;serializedUnits=1;transfers=2;actualMovement=$true}
}
function Invoke-WarehouseCustodyLoop {
    param([Parameter(Mandatory)][string]$LogPath,[Parameter(Mandatory)][long]$RouteCut,[ValidateRange(1,360)][int]$WallSeconds=300,[Parameter(Mandatory)][scriptblock]$Ask)
    if($RouteCut -lt 1){throw 'Missing real prospective route cut'};$last=$RouteCut;$wall=[DateTime]::UtcNow.AddSeconds($WallSeconds)
    while($true){
        $f=[IO.File]::Open($LogPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
        try{$size=$f.Length;if($size -lt 1 -or $size -gt 33554432){throw 'Native custody log length invalid'};$bytes=[byte[]]::new([int]$size);$read=0;while($read -lt $size){$n=$f.Read($bytes,$read,[int]($size-$read));if(!$n){throw 'Native custody log truncated'};$read+=$n};if($bytes[-1]-ne 10){throw 'Incomplete native custody line'};$lines=([Text.UTF8Encoding]::new($false,$true).GetString($bytes) -split '\r?\n')}finally{$f.Dispose()}
        $rows=@(Read-WarehouseCustody052 $lines)
        if(@($rows|Where-Object {$_.D.Tick -ge $last}).Count){throw 'Native custody marker past actual cut'}
        $end=@($rows|Where-Object Kind -CEQ END)
        if($end.Count){if($end.Count -ne 1 -or $end[0].D.Tick+1 -ne $last -or $end[0].D.pass -isnot [bool]){throw 'Wrong actual product terminal cut'};$final=& $Ask 'observe --radius 1800';if([long]$final.tick -ne $last -or $final.paused -ne $true){throw 'Native product terminal pause lost'};return [pscustomobject]@{pass=[bool]$end[0].D.pass;terminal=$end[0].D;final=$final}}
        if($last -ge $RouteCut+1200 -or [DateTime]::UtcNow -gt $wall){throw 'Bounded native custody terminal not reached'}
        $next=& $Ask 'step 1';if([long]$next.tick -ne $last+1){throw 'Lost exact native one-tick continuity after route evidence'};$last=[long]$next.tick
    }
}

# The driver calls this before any later native phase, while its same process is paused.
function Read-WarehouseCustodyPrefix([string]$LogPath,[string]$Profile){
    $save=Join-Path $Profile 'save';if((Test-Path -LiteralPath $save) -and @(Get-ChildItem -LiteralPath $save -Force).Count){throw 'Unexpected native save before phase continuation'}
    $f=[IO.File]::Open($LogPath,[IO.FileMode]::Open,[IO.FileAccess]::Read,[IO.FileShare]::ReadWrite)
    try{$size=$f.Length;if($size -lt 1 -or $size -gt 33554432){throw 'Native intermediate prefix length invalid'};$bytes=[byte[]]::new([int]$size);$read=0;while($read -lt $size){$n=$f.Read($bytes,$read,[int]($size-$read));if(!$n){throw 'Native intermediate prefix truncated'};$read+=$n};if($bytes[-1]-ne 10){throw 'Incomplete native intermediate prefix'};([Text.UTF8Encoding]::new($false,$true).GetString($bytes) -split '\r?\n')}finally{$f.Dispose()}
}
