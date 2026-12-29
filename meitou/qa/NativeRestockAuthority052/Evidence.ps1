function Confirm-NativeRestockAuthority([string[]]$Lines) {
    $rows=@($Lines|ForEach-Object {
        if($_ -cmatch 'RESTOCK_AUTHORITY052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'){
            @{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}
        }
    })
    $a=@($rows|Where-Object kind -CEQ ARMED);$e=@($rows|Where-Object kind -CEQ END)
    $auth=@($rows|Where-Object kind -CEQ AUTHORITY);$p=@($rows|Where-Object kind -CEQ PERIODIC);$rolls=@($rows|Where-Object kind -CEQ ROLL)
    if($a.Count -ne 1 -or $a[0].d.site -cne '43.11:12-Newwworld-INGAME' -or $a[0].d.readOnly -ne $true -or
       $a[0].d.daily -ne $false -or $e.Count -ne 1 -or $e[0].d.readOnly -ne $true -or $e[0].d.writes -ne $false -or
       $e[0].d.pass -ne $true -or $p.Count -ne 1){return 'native-negative'}
        $d=$p[0].d;$terminal=$e[0].d
    if($auth.Count -ne 1){return 'native-negative'}
    $q=$auth[0].d
    if($q.site -cne $a[0].d.site -or $q.BuildingId -cne '4028-TwoStorey.mod' -or $q.nativeIndexed -ne $true -or
       $q.authority -cne 'exact-native-index-reference' -or $q.virtualStock -ne $false -or $q.IsShop -isnot [bool] -or
       $q.seller -ne $d.seller -or $q.actor -cne $d.actor -or $q.actor -cnotmatch '^\d+\.\d+$' -or $q.tick -gt $d.beforeTick -or
       $d.nativeIndexed -ne $true -or $d.beforeShopperWheat -lt 0 -or $d.afterShopperWheat -lt 0 -or
       $d.beforeShopperWheat -gt $d.beforeWheat -or $d.afterShopperWheat -gt $d.afterWheat){return 'native-negative'}
    $ids=@($q.fixtureIds);$shopper=@($q.shopperIds);$decl=@($q.refillFixtures)
    if(!$ids.Count -or !$shopper.Count -or $ids.Count -ne $decl.Count -or ($ids -join '|') -cne (@($q.Containers)-join '|') -or
       ($ids -join '|') -cne (@($decl|ForEach-Object {$_.Id})-join '|') -or @($ids|Select-Object -Unique).Count -ne $ids.Count -or
       ($shopper -join '|') -cne (@($decl|Where-Object {$_.SellsToShoppers -eq $true}|ForEach-Object {$_.Id})-join '|') -or
       @($decl|Where-Object {$_.HoldsShopStock -ne $true -or $_.Function -notin @(2,9,13) -or $_.SellsToShoppers -ne ($_.Function -eq 9)}).Count){return 'native-negative'}
    $r=@($rolls|Where-Object {$_.d.tick -eq $d.tick -and $_.d.fill -eq $d.afterFill})
    if($r.Count -ne 1 -or $r[0].d.passThrough -ne $true -or $r[0].d.initial -ne $false -or $r[0].d.seller -ne $d.seller -or $r[0].d.actor -cne $d.actor -or
       $d.identity -ne $true -or $d.tradeConfound -ne $false -or $d.beforeTick+1 -ne $d.tick -or
       $d.beforeFill -lt 1 -or $d.beforeFill+1 -ne $d.afterFill -or $d.priorDue -gt $d.tick -or $d.newDue -le $d.tick -or
       $d.beforeWheat -le 0 -or $d.generatedWheat -le 0 -or $d.afterWheat -le 0 -or
       $d.missingWheat -le 0 -or $d.missingWheat -gt $d.beforeWheatRows -or
       $r[0].d.priorCut -ne $d.beforeTick -or $r[0].d.priorDue -ne $d.priorDue -or $r[0].d.priorWheat -ne $d.beforeWheat -or
       $r[0].d.generatedWheat -ne $d.generatedWheat -or $r[0].d.hookWheat -ne $d.hookWheat -or
       $terminal.tick -ne $d.tick -or $terminal.reason -cne 'native-periodic-made-wheat-and-replaced-existing-object'){return 'native-negative'}
    $controls=@($rows|Where-Object {$_.kind -ceq 'CONTROL' -and $_.d.site -ceq $d.control -and $_.d.site -cne $a[0].d.site})
    if(!$d.control -or !@($controls|Where-Object {$_.d.tick -lt $d.tick}).Count -or !@($controls|Where-Object {$_.d.tick -eq $d.tick}).Count){return 'native-periodic-replacement-no-complete-control'}
    'native-periodic-replacement-with-observed-unrelated-control'
}
