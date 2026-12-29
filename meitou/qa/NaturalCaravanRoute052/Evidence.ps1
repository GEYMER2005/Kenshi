function Confirm-NaturalCaravanRoute([string[]]$Lines) {
    $rows=@($Lines|ForEach-Object {if($_ -cmatch 'NATCAR_ROUTE052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'){@{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}}})
    $a=@($rows|Where-Object kind -CEQ ARMED);$o=@($rows|Where-Object kind -CEQ ORIGIN);$e=@($rows|Where-Object kind -CEQ END)
    if($a.Count -ne 1 -or $a[0].d.origin -cne '155-rebirth-INGAME' -or $a[0].d.readOnly -ne $true -or $a[0].d.nativeTime -ne $true -or
       $o.Count -ne 1 -or $e.Count -ne 1 -or $e[0].d.pass -ne $true -or $e[0].d.readOnly -ne $true -or $e[0].d.writes -ne $false -or
       $e[0].d.spawned -ne $false -or $e[0].d.payment -ne $false -or $e[0].d.continuousLoaded -ne $true){return 'native-negative'}
    $origin=$o[0].d;$terminal=$e[0].d
    if($origin.site -cne $a[0].d.origin -or $origin.cloth -le 0 -or $origin.physicalRows -le 0 -or $origin.actor -cnotmatch '^\d+\.\d+$' -or $origin.actor -cne $terminal.actor){return 'native-negative'}
    $cuts=@($rows|Where-Object kind -CEQ CUT)
    $depart=@($cuts|Where-Object {$_.d.stage -ceq 'Departed'});$arrive=@($cuts|Where-Object {$_.d.stage -ceq 'Arrived'})
    if(!$depart.Count -or $arrive.Count -ne 1){return 'native-negative'}
    $d=$depart[0].d;$r=$arrive[0].d
    if(!$d.target -or $d.target -ceq $origin.site -or $d.actualTownIndex -ge 0 -or $d.tick -le $origin.tick -or $r.tick -le $d.tick -or
       $d.target -cne $r.target -or $r.actualTown -cne $r.target -or $d.targetIndex -ne $r.targetIndex -or $r.actualTownIndex -ne $r.targetIndex -or
       $r.boardTown -ne $r.targetIndex -or $r.statusTown -ne $r.targetIndex -or $r.travel -lt 100 -or $terminal.tick -ne $r.tick -or
       $terminal.reason -cne 'same-loaded-native-cargo-origin-departure-arrival'){return 'native-negative'}
    $last=$origin.tick
    foreach($row in $cuts){$c=$row.d;if($c.tick -lt $last -or $c.actor -cne $origin.actor -or $c.squad -ne $origin.squad -or $c.sameCargo -ne $true -or
       $c.continuous -ne $true -or $c.cloth -ne $origin.cloth -or $c.physicalRows -ne $origin.physicalRows){return 'native-negative'};$last=$c.tick}
    'native-same-loaded-caravan-town-to-town-cargo-only'
}
