function Confirm-NativePaidFlow052([string[]]$Lines) {
    try{$rows=@($Lines|ForEach-Object{
        if($_ -cmatch 'NATIVE_PAID_FLOW052 (?<kind>[A-Z_]+) (?<json>\{.*\})\s*$'){@{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}}
    })}catch{return 'native-negative'}
    $arm=@($rows|Where-Object kind -CEQ ARMED);$paid=@($rows|Where-Object kind -CEQ PAID);$end=@($rows|Where-Object kind -CEQ END)
    if($arm.Count -ne 1 -or $end.Count -ne 1 -or $arm[0].d.generic -ne $true -or $arm[0].d.systemLast -ne $true -or $arm[0].d.readOnly -ne $true){return 'native-negative'}
    $e=$end[0].d;$consumed=0;$retained=0;$last=-1;$purses=@{}
    foreach($row in $paid){
        $p=$row.d
        if($p.tick -isnot [long] -or $p.tick -lt $last -or $p.tick -le $arm[0].d.tick -or $p.tick -gt $e.tick -or
           $p.beforeTick -ne ($p.tick-1) -or $p.callbackTick -ne $p.tick -or $p.endTick -ne $p.tick -or
           $p.actor -cnotmatch '^\d+\.\d+$' -or $p.buyerSquad -lt 0 -or $p.sellerSquad -lt 0 -or $p.buyerSquad -eq $p.sellerSquad -or $p.owner -lt 0 -or
           @($p.members).Count -lt 1 -or @($p.members).Count -gt 16 -or @($p.members|Sort-Object -Unique).Count -ne @($p.members).Count -or
           @($p.members|Where-Object {$_ -ceq $p.actor}).Count -ne 1 -or @($p.members|Where-Object {$_ -cnotmatch '^\d+\.\d+$'}).Count -ne 0 -or
           !$p.Town -or !$p.building -or !$p.townRecord -or !$p.ownerRecord -or !$p.buildingRecord -or !$p.site -or !$p.counter -or !$p.record -or
           $p.Units -ne 1 -or $p.price -le 0 -or $p.buyerBefore -lt $p.price -or $p.buyerBefore-$p.buyerAfter -ne $p.price -or
           $p.sellerAfter-$p.sellerBefore -ne $p.price -or $p.playerBefore -ne $p.playerAfter -or
           $p.stockBefore -le 0 -or $p.stockAfter -lt 0 -or $p.stockBefore-$p.stockAfter -ne 1 -or $p.digest -cnotmatch '^[A-F0-9]{64}$' -or
           $p.sameGrid -ne $true -or $p.sameBag -ne $true -or $p.sameWorld -ne $true -or $p.sameContact -ne $true -or
           $p.confounded -ne $false -or $p.readOnly -ne $true -or $p.writes -ne $false -or $p.delivery -ne $false -or $p.marketWrites -ne 0){return 'native-negative'}
        foreach($party in @($p.buyerSquad,$p.sellerSquad)){$key="$($p.tick):$party";if($purses.ContainsKey($key)){return 'native-negative'};$purses[$key]=$true}
        if($p.route -ceq 'EligibleConsumedOnly'){
            if($p.delivered -ne $false -or $p.retained -ne $false -or $p.sameObject -ne $false -or $p.bagBefore -ne $p.bagAfter){return 'native-negative'};$consumed++
        }elseif($p.route -ceq 'AlreadyCountedNativeDelivered'){
            if($p.delivered -ne $true -or $p.retained -ne $true -or $p.sameObject -ne $true -or $p.bagBefore -ne 0 -or $p.bagAfter -ne 1){return 'native-negative'};$retained++
        }else{return 'native-negative'}
        $last=$p.tick
    }
    if($e.readOnly -ne $true -or $e.writes -ne $false -or $e.marketWrites -ne 0 -or $e.orders -ne 0 -or $e.delivery -ne $false -or
       $e.consumed -ne $consumed -or $e.retained -ne $retained -or $e.qualified -ne $paid.Count -or $e.callbacks -lt $paid.Count){return 'native-negative'}
    if($e.pass -eq $true -and $e.reason -ceq 'native-both-paid-routes-witnessed' -and $consumed -gt 0 -and $retained -gt 0){return 'native-both-paid-routes-witnessed'}
    if($e.pass -eq $false -and $e.reason -ceq 'native-one-paid-route-timeout' -and ($consumed+$retained) -gt 0 -and ($consumed -eq 0 -or $retained -eq 0)){return 'native-one-paid-route-witnessed'}
    'native-negative'
}
