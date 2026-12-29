function Confirm-IdleCensus([string[]]$Lines) {
    $rows=@($Lines|ForEach-Object {if($_ -cmatch 'PORTERIDLE052 (?<kind>[A-Z]+) (?<json>\{.*\})\s*$'){@{kind=$Matches.kind;d=($Matches.json|ConvertFrom-Json -AsHashtable)}}})
    $a=@($rows|Where-Object kind -CEQ ARMED);$v=@($rows|Where-Object kind -CEQ VIRGIN);$m=@($rows|Where-Object kind -CEQ MINER);$s=@($rows|Where-Object kind -CEQ STOCK);$e=@($rows|Where-Object kind -CEQ END)
    if($a.Count -ne 1 -or $v.Count -ne 1 -or $m.Count -ne 1 -or $s.Count -ne 1 -or $e.Count -ne 1 -or
       $a[0].d.nativeGoal -ne 37211 -or $a[0].d.desire -ne 0 -or $a[0].d.readOnly -ne $true -or $a[0].d.startsPermitted -ne $false -or
       $v[0].d.virgin -ne $true -or $v[0].d.stock -ne 0 -or $m[0].d.nativeOperate -ne $true -or $m[0].d.actor -cne $s[0].d.miner -or $s[0].d.stock -lt 1){return 'native-negative'}
    $d=$e[0].d
    if($d.pass -ne $true -or $d.reason -cne 'bounded-census-complete' -or $d.readOnly -ne $true -or $d.startsPermitted -ne $false -or $d.unexpected -ne 0 -or
       $d.virgin -ne $true -or $d.stockNoted -ne $true -or $d.minerWitness -ne $true -or $d.porter -ceq $m[0].d.actor -or $d.porter -cnotmatch '^\d+\.\d+$' -or
       $d.sourceSamples -le 0 -or $d.maxStock -lt 1 -or $d.admission -ne $false -or $d.walked -ne $false -or $d.custody -ne $false -or
       $d.tick -le $s[0].d.tick -or $s[0].d.tick -le $m[0].d.tick -or $d.strictSchedule -gt $d.sourceSamples -or $d.patrolSchedule -gt $d.sourceSamples -or
       $d.aligned30 -gt $d.strictSchedule -or $d.askStrict -gt $d.askTotal -or $d.askPatrol -gt $d.askTotal -or $d.askNoExactStamp -gt $d.askTotal -or $d.askStateChanged -gt $d.askTotal -or $d.askPatrol+$d.askStateChanged+$d.askNoExactStamp -gt $d.askTotal){return 'native-negative'}
    if($d.askPatrol -gt 0){return 'native-passive-census-observed-exact-patrol-asks-no-admission'}
    'native-passive-census-no-exact-patrol-ask-no-admission'
}
