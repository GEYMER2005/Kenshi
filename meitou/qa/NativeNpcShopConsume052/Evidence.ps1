function Confirm-NativeNpcShopConsume([string[]]$Lines) {
    try{$rows=@($Lines|ForEach-Object {
        if($_ -cmatch 'NPC_SHOP_CONSUME052 (?<kind>[A-Z_]+) (?<json>\{.*\})\s*$'){@{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}}
    })}catch{return 'native-negative'}
    $arm=@($rows|Where-Object kind -CEQ ARMED);$paid=@($rows|Where-Object kind -CEQ PAID_CONSUMED);$end=@($rows|Where-Object kind -CEQ END)
    if($arm.Count -ne 1 -or $paid.Count -ne 1 -or $end.Count -ne 1 -or $arm[0].d.site -cne '43.11:12-Newwworld-INGAME' -or
       $arm[0].d.readOnly -ne $true -or $end[0].d.reason -cne 'native-paid-consumed-no-retained-cargo'){return 'native-negative'}
    $p=$paid[0].d;$e=$end[0].d
    if($p.tick -isnot [long] -or $p.callbackTick -ne $p.tick -or $p.beforeTick -ne ($p.tick-1) -or $e.tick -ne $p.tick -or
       $p.actor -cnotmatch '^\d+\.\d+$' -or $p.buyerSquad -lt 0 -or $p.sellerSquad -lt 0 -or $p.buyerSquad -eq $p.sellerSquad -or
       $p.buyerFaction -ne $p.sellerFaction -or $p.buyerFaction -lt 0 -or $p.nativePurse -cne 'npc-squad' -or $p.humanFaction -ne $false -or $p.ownPurse -isnot [bool] -or
       @($p.members).Count -lt 1 -or @($p.members).Count -gt 16 -or @($p.members|Sort-Object -Unique).Count -ne @($p.members).Count -or
       @($p.members|Where-Object {$_ -ceq $p.actor}).Count -ne 1 -or @($p.members|Where-Object {$_ -cnotmatch '^\d+\.\d+$'}).Count -ne 0 -or
       $p.site -cnotmatch '^43\.11:12-Newwworld-INGAME/\d+$' -or $p.record -isnot [string] -or !$p.record -or $p.units -ne 1 -or $p.price -le 0 -or
       $p.buyerBefore -lt $p.price -or $p.buyerBefore-$p.buyerAfter -ne $p.price -or $p.sellerAfter-$p.sellerBefore -ne $p.price -or
       $p.playerAfter -ne $p.playerBefore -or $p.stockBefore -le 0 -or $p.stockBefore-$p.stockAfter -ne 1 -or $p.stockAfter -lt 0 -or
       $p.digest -cnotmatch '^[A-F0-9]{64}$' -or $p.sameBag -ne $true -or $p.bagUnchanged -ne $true -or $p.sameGrid -ne $true -or $p.sameActor -ne $true -or
       $p.sameMemberSet -ne $true -or $p.sameContact -ne $true -or $p.otherTradeConfounded -ne $false -or
       $p.delivered -ne $false -or $p.retained -ne $false -or $p.delivery -ne $false -or $p.readOnly -ne $true -or
       $e.pass -ne $true -or $e.paid -ne $true -or $e.retained -ne $false -or $e.delivery -ne $false -or $e.readOnly -ne $true -or $e.writes -ne $false){return 'native-negative'}
    'native-paid-consumed-no-retained-cargo'
}
