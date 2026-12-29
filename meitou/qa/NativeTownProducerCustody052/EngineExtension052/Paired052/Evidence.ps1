Set-StrictMode -Version Latest
function Read-Dry052Markers([string[]]$Lines) {
    $out=[Collections.Generic.List[object]]::new()
    foreach($line in $Lines) {
        if($line -cmatch '^(?:mod\s+[^:]+: )?(WORKSHOP052|DRY_CARRY052) ([A-Z]+) (\{.*\})$'){
            $from=$Matches[1];$code=$Matches[2];$obj=$Matches[3]|ConvertFrom-Json -AsHashtable
            if($null -eq $obj.Tick -or $obj.Tick -isnot [long] -or $obj.Tick -lt 0){throw "Invalid marker tick: $from $code"}
            $out.Add([pscustomobject]@{Lane=$from;Code=$code;Data=$obj})
        } elseif($line -cmatch '^(?:mod\s+[^:]+: )?(WORKSHOP052|DRY_CARRY052) [A-Z]+ '){
            throw 'Unexpected workshop marker format.'
        }
    }
    $out.ToArray()
}
function Confirm-Dry052Evidence {
    param([Parameter(Mandatory)][string[]]$Lines,
          [Parameter(Mandatory)][ValidateSet('control','active')][string]$Arm,
          [Parameter(Mandatory)][long]$NativeFinalTick,
          [Parameter(Mandatory)][bool]$CleanExit,
          [Parameter(Mandatory)][bool]$NoSaves)
    if(!$CleanExit -or !$NoSaves){throw 'Clean native exit and no saves required for a verdict.'}
    $marks=@(Read-Dry052Markers $Lines)
    $prev=-1L
    foreach($m in $marks){if($m.Data.Tick -lt $prev){throw 'Nonmonotonic log marker tick.'};$prev=$m.Data.Tick}
    function One([string]$lane,[string]$code){
        $m=@($marks|Where-Object {$_.Lane -ceq $lane -and $_.Code -ceq $code})
        if($m.Count -ne 1){throw "Expected exactly one $lane $code marker, observed $($m.Count)."}
        $m[0].Data
    }
    $town='18205330-LEBDryWorkshop052QA-INGAME';$owner='18205332-LEBDryWorkshop052QA.mod'
    $source='44.11:18205333-LEBDryWorkshop052QA-INGAME';$target='44.11:18205334-LEBDryWorkshop052QA-INGAME'
    $raw='1515-gamedata.base'
    $a=One WORKSHOP052 ARMED;$e=One WORKSHOP052 EMPTY;$n=One WORKSHOP052 OPERATOR;$q=One WORKSHOP052 QUARRY;$z=One WORKSHOP052 END
    if($a.town -cne $town -or $a.owner -cne $owner -or $a.donor -cne $source -or $a.target -cne $target -or $a.readOnly -cne $true -or
       $e.fixtureTown -cne $town -or $e.quarry -ne 0 -or $e.refineryInput -ne 0 -or $e.refineryOutput -ne 0 -or $e.readOnly -cne $true -or
       $n.actor -cnotmatch '^[0-9]+\.[0-9]+$' -or $n.record -cne '18205335-LEBDryWorkshop052QA.mod' -or
       $n.squad -cne '18205336-LEBDryWorkshop052QA.mod' -or $n.post -cne $source -or $n.nativeClass -cne 'Civilian' -or $n.orders -ne 0 -or
       $q.actor -cne $n.actor -or $q.source -cne $source -or $q.before -ne 0 -or $q.stock -ne 1 -or $q.raw -cne $raw -or $q.readOnly -cne $true -or
       $q.refineryInput -ne 0 -or $q.refineryOutput -ne 0 -or $z.pass -cne $true -or $z.outcome -cne 'native-quarry-output-only' -or
       $z.transfers -ne 0 -or $z.ordersIssued -ne 0 -or $z.stockStaged -ne 0 -or
       $a.Tick -gt $e.Tick -or $e.Tick -gt $n.Tick -or $n.Tick -ge $q.Tick -or $q.Tick -ne $z.Tick -or $z.Tick -gt $NativeFinalTick){
        throw 'Independent native empty-to-quarry witness did not qualify.'
    }
    $c=One DRY_CARRY052 ARMED
    if($c.mode -cne $Arm -or $c.town -cne $town -or $c.owner -cne $owner -or $c.donor -cne $source -or $c.target -cne $target){throw 'Wrong exact carrier arm.'}
    $carrier=@($marks|Where-Object {$_.Lane -ceq 'DRY_CARRY052'})
    if(@($carrier|Where-Object {$_.Data.mode -cne $Arm}).Count){throw 'Mixed arm carrier markers.'}
    if($Arm -ceq 'control'){
        if(@($carrier|Where-Object {$_.Code -cnotin @('ARMED','CONTROL')}).Count){throw 'Disabled arm emitted action markers.'}
        $tail=One DRY_CARRY052 CONTROL
        if($tail.Tick -lt ($q.Tick+1200) -or $tail.Tick -ge $NativeFinalTick -or $tail.actor -cne $q.actor -or
           $tail.source -cne $source -or $tail.target -cne $target -or $tail.raw -cne $raw -or
           $tail.quarryStock -lt 1 -or $tail.bag -ne 0 -or $tail.refineryInput -ne 0 -or $tail.refineryOutput -ne 0 -or $tail.orders -ne 0){
            throw 'Disabled arm lacks exact independently unchanged destination and actor carry.'
        }
        return [pscustomobject]@{arm=$Arm;pass=$true;quarryTick=$q.Tick;controlTailTick=$tail.Tick;actor=$q.actor;finalTick=$NativeFinalTick;transfers=0;refineryOutput=0}
    }
    $end=One DRY_CARRY052 END
    if($end.pass -ceq $false -and $end.terminal -ceq 'blocked' -and $end.actor -ceq $q.actor -and
       ($end.Tick+1) -eq $NativeFinalTick -and $end.save -ceq $false -and $end.npcOrders -eq 0 -and
       $end.outcome -cmatch '^[a-z0-9-]{1,100}$' -and !@($carrier|Where-Object {$_.Code -cin @('PICKUP','PUT')}).Count){
        throw "Active stopped before pickup: $($end.outcome)."
    }
    $pick=One DRY_CARRY052 PICKUP;$put=One DRY_CARRY052 PUT
    foreach($i in @($pick,$put)){
        if($i.actor -cne $q.actor -or $i.source -cne $source -or $i.target -cne $target -or $i.raw -cne $raw -or
           $null -eq $i.token -or $i.before.Tick -ne $i.Tick -or $i.after.Tick -ne $i.Tick -or
           $i.before.Version -lt 0 -or $i.after.Version -ne ($i.before.Version+1)){throw 'Invalid native same-cut record.'}
    }
    if($pick.Tick -le $q.Tick -or $pick.Tick -ge $put.Tick -or $pick.token -cne $put.token -or
       $pick.before.Source -ne 1 -or $pick.after.Source -ne 0 -or $pick.before.Bag -ne 0 -or $pick.after.Bag -ne 1 -or
       $pick.before.Target -ne 0 -or $pick.after.Target -ne 0 -or
       $put.before.Source -ne 0 -or $put.after.Source -ne 0 -or $put.before.Bag -ne 1 -or $put.after.Bag -ne 0 -or
       $put.before.Target -ne 0 -or $put.after.Target -ne 1 -or $put.before.Version -lt $pick.after.Version -or
       $end.pass -cne $true -or $end.terminal -cne 'put-sealed' -or $end.actor -cne $q.actor -or $end.save -cne $false -or
       $end.npcOrders -ne 0 -or $put.Tick -ne $end.Tick -or ($end.Tick+1) -ne $NativeFinalTick){throw 'Exact material handoff / no-next-tick evidence failed.'}
    $movement=@($carrier|Where-Object {$_.Code -ceq 'STATE' -and $_.Data.actor -ceq $q.actor -and
        $_.Data.holdingGoal -ceq $true -and $_.Data.step -ceq 'Travelling' -and $_.Data.walkFrames -ge 2 -and
        $_.Data.Tick -gt $pick.Tick -and $_.Data.Tick -lt $put.Tick})
    if($movement.Count -lt 1){throw 'Missing positively witnessed held native movement.'}
    [pscustomobject]@{arm=$Arm;pass=$true;quarryTick=$q.Tick;actor=$q.actor;finalTick=$NativeFinalTick;transfers=1;refineryOutput=0}
}

# Passive trace acceptance is deliberately separate from control and transfer proof.
function Confirm-Dry052Diagnosis([string[]]$Lines,[long]$NativeFinalTick,[bool]$CleanExit,[bool]$NoSaves){
    if(!$CleanExit -or !$NoSaves){throw 'Passive diagnosis requires clean exit and no saves.'}
    $marks=@(Read-Dry052Markers $Lines)
    $prev=-1L
    foreach($m in $marks){
        if($m.Data.Tick -lt $prev -or $m.Data.Tick -gt $NativeFinalTick){throw 'Unexpected passive marker boundary.'}
        $prev=$m.Data.Tick
    }
    $carrier=@($marks|Where-Object {$_.Lane -ceq 'DRY_CARRY052'})
    if(@($carrier|Where-Object {$_.Data.mode -cne 'diagnose' -or $_.Code -cnotin @('ARMED','INTERRUPTION','GEOMETRY','DIAGNOSTIC')}).Count){
        throw 'Passive arm emitted an invalid/action marker.'
    }
    $trace=@($carrier|Where-Object Code -ceq 'INTERRUPTION')
    if($trace.Count -gt 64 -or @($trace|Where-Object {
        $_.Data.actor -cnotmatch '^[0-9]+\.[0-9]+$' -or $_.Data.readOnly -cne $true -or $_.Data.state -isnot [System.Collections.IDictionary]
    }).Count -or @($trace|ForEach-Object {$_.Data.actor}|Sort-Object -Unique).Count -gt 1){
        throw 'Invalid read-only worker trace.'
    }
    $armed=@($carrier|Where-Object Code -ceq 'ARMED')
    $done=@($carrier|Where-Object Code -ceq 'DIAGNOSTIC')
    $observer=@($marks|Where-Object {$_.Lane -ceq 'WORKSHOP052' -and $_.Code -ceq 'ARMED'})
    if($armed.Count -ne 1 -or $done.Count -ne 1 -or $observer.Count -ne 1 -or
       $armed[0].Data.town -cne '18205330-LEBDryWorkshop052QA-INGAME' -or
       $armed[0].Data.owner -cne '18205332-LEBDryWorkshop052QA.mod' -or
       $armed[0].Data.donor -cne '44.11:18205333-LEBDryWorkshop052QA-INGAME' -or
       $armed[0].Data.target -cne '44.11:18205334-LEBDryWorkshop052QA-INGAME' -or
       $observer[0].Data.readOnly -cne $true -or $done[0].Data.readOnly -cne $true -or
       $done[0].Data.outcome -cnotin @('no-qualified-virgin-edge','gate-pass-no-action','gate-refused','stock-without-exact-virgin-edge')){
        throw 'Missing or invalid exact passive terminal marker.'
    }
    $geometry=@($carrier|Where-Object Code -ceq 'GEOMETRY')
    if($geometry.Count -gt 1){throw 'Duplicate native geometry marker.'}
    if($geometry.Count -eq 1){
        $m=$geometry[0].Data
        if($m.readOnly -cne $true -or $m.actor -cnotmatch '^[0-9]+\.[0-9]+$' -or
           $m.actor -cne $done[0].Data.actor -or $m.Tick -ne $done[0].Data.Tick -or
           $done[0].Data.outcome -cne 'gate-pass-no-action' -or
           $m.geometry -isnot [System.Collections.IDictionary] -or $m.geometry.reject -isnot [long] -or
           $m.geometry.reject -lt 0 -or $m.geometry.reject -gt 63){throw 'Invalid native geometry marker.'}
    }
    [pscustomobject]@{arm='diagnose';diagnosticRecorded=$true;geometryRecorded=($geometry.Count -eq 1);outcome=$done[0].Data.outcome;markerTick=$done[0].Data.Tick;
        finalTick=$NativeFinalTick;readOnly=$true;transfers=0;transferProof=$false}
}
