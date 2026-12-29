# No process, file writes, game commands or provider. Independent read-only phase validation.
function Read-WarehouseRoute052([string[]]$Lines){
    $rows=[Collections.Generic.List[object]]::new();$last=-1L
    foreach($line in $Lines){
        if($line -cmatch 'WAREHOUSE_ROUTE052 (?<kind>BEGIN|WAIT|REQUEST|PATH_CERTIFIED|PATH_REFUSED|START|HELD|END) (?<json>\{.*\})\s*$'){
            $kind=$Matches.kind;$d=$Matches.json|ConvertFrom-Json -AsHashtable -ErrorAction Stop
            if($d.Tick -isnot [long] -or $d.Tick -lt 0 -or $d.Tick -lt $last -or ($rows.Count -gt 0 -and $rows[-1].Kind -ceq 'END')){throw 'Wrong warehouse route clock or postterminal marker'}
            $rows.Add(@{Kind=$kind;D=$d});$last=$d.Tick
        }elseif($line -cmatch 'WAREHOUSE_ROUTE052 '){throw 'Malformed/unknown warehouse route marker'}
    }
    $rows.ToArray()
}
function Confirm-WarehouseRoute052([string[]]$Lines,[long]$RawPhaseTick,[long]$FinalTick,[switch]$CleanExit,[switch]$NoSaves){
    if(!$CleanExit -or !$NoSaves -or $RawPhaseTick -lt 1 -or $FinalTick -le $RawPhaseTick -or $FinalTick-$RawPhaseTick -gt 300){throw 'Missing bounded actual native phase cuts/clean exit'}
    $rows=@(Read-WarehouseRoute052 $Lines);$kinds=@($rows.Kind|Where-Object {$_ -cne 'WAIT'})
    if(($kinds -join ',') -cne 'BEGIN,REQUEST,PATH_CERTIFIED,START,HELD,END'){throw 'Missing/duplicate/reordered prospective route stages'}
    $raw=@($Lines|ForEach-Object {if($_ -cmatch 'DRY2_052 WAREHOUSE_OUTPUT (?<json>\{.*\})\s*$'){$Matches.json|ConvertFrom-Json -AsHashtable}})
    $rawEnd=@($Lines|ForEach-Object {if($_ -cmatch 'DRY2_052 END (?<json>\{.*\})\s*$'){$Matches.json|ConvertFrom-Json -AsHashtable}})
    $b=$rows[0].D;$q=($rows|Where-Object Kind -CEQ REQUEST).D;$p=($rows|Where-Object Kind -CEQ PATH_CERTIFIED).D;$s=($rows|Where-Object Kind -CEQ START).D;$h=($rows|Where-Object Kind -CEQ HELD).D;$e=$rows[-1].D
    foreach($check in @(@{r=$b;k='rawOutputReceipt'},@{r=$b;k='routeOnly'},@{r=$q;k='capacity'},@{r=$q;k='prospectiveOnly'},@{r=$p;k='actualMovement'},@{r=$s;k='nativeAccepted'},@{r=$s;k='actualMovement'},@{r=$h;k='actualMovement'},@{r=$e;k='pass'},@{r=$e;k='actualMovement'},@{r=$e;k='save'})){
        if($check.r[$check.k] -isnot [bool]){throw 'Wrong warehouse native boolean field'}
    }
    $waiting=@($rows|Where-Object Kind -CEQ WAIT)
    if($waiting.Count -gt 1 -or @($waiting|Where-Object {$_.D.Tick -le $b.Tick -or $_.D.Tick -ge $q.Tick -or $_.D.actor -cne $b.porter}).Count){throw 'Unexpected natural idle wait chronology'}
    $source='townwork:44.11:18205504-LEBWarehousePorter052QA-INGAME';$target='townwork:44.11:18205514-LEBWarehousePorter052QA-INGAME'
    if($raw.Count -ne 1 -or $rawEnd.Count -ne 1 -or $rawEnd[0].pass -isnot [bool] -or !$rawEnd[0].pass -or $rawEnd[0].delivered -ne 2 -or $rawEnd[0].output -ne 1 -or $rawEnd[0].Tick+1 -ne $RawPhaseTick -or $raw[0].Tick -ne $b.Tick -or $b.Tick -ne $rawEnd[0].Tick -or $b.source -cne $source -or $b.warehouse -cne $target -or $b.product -cne '580-gamedata.base' -or $raw[0].miner -cne $b.miner -or $raw[0].porter -cne $b.porter -or $b.miner -ceq $b.porter -or $b.miner -cnotmatch '^\d+\.\d+$' -or $b.porter -cnotmatch '^\d+\.\d+$' -or !$b.rawOutputReceipt -or !$b.routeOnly -or $b.sourceCount -ne 1 -or $b.bag -ne 0 -or $b.grid -ne 0){throw 'Missing adjacent actual separate produced unit and distinct porter identity'}
    if($q.porter -cne $b.porter -or $p.porter -cne $b.porter -or $s.porter -cne $b.porter -or $h.porter -cne $b.porter -or $e.porter -cne $b.porter -or $e.miner -cne $b.miner -or $e.outputTick -ne $b.Tick -or $q.Tick -le $b.Tick -or $p.Tick -le $q.Tick -or $s.Tick -le $p.Tick -or $h.Tick -le $s.Tick -or $e.Tick -ne $h.Tick -or $FinalTick -ne $e.Tick+1){throw 'Native actor, path/hold, or final tick changed'}
    if($q.paths -ne 4 -or !$q.capacity -or !$q.prospectiveOnly -or $p.paths -ne 4 -or @($p.audits).Count -ne 4 -or $p.sourceCount -ne 1 -or $p.bag -ne 0 -or $p.grid -ne 0 -or $p.actualMovement -ne $false){throw 'Missing unchanged custody/capacity/four path cuts'}
    function Vec($v){if(!$v -or @('X','Y','Z'|Where-Object {!$v.Contains($_)}).Count){throw 'Missing exact native point'};foreach($k in 'X','Y','Z'){if(($v[$k] -isnot [long] -and $v[$k] -isnot [double]) -or ![double]::IsFinite([double]$v[$k])){throw 'Invalid native point'}};[double[]]@($v.X,$v.Y,$v.Z)}
    function Dist($a,$c){$aa=Vec $a;$cc=Vec $c;[Math]::Sqrt([Math]::Pow($aa[0]-$cc[0],2)+[Math]::Pow($aa[1]-$cc[1],2)+[Math]::Pow($aa[2]-$cc[2],2))}
    $ends=@(@{from=$q.origin;to=$q.source},@{from=$q.source;to=$q.origin},@{from=$q.source;to=$q.warehouse},@{from=$q.warehouse;to=$q.source})
    for($i=0;$i -lt 4;$i++){
        $a=$p.audits[$i];foreach($key in 'Found','Unreachable','Provisional','DeadEnd','RemainingLengthCouldQualify'){if($a[$key] -isnot [bool]){throw 'Native path flags must be booleans'}};if($a.Points -isnot [long]){throw 'Native point count must be an integer'};$direct=Dist $ends[$i].from $ends[$i].to
        foreach($key in 'Length','Straight','StartResidual','EndResidual'){if(($a[$key] -isnot [long] -and $a[$key] -isnot [double]) -or ![double]::IsFinite([double]$a[$key])){throw 'Missing exact finite route cut'}}
        if(!$a.Found -or $a.Unreachable -or $a.Provisional -or $a.DeadEnd -or $a.Points -lt 2 -or $a.Points -gt 128 -or $a.SurfaceReject -or !$a.RemainingLengthCouldQualify -or $direct -lt 8 -or $direct -gt 280 -or [Math]::Abs($a.Straight-$direct) -gt .1 -or $a.Length -lt [Math]::Max(4,$direct-4) -or $a.Length -gt 600 -or $a.StartResidual -lt 0 -or $a.StartResidual -gt 2 -or $a.EndResidual -lt 0 -or $a.EndResidual -gt 2 -or (Dist $a.First $ends[$i].from) -gt 2.00001 -or (Dist $a.Last $ends[$i].to) -gt 2.00001){throw 'Nonlocal/incomplete/unsafe native prospective route cut'}
    }
    if(!$s.nativeAccepted -or $s.goal -ne 37211 -or $s.wait -ne 37212 -or $s.actualMovement -ne $false -or $h.goal -ne 37211 -or $h.wait -ne 37212 -or $h.frames -lt 2 -or $h.sourceCount -ne 1 -or $h.bag -ne 0 -or $h.grid -ne 0 -or $h.actualMovement -ne $false -or $e.pass -ne $true -or $e.outcome -cne 'native-product-goal-held-and-four-prospective-paths-only' -or $e.heldFrames -ne $h.frames -or $e.sourceCount -ne 1 -or $e.gridUnits -ne 0 -or $e.bagUnits -ne 0 -or $e.transfers -ne 0 -or $e.actualMovement -ne $false -or $e.npcOrders -ne 0 -or $e.save -ne $false){throw 'No actual owner-goal hold or custody not preserved'}
    [pscustomobject]@{pass=$true;mode='post-output-prospective-only';rawNativeCut=$RawPhaseTick;finalTick=$FinalTick;miner=$b.miner;porter=$b.porter;paths=4;heldFrames=$h.frames;stock=1;grid=0;bag=0;transfers=0;actualMovement=$false}
}
