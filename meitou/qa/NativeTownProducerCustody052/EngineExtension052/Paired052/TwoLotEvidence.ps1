# Opt-in offline reader only. No process, file writes, or default pair wiring.
function Confirm-DryTwo052Evidence {
    param([string[]]$Lines,[ValidateSet('active-two','control-two')][string]$Arm,
          [long]$NativeFinalTick,[switch]$CleanExit,[switch]$NoSaves,[long]$ControlHorizonTick=0)
    if(!$CleanExit -or !$NoSaves -or $NativeFinalTick -le 0){throw 'Missing native final tick, clean quit or empty saves evidence.'}
    function Exact($row,$key,$value){
        if(!$row.Contains($key)){throw "Missing $key."}
        $actual=$row[$key]
        if($value -is [bool]){if($actual -isnot [bool] -or $actual -ne $value){throw "Wrong $key."}}
        elseif($value -is [string]){if($actual -isnot [string] -or $actual -cne $value){throw "Wrong $key."}}
        elseif($actual -isnot [long] -or $actual -ne $value){throw "Wrong integer $key."}
    }
    function Num($row,$key,[double]$min,[double]$max){
        if(!$row.Contains($key) -or ($row[$key] -isnot [long] -and $row[$key] -isnot [double])){
            throw "Missing or nonnumeric $key."
        }
        $v=[double]$row[$key]
        if(![double]::IsFinite($v) -or $v -lt $min -or $v -gt $max){throw "Out of bounds $key."}
        $v
    }
    $rows=[Collections.Generic.List[object]]::new()
    $ops=[Collections.Generic.List[object]]::new()
    $last=-1L
    foreach($line in $Lines){
        if($line -cmatch 'DRY2_052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'){
            $kind=$Matches.kind;$d=$Matches.json|ConvertFrom-Json -AsHashtable -ErrorAction Stop
            $tick=Num $d Tick 0 $NativeFinalTick
            if($d.Tick -isnot [long] -or $tick -lt $last){throw 'Mixed or nonmonotone native clock.'}
            if($d.Contains('mode')){Exact $d mode $Arm}
            $last=$d.Tick;$rows.Add(@{Kind=$kind;D=$d})
        }elseif($line -cmatch 'DRY2_052 '){throw 'Malformed two-lot marker.'}
        elseif($line -cmatch 'WORKSHOP052 OPERATOR (?<json>\{.*\})\s*$'){
            $ops.Add(($Matches.json|ConvertFrom-Json -AsHashtable -ErrorAction Stop))
        }
    }
    function One([string]$kind,[int]$lot=0){
        $m=@($rows|Where-Object {$_.Kind -ceq $kind -and ($lot -eq 0 -or $_.D.lot -eq $lot)})
        if($m.Count -ne 1){throw "Expected exactly one $kind lot $lot."}
        if($lot){Exact $m[0].D lot $lot}
        $m[0].D
    }
    $town='18205330-LEBDryWorkshop052QA-INGAME';$owner='18205332-LEBDryWorkshop052QA.mod'
    $source='44.11:18205333-LEBDryWorkshop052QA-INGAME';$target='44.11:18205334-LEBDryWorkshop052QA-INGAME'
    $raw='1515-gamedata.base';$product='580-gamedata.base'
    $a=One ARMED
    Exact $a mode $Arm;Exact $a town $town;Exact $a owner $owner
    Exact $a source $source;Exact $a target $target;Exact $a raw $raw;Exact $a product $product;Exact $a rate 2
    if($rows[0].Kind -cne 'ARMED' -or $ops.Count -ne 1){throw 'Missing independent exact native volunteer.'}
    $n=$ops[0];$actor=$n.actor;[uint32]$slot=0;[uint32]$generation=0
    if($actor -isnot [string] -or $actor -cnotmatch '\A(?:0|[1-9][0-9]{0,9})\.(?:0|[1-9][0-9]{0,9})\z' -or
       ![uint32]::TryParse($actor.Split('.')[0],[ref]$slot) -or
       ![uint32]::TryParse($actor.Split('.')[1],[ref]$generation)){throw 'Invalid native actor.'}
    Exact $n record '18205335-LEBDryWorkshop052QA.mod';Exact $n squad '18205336-LEBDryWorkshop052QA.mod'
    Exact $n post $source;Exact $n nativeClass Civilian;Exact $n orders 0
    $null=Num $n Tick $a.Tick $NativeFinalTick
    function Identity($d){Exact $d actor $actor;Exact $d source $source;Exact $d target $target;Exact $d raw $raw}
    function Recipe($d){Exact $d actor $actor;Exact $d site $target;Exact $d raw $raw;Exact $d product $product}
    if($Arm -ceq 'control-two'){
        if($ControlHorizonTick -le $n.Tick -or ($rows.Kind -join ',') -cne 'ARMED,MINED,CONTROL'){throw 'Disabled arm missing caller-pinned matched horizon or emitted actions.'}
        $m=One MINED 1;Identity $m;Exact $m stockBefore 0;Exact $m stockAfter 1;Exact $m targetCount 0
        if($m.Tick -le $n.Tick -or $m.Tick -ge $ControlHorizonTick){throw 'No independent disabled-arm native quarry edge.'}
        $c=One CONTROL;Identity $c;Exact $c product $product;Exact $c Tick $ControlHorizonTick
        if($NativeFinalTick -ne ($c.Tick+1)){throw 'Control must stop at its complete witnessed boundary.'}
        Exact $c targetCount 0;Exact $c output 0;Exact $c npcOrders 0
        $null=Num $c targetLevel 0 0;$null=Num $c quarryStock 1 100000
        return [pscustomobject]@{arm=$Arm;pass=$true;actor=$actor;finalTick=$NativeFinalTick;horizon=$ControlHorizonTick;delivered=0;output=0}
    }
    $kinds=@('ARMED','MINED','PICKUP','WALK','PUT','MINED','PICKUP','WALK','PUT','ACCUMULATED','WORK','OUTPUT','END')
    $sequence=[Collections.Generic.List[string]]::new()
    $previousKind=''
    foreach($row in $rows){
        if($row.Kind -cne $previousKind -or $row.Kind -cnotin @('WORK')){$sequence.Add($row.Kind)}
        $previousKind=$row.Kind
    }
    if(($sequence -join ',') -cne ($kinds -join ',')){throw 'Missing/duplicate/unknown/reordered two-lot boundary.'}
    $previous=$n.Tick;$version=-1L
    for($lot=1;$lot -le 2;$lot++){
        $m=One MINED $lot;$p=One PICKUP $lot;$u=One PUT $lot
        foreach($d in @($m,$p,$u)){Identity $d}
        Exact $m stockBefore 0;Exact $m stockAfter 1;Exact $m targetCount ($lot-1)
        $walk=@($rows|Where-Object {$_.Kind -ceq 'WALK' -and $_.D.lot -eq $lot})
        if($walk.Count -ne 1 -or !($previous -lt $m.Tick -and $m.Tick -lt $p.Tick -and $p.Tick -lt $u.Tick)){
            throw 'Lost independent mine/carry/destination chronology.'
        }
        $lastWalk=$p.Tick
        foreach($row in $walk){
            $w=$row.D
            Exact $w lot $lot;Exact $w actor $actor;Exact $w holdingGoal $true
            $null=Num $w walkFrames 2 100000
            if($w.Tick -le $lastWalk -or $w.Tick -ge $u.Tick){throw 'Duplicate or non-custody walk witness.'}
            $lastWalk=$w.Tick
        }
        foreach($action in @($p,$u)){
            Exact $action token "lot-$lot";Exact $action.before Tick $action.Tick;Exact $action.after Tick $action.Tick
            $v=Num $action.before Version 0 ([long]::MaxValue)
            if($action.before.Version -isnot [long] -or $action.before.Version -lt $version -or
               $action.before.Version -eq [long]::MaxValue){throw 'Reused physical cut version.'}
            Exact $action.after Version ($action.before.Version+1)
            $version=$action.after.Version
        }
        Exact $p.before Source 1;Exact $p.after Source 0;Exact $p.before Bag 0;Exact $p.after Bag 1
        Exact $p.before Target ($lot-1);Exact $p.after Target ($lot-1)
        Exact $u.before Source 0;Exact $u.after Source 0;Exact $u.before Bag 1;Exact $u.after Bag 0
        Exact $u.before Target ($lot-1);Exact $u.after Target $lot
        $previous=$u.Tick
    }
    $acc=One ACCUMULATED;$out=One OUTPUT;$end=One END
    Exact $acc actor $actor;Exact $acc units 2;Exact $acc targetCount 2
    $null=Num $acc targetLevel 0 0;Exact $acc output 0
    $works=@($rows|Where-Object Kind -CEQ WORK)
    if($works.Count -lt 2){throw 'No distinct native refinery work and completion samples.'}
    $lastWork=$acc.Tick
    for($i=0;$i -lt $works.Count;$i++){
        $work=$works[$i].D
        Recipe $work;Exact $work nativeRow OperateMachinery;Exact $work operators 1
        $c=Num $work count 0 2;$l=Num $work level 0 1;$null=Num $work progress 0 1
        if($work.count -isnot [long] -or $c+$l -gt 2 -or $work.Tick -le $lastWork){throw 'Refinery raw mass or work chronology invalid.'}
        if($i -lt $works.Count-1){Exact $work output 0}else{Exact $work output 1}
        $lastWork=$work.Tick
    }
    Recipe $out;Exact $out outputBefore 0;Exact $out outputAfter 1
    Exact $out beforeTick ($out.Tick-1)
    if($out.beforeTick -lt $works[-2].D.Tick -or $out.Tick -ne $work.Tick){throw 'Nonadjacent or wrong native output cut.'}
    $rawCount=Num $out countBefore 0 2;$rawLevel=Num $out levelBefore 0 1
    if($out.countBefore -isnot [long] -or $rawCount+$rawLevel -le 0 -or $rawCount+$rawLevel -gt 2){
        throw 'Adjacent input-before cut lacks native raw material.'
    }
    Exact $out countAfter 0;Exact $work count 0
    $residual=Num $out levelAfter 0 .0025
    if((Num $work level 0 .0025) -ne $residual){throw 'Output and native final work disagree.'}
    Exact $end pass $true;Exact $end save $false;Exact $end npcOrders 0;Exact $end delivered 2;Exact $end output 1
    if((Num $end residual 0 .0025) -ne $residual){throw 'Terminal residual disagrees with native output cut.'}
    if($previous -gt $acc.Tick -or $acc.Tick -ge $works[0].D.Tick -or
       $end.Tick -ne $out.Tick -or $NativeFinalTick -ne ($end.Tick+1) -or
       $end.outcome -cne 'native-refinery-output'){
        throw 'Missing adjacent native output and no-next-tick boundaries.'
    }
    [pscustomobject]@{arm=$Arm;pass=$true;actor=$actor;finalTick=$NativeFinalTick;delivered=2;output=1;residual=$residual}
}
