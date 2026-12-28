$ErrorActionPreference='Stop'
. "$PSScriptRoot/PaidCargoCutGuards.ps1"
$settle=@{receiptKind='WindowBuy';exactReceipt=$true;exactBuyer=$true;exactSeller=$true;exactStock=$true;
 exactVariant=$true;unchangedOtherPack=$true;receipts=1;rawCallbacks=1;Units=2;buyerPackQty=2;buyerPackStacks=2;
 Price=80;shelfBefore=15;shelfAfter=13;buyerBefore=750;buyerAfter=670;sellerBefore=50;sellerAfter=130;tick=300}
$cut=@{paid=80;purse=670;tick=450;record='1533661-rebirth.mod';sku='1913-gamedata.base';units=2;puts=0;
 terminalWithoutPut=$true;cargo='A'*64;disk='B'*64;other='C'*64}
function Reject([scriptblock]$case,[string]$msg){try{& $case}catch{if($_.Exception.Message -like "$msg*"){return};throw};throw 'Failed to reject'}
Assert-PaidCargoCut $settle $cut 0 1
foreach($field in 'exactReceipt','exactBuyer','exactSeller','unchangedOtherPack'){
    $bad=$settle.Clone();$bad[$field]=$false;Reject {Assert-PaidCargoCut $bad $cut 0 1} 'Unreconciled'
}
$bad=$cut.Clone();$bad.units=4;Reject {Assert-PaidCargoCut $settle $bad 0 1} 'Unreconciled'
Reject {Assert-PaidCargoCut $settle $cut 1 1} 'Unreconciled'
Reject {Assert-PaidCargoCut $settle $cut 0 2} 'Unreconciled'
$path='D:\Kenshi-LEB-Test\Flour052-Run-test\profile\save\Bridge-QA-PaidCargo052-Cold'
Assert-CargoSlot $path $path ('A'*64) ('A'*64)
Reject {Assert-CargoSlot ($path+'-other') $path ('A'*64) ('A'*64)} 'Wrong native'
Reject {Assert-CargoSlot $path $path ('B'*64) ('A'*64)} 'Wrong native'
'PASS: executable paid/native cut/scope guards; no gameplay or file writes'
