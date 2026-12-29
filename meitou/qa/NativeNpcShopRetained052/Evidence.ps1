function Confirm-NativeNpcShopRetained([string[]]$Lines) {
    try{$rows=@($Lines|ForEach-Object {
        if($_ -cmatch 'NPC_SHOP_RETAIN052 (?<kind>[A-Z_]+) (?<json>\{.*\})\s*$'){@{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}}
    })}catch{return 'native-negative'}
    $arm=@($rows|Where-Object kind -CEQ ARMED);$paid=@($rows|Where-Object kind -CEQ PAID_RETAINED);$end=@($rows|Where-Object kind -CEQ END)
    if($arm.Count -ne 1 -or $paid.Count -ne 1 -or $end.Count -ne 1 -or $arm[0].d.site -cne '43.11:8-Newwworld-INGAME' -or $arm[0].d.readOnly -ne $true){return 'native-negative'}
    $p=$paid[0].d;$e=$end[0].d
    if($p.tick -isnot [long] -or $p.callbackTick -ne $p.tick -or $p.beforeTick -ne ($p.tick-1) -or $e.tick -lt $p.tick -or
       $p.actor -cnotmatch '^\d+\.\d+$' -or $p.buyerSquad -lt 0 -or $p.sellerSquad -lt 0 -or $p.buyerSquad -eq $p.sellerSquad -or
       $p.buyerFaction -ne $p.sellerFaction -or $p.buyerFaction -lt 0 -or $p.nativePurse -cne 'npc-squad' -or $p.humanFaction -ne $false -or $p.ownPurse -isnot [bool] -or
       @($p.members).Count -lt 1 -or @($p.members).Count -gt 16 -or @($p.members|Sort-Object -Unique).Count -ne @($p.members).Count -or
       @($p.members|Where-Object {$_ -ceq $p.actor}).Count -ne 1 -or @($p.members|Where-Object {$_ -cnotmatch '^\d+\.\d+$'}).Count -ne 0 -or
       $p.site -cnotmatch '^43\.11:8-Newwworld-INGAME/\d+$' -or $p.counter -cnotmatch '^43\.11:8-Newwworld-INGAME/\d+$' -or
       $p.record -isnot [string] -or !$p.record -or $p.units -ne 1 -or $p.price -le 0 -or $p.buyerBefore -lt $p.price -or
       $p.buyerBefore-$p.buyerAfter -ne $p.price -or $p.sellerAfter-$p.sellerBefore -ne $p.price -or $p.playerAfter -ne $p.playerBefore -or
       $p.stockBefore -le 0 -or $p.stockBefore-$p.stockAfter -ne 1 -or $p.stockAfter -lt 0 -or $p.digest -cnotmatch '^[A-F0-9]{64}$' -or
       $p.sameBag -ne $true -or $p.bagBefore -ne 0 -or $p.bagAfter -ne 1 -or $p.sameGrid -ne $true -or $p.sameActor -ne $true -or
       $p.sameMemberSet -ne $true -or $p.sameContact -ne $true -or $p.sameObject -ne $true -or $p.otherTradeConfounded -ne $false -or
       $p.delivered -ne $true -or $p.retained -ne $true -or $p.delivery -ne $false -or $p.readOnly -ne $true -or
       $e.paid -ne $true -or $e.retained -ne $true -or $e.delivery -ne $false -or $e.readOnly -ne $true -or $e.writes -ne $false){return 'native-negative'}
    $exit=@($rows|Where-Object kind -CEQ EXIT)
    if($e.pass -ne $true){if($e.exit -eq $false -and $exit.Count -eq 0){return 'native-paid-retained-exit-not-witnessed'};return 'native-negative'}
    if($exit.Count -ne 1 -or $e.exit -ne $true -or $e.reason -cne 'native-paid-retained-same-buyer-exit'){return 'native-negative'}
    $x=$exit[0].d
    if($x.tick -le $p.tick -or $x.paidTick -ne $p.tick -or $e.tick -ne $x.tick -or $x.actor -cne $p.actor -or $x.buyerSquad -ne $p.buyerSquad -or
       $x.record -cne $p.record -or $x.digest -cne $p.digest -or $x.bag -ne 1 -or $x.buyerMoney -ne $p.buyerAfter -or $x.distance -lt 15 -or
       $x.nativeOutdoor -ne $true -or $x.sameObject -ne $true -or $x.continuous -ne $true -or $x.continuityFrames -ne ($x.tick-$p.tick) -or
       $x.firstOutdoorTick -ne ($x.tick-1) -or $x.readOnly -ne $true -or $x.delivery -ne $false){return 'native-negative'}
    $os=@($rows|Where-Object kind -CEQ OUTDOOR|Select-Object -Last 2)
    if($os.Count -ne 2){return 'native-negative'}
    for($i=0;$i -lt 2;$i++){
        $o=$os[$i].d
        if($o.tick -ne ($x.tick-1+$i) -or $o.actor -cne $p.actor -or $o.digest -cne $p.digest -or $o.sameObject -ne $true -or
           $o.nativeOutdoor -ne $true -or $o.sequence -ne ($i+1) -or $o.distance -lt 15 -or @($o.position).Count -ne 3 -or
           @($o.position|Where-Object {$_ -isnot [long] -and $_ -isnot [double] -or ![double]::IsFinite([double]$_)}).Count){return 'native-negative'}
    }
    'native-paid-retained-same-buyer-exit'
}
