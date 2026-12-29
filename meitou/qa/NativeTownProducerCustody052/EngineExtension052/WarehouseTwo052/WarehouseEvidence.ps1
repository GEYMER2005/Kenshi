# Additional independent warehouse markers; never replace the native two-lot proof.
function Confirm-WarehouseTwo052([string[]]$Lines,[string]$Arm,[long]$FinalTick){
    if($Arm -cnotin @('control-two','active-two')){throw 'Wrong warehouse arm'}
    $rows=@($Lines|ForEach-Object {if($_ -cmatch 'DRY2_052 (?<kind>WAREHOUSE_[A-Z]+) (?<json>\{.*\})\s*$'){@{Kind=$Matches.kind;D=($Matches.json|ConvertFrom-Json -AsHashtable)}}})
    $site='44.11:18205514-LEBWarehousePorter052QA-INGAME';$owner='18205502-LEBWarehousePorter052QA.mod'
    $expected=if($Arm -eq 'active-two'){'WAREHOUSE_OUTPUT'}else{'WAREHOUSE_CONTROL'}
    if($rows.Count -ne 4 -or ($rows.Kind -join ',') -cne "WAREHOUSE_ABSENCE,WAREHOUSE_REGISTER,WAREHOUSE_GRID,$expected"){throw 'Warehouse registration/terminal witness incomplete or repeated'}
    $a,$b,$c,$d=$rows.D
    foreach($row in $rows){if($row.D.Tick -isnot [long] -or $row.D.Tick -lt 0 -or $row.D.Tick -gt $FinalTick -or $row.D.site -cne $site -or $row.D.miner -cne $a.miner -or $row.D.porter -cne $a.porter){throw 'Warehouse scope, clock or actor changed'}}
    if([string]::IsNullOrWhiteSpace($a.miner) -or [string]::IsNullOrWhiteSpace($a.porter) -or $a.miner -ceq $a.porter -or $a.aliases -ne 0 -or $b.Tick-$a.Tick -lt 30 -or $c.Tick-$b.Tick -lt 15 -or $c.Tick -ge $d.Tick -or $b.owner -cne $owner -or $c.owner -cne $owner -or $b.kind -cne 'native-empty-registration-only' -or $c.units -ne 0 -or $c.serializedUnits -ne 0 -or $c.width -ne 6 -or $c.height -ne 3 -or $c.product -cne '580-gamedata.base' -or $d.units -ne 0 -or $d.serializedUnits -ne 0 -or $d.transfers -ne 0 -or $d.Tick+1 -ne $FinalTick){throw 'Warehouse exact empty-grid/role/terminal invariant refused'}
    $mines=@($Lines|ForEach-Object {if($_ -cmatch 'DRY2_052 MINED (?<json>\{.*\})\s*$'){$Matches.json|ConvertFrom-Json -AsHashtable}})
    if($mines.Count -lt 1 -or $mines[0].Tick -le $c.Tick -or $mines[0].actor -cne $a.miner){throw 'Warehouse registration must precede actual mining receipt'}
    if($Arm -eq 'active-two'){
        $product=@($Lines|ForEach-Object {if($_ -cmatch 'DRY2_052 OUTPUT (?<json>\{.*\})\s*$'){$Matches.json|ConvertFrom-Json -AsHashtable}})
        if($product.Count -ne 1 -or $product[0].Tick -ne $d.Tick -or $product[0].actor -cne $d.miner -or $d.product -cne $c.product){throw 'Warehouse output must be same native production frame, not separate stock'}
    }
}
