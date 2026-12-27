[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$PickupLog,
    [Parameter(Mandatory)][string]$ReturnLog,
    [Parameter(Mandatory)][string]$ReplayLog,
    [Parameter(Mandatory)][ValidateRange(1,1000)][int]$Units
)
$ErrorActionPreference='Stop'
function Evidence([string]$path,[string]$stage,[string]$suffix) {
    $rows=@(Select-String -LiteralPath $path -Pattern ('LEB_ORDER_COLD052 PASS '+$stage+
        ' order=(?<id>[0-9a-f]{32}) revision=(?<rev>[23]) '+$suffix+'$'))
    if($rows.Count -ne 1 -or (Select-String -LiteralPath $path -Pattern 'LEB_ORDER_COLD052 FAIL' -Quiet)){
        throw "$stage is missing a unique native witness"
    }
    return ,$rows[0].Matches[0].Groups
}
$balances=' cats=(?<cash>[0-9]+)/(?<purse>[0-9]+) owned=(?<owned>[0-9]+)'
$a=Evidence $PickupLog pickup ('stock=(?<stock0>[0-9]+)->(?<stock1>[0-9]+) cargo=(?<cargo0>[0-9]+)->(?<cargo1>[0-9]+) tagged=(?<tagged>[0-9]+)'+$balances+' nativePrice=(?<price>[1-9][0-9]*)')
$b=Evidence $ReturnLog return ('stock=(?<stock1>[0-9]+)->(?<stock0>[0-9]+) cargo=(?<cargo1>[0-9]+)->(?<cargo0>[0-9]+)'+$balances)
$c=Evidence $ReplayLog replay ('stock=(?<stock0>[0-9]+) cargo=(?<cargo0>[0-9]+)'+$balances)
foreach($key in 'id','stock0','cargo0','cash','purse','owned'){
    if($a[$key].Value -cne $b[$key].Value -or $a[$key].Value -cne $c[$key].Value){
        throw "Across-process mismatch: $key"
    }
}
foreach($key in 'stock1','cargo1'){
    if($a[$key].Value -cne $b[$key].Value){throw "In-transit mismatch: $key"}
}
if($a['rev'].Value -ne '2' -or $b['rev'].Value -ne '3' -or $c['rev'].Value -ne '3' -or
   [long]$a['tagged'].Value -ne $Units -or
   [long]$a['stock0'].Value-[long]$a['stock1'].Value -ne $Units -or
   [long]$a['cargo1'].Value-[long]$a['cargo0'].Value -ne $Units){throw 'Wrong native pickup/return journal and inventory conservation.'}
"PASS Witnessed unpaid native custody across two cold loads; order $($a['id'].Value); $Units units; no payment or replay."
