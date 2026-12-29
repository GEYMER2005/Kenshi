function Confirm-NativeNpcShopExit([string[]]$Lines) {
    $rows=@($Lines|ForEach-Object {
        if($_ -cmatch 'NPC_SHOP_EXIT052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'){
            @{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}
        }
    })
    $armed=@($rows|Where-Object kind -CEQ ARMED);$terminal=@($rows|Where-Object kind -CEQ END)
    if($armed.Count -ne 1 -or $armed[0].d.site -cne '43.11:12-Newwworld-INGAME' -or
       $terminal.Count -ne 1 -or $terminal[0].d.readOnly -ne $true -or $terminal[0].d.writes -ne $false){return 'native-negative'}
    $paid=@($rows|Where-Object kind -CEQ PAID);$exit=@($rows|Where-Object kind -CEQ EXIT)
    $end=$terminal[0].d
    if($end.pass -ne $true){
        if($paid.Count -eq 1 -and $paid[0].d.Delivered -eq $false){return 'native-measured-payment-consumed-no-cargo'}
        return 'native-negative'
    }
    if($paid.Count -ne 1 -or $exit.Count -ne 1){return 'native-negative'}
    $p=$paid[0].d;$x=$exit[0].d
    if($p.Delivered -ne $true -or $p.actor -cnotmatch '^\d+\.\d+$' -or
       $p.Units -ne 1 -or $p.Price -le 0 -or $p.buyerBefore-$p.buyerAfter -ne $p.Price -or
       $p.sellerAfter-$p.sellerBefore -ne $p.Price -or $p.stockBefore-$p.stockAfter -ne 1 -or $p.bagBefore -ne 0 -or $p.bagAfter -ne 1 -or
       $p.Tick -ge $x.tick -or $x.paidTick -ne $p.Tick -or $x.actor -cne $p.actor -or $end.actor -cne $p.actor -or
       $x.record -cne $p.Record -or $x.digest -cne $p.digest -or $p.digest -cnotmatch '^[A-F0-9]{64}$' -or
       $x.nativeOutdoor -ne $true -or $x.bag -ne 1 -or $x.buyerMoney -ne $p.buyerAfter -or $x.distance -lt 15 -or
       $end.tick -ne $x.tick -or $end.reason -cne 'native-paid-retained-same-buyer-exit'){return 'native-negative'}
    'native-paid-retained-same-buyer-exit'
}
