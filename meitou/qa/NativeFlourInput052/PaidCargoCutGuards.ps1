function Assert-PaidCargoCut($settle,$cut,[int]$putBegins,[int]$paidCount){
    if($putBegins -ne 0 -or $paidCount -ne 1 -or $settle.receiptKind -cne 'WindowBuy' -or
       $settle.exactReceipt -cne $true -or $settle.exactBuyer -cne $true -or $settle.exactSeller -cne $true -or
       $settle.exactStock -cne $true -or $settle.exactVariant -cne $true -or $settle.unchangedOtherPack -cne $true -or
       $settle.receipts -ne 1 -or $settle.rawCallbacks -ne 1 -or $settle.Units -ne 2 -or
       $settle.buyerPackQty -ne 2 -or $settle.buyerPackStacks -ne 2 -or
       $settle.Price -le 0 -or $settle.Price -gt 80 -or $settle.Price -ne $cut.paid -or
       $settle.shelfBefore-$settle.shelfAfter -ne 2 -or
       $settle.buyerBefore-$settle.buyerAfter -ne $settle.Price -or
       $settle.sellerAfter-$settle.sellerBefore -ne $settle.Price -or $settle.buyerAfter -ne $cut.purse -or
       $settle.tick -ge $cut.tick -or $cut.record -cne '1533661-rebirth.mod' -or
       $cut.sku -cne '1913-gamedata.base' -or $cut.units -ne 2 -or $cut.puts -ne 0 -or
       $cut.terminalWithoutPut -cne $true -or
       @($cut.cargo,$cut.disk,$cut.other | Where-Object {$_ -cnotmatch '^[A-F0-9]{64}$'}).Count -ne 0){
        throw 'Unreconciled, duplicated or otherwise unbound native paid cargo.'
    }
}
function Assert-CargoSlot([string]$actual,[string]$expected,[string]$hash,[string]$expectedHash){
    if($actual -cne $expected -or (Split-Path -Leaf $actual) -cne 'Bridge-QA-PaidCargo052-Cold' -or
       $hash -cnotmatch '^[A-F0-9]{64}$' -or $hash -cne $expectedHash){throw 'Wrong native cold slot or quick fingerprint.'}
}
