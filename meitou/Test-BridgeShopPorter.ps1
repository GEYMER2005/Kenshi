[CmdletBinding()]
param([Parameter(Mandatory)][string]$ClientDirectory,[Parameter(Mandatory)][string]$BridgeAssembly)
$ErrorActionPreference = 'Stop'
foreach($n in 'Meitou.Core.dll','Meitou.Data.dll','Meitou.Simulation.dll','MeitouClient.dll'){
    [void][Reflection.Assembly]::LoadFrom((Join-Path $ClientDirectory $n))
}
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $BridgeAssembly).Path)
$item = '209-gamedata.base'
function Grid([int]$stock, [int]$width=10, [int]$height=10, [int]$stack=60) {
    $i=[Meitou.Simulation.Items.Inventory]::new($width,$height)
    if($stock){
        $lot=[Meitou.Simulation.Items.ItemInstance]::new()
        $lot.Record=$item; $lot.Quantity=$stock; $lot.Width=1; $lot.Height=1; $lot.StackLimit=$stack; $lot.Section='main'
        if(!$i.Add($lot)){throw 'Invalid test fixture'}
    }
    return ,$i
}
function Count-Sku($grid) {
    return [int](($grid.Items|Where-Object Record -eq $item|Measure-Object -Property Quantity -Sum).Sum)
}
function Assert-True([bool]$ok,[string]$reason) { if(!$ok){throw $reason} }

$shelf=Grid 30; $warehouse=Grid 20; $cargo=Grid 0; $buyer=Grid 0
$book=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$view=$book.View($shelf,$warehouse)
Assert-True ($view.AtCounter -eq 30 -and $view.AtWarehouse -eq 20 -and $view.Total -eq 50) '30 now + 20 later expected'
$id=$book.Reserve(11,50,5,$shelf,$warehouse)
Assert-True ($id -gt 0 -and $book.Reserve(12,1,5,$shelf,$warehouse) -eq 0) 'Two buyers oversold existing stock'
Assert-True ((Count-Sku $shelf) -eq 30 -and (Count-Sku $warehouse) -eq 20 -and (Count-Sku $cargo) -eq 0) 'Reservation created or moved goods'
[long]$cash=400; [long]$merchant=7
Assert-True ($book.HandOffCounter($id,12,$shelf,$buyer,30,[ref]$cash,[ref]$merchant) -eq 0) 'Wrong buyer collected reserved order'
Assert-True ($book.HandOffCounter($id,11,$shelf,$buyer,30,[ref]$cash,[ref]$merchant) -eq 30) 'Counter handoff failed'
Assert-True ($cash -eq 250 -and $merchant -eq 157 -and (Count-Sku $buyer) -eq 30) 'Counter debit not backed by a physical handoff'
Assert-True ($book.DesiredRefill($shelf,$warehouse) -eq 0) 'Refill jumped ahead of order'
Assert-True ($book.CollectOrder($id,7,$warehouse,$cargo,20) -eq 20 -and (Count-Sku $warehouse) -eq 0 -and (Count-Sku $cargo) -eq 20) 'Warehouse did not release a physical shipment'
Assert-True ($cash -eq 250 -and $merchant -eq 157) 'Cargo was charged before handoff'

# Round-trip the order state without synthesizing its cargo.
$save=$book.Save()
$options=[System.Text.Json.JsonSerializerOptions]::new()
$encoded=[System.Text.Json.JsonSerializer]::Serialize([object]$save,[LivingEconomyBridge.Meitou.ShelfPorterState],$options)
$save=[System.Text.Json.JsonSerializer]::Deserialize([string]$encoded,[LivingEconomyBridge.Meitou.ShelfPorterState],$options)
$restored=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
Assert-True ($restored.Restore($save)) 'Could not restore transit state'
Assert-True ($restored.HandOffCargo($id,11,7,(Grid 0),$buyer,20,[ref]$cash,[ref]$merchant) -eq 0) 'Missing cargo was synthesized'
Assert-True ($restored.HandOffCargo($id,11,7,$cargo,$buyer,20,[ref]$cash,[ref]$merchant) -eq 20) 'Restored buyer did not receive actual cargo'
Assert-True ($restored.HandOffCargo($id,11,7,$cargo,$buyer,20,[ref]$cash,[ref]$merchant) -eq 0 -and $cash -eq 150 -and $merchant -eq 257 -and (Count-Sku $buyer) -eq 50 -and (Count-Sku $cargo) -eq 0) 'Reload/retry duplicated stock or payment'
Write-Output 'PASS: 30 counter + 20 physical cargo, two buyers, partial billing, persisted reservations and no duplicate handoff.'

$second=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$shelf=Grid 5; $warehouse=Grid 35; $cargo=Grid 0
Assert-True ($second.DesiredRefill($shelf,$warehouse) -eq 25) 'Wrong refill batch at threshold'
Assert-True ($second.CollectRefill(7,$shelf,$warehouse,$cargo,25) -eq 25 -and (Count-Sku $shelf) -eq 5) 'Shelf was changed before physical arrival'
Assert-True ($second.DeliverRefill(7,$cargo,$shelf) -eq 25 -and (Count-Sku $warehouse) -eq 10 -and (Count-Sku $cargo) -eq 0 -and (Count-Sku $shelf) -eq 30) 'Physical refill failed to conserve stock'

$third=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$warehouse=Grid 20; $cargo=Grid 0; $shelf=Grid 0
$id=$third.Reserve(11,20,5,$shelf,$warehouse)
Assert-True ($third.CollectOrder($id,7,$warehouse,$cargo,20) -eq 20 -and $third.ReportCargoLost(7)) 'Could not record an observed shipment loss'
Assert-True ($third.HandOffCargo($id,11,7,(Grid 0),$buyer,20,[ref]$cash,[ref]$merchant) -eq 0 -and $cash -eq 150 -and (Count-Sku $warehouse) -eq 0 -and $third.DesiredRefill($shelf,$warehouse) -eq 0) 'Lost goods reappeared or were charged'
Write-Output 'PASS: physical refill at 5/30, no inventory creation, and no charge or phantom restock after loss.'

# A customer who leaves does not block the porter or pay until picking up the physical goods.
$box=Grid 0; $shelf=Grid 0; $warehouse=Grid 12; $cargo=Grid 0; $buyer=Grid 0; $other=Grid 0
$parked=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$a=$parked.Reserve(11,8,5,$shelf,$warehouse)
$b=$parked.Reserve(12,4,7,$shelf,$warehouse)
[long]$cash=100; [long]$merchant=0; [long]$otherCash=100
Assert-True ($parked.CollectOrder($a,7,$warehouse,$cargo,8) -eq 8) 'First pickup shipment not collected'
Assert-True ($parked.StagePickup($a,7,$cargo,$box,8) -eq 8 -and (Count-Sku $cargo) -eq 0 -and $cash -eq 100) 'Staging did not transfer physical stock or billed early'
Assert-True ($parked.CollectOrder($b,7,$warehouse,$cargo,4) -eq 4 -and $parked.StagePickup($b,7,$cargo,$box,4) -eq 4) 'An absent buyer blocked the next order'
Assert-True ((Count-Sku $box) -eq 12 -and (Count-Sku $warehouse) -eq 0 -and (Count-Sku $buyer) -eq 0 -and $merchant -eq 0) 'Pickup stock or balance inconsistent'
Assert-True (!$parked.Cancel($a,11)) 'Cancelling discarded stock that was already staged'
Assert-True ($parked.HandOffPickup($a,12,$box,$other,8,[ref]$otherCash,[ref]$merchant) -eq 0) 'Wrong buyer claimed another order'

# Round-trip through the actual binary save reader/writer of the registered adapter.
$assembly=[LivingEconomyBridge.Meitou.ShopPorterLedger].Assembly
$settingsType=$assembly.GetType('LivingEconomyBridge.Meitou.ShopPorterSettings',$true)
$adapterType=$assembly.GetType('LivingEconomyBridge.Meitou.ScopedShopPorter',$true)
$statusType=$assembly.GetType('LivingEconomyBridge.Meitou.ShopPorterStatus',$true)
$settings=$settingsType.GetConstructors()[0].Invoke([object[]]@('/Bridge-QA-Test','counter','warehouse',$item,[uint64]7,30,5,20,[single]40,[uint64]13,[long]5,'pickup',0))
$status=[Activator]::CreateInstance($statusType,$true)
$adapter=$adapterType.GetConstructors()[0].Invoke([object[]]@($settings,$parked,$status,[Action[string]]{param($message)}))
$stream=[IO.MemoryStream]::new()
$adapter.Write($stream)
$stream.Position=0
$restored=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$reloaded=$adapterType.GetConstructors()[0].Invoke([object[]]@($settings,$restored,$status,[Action[string]]{param($message)}))
$reloaded.Read($stream)
Assert-True ($restored.Order($a).AtPickup -eq 8 -and $restored.Order($b).AtPickup -eq 4) 'Binary save lost staged orders'
Assert-True ($restored.HandOffPickup($a,11,(Grid 11),$buyer,8,[ref]$cash,[ref]$merchant) -eq 0 -and $merchant -eq 0) 'A looted box paid out stock assigned to a different customer'
Assert-True ($restored.HandOffPickup($a,11,(Grid 13),$buyer,8,[ref]$cash,[ref]$merchant) -eq 0 -and $cash -eq 100) 'A contaminated pickup box paid out untracked stock'
Assert-True ($restored.HandOffPickup($b,12,$box,$other,10,[ref]$otherCash,[ref]$merchant) -eq 4 -and $otherCash -eq 72 -and (Count-Sku $box) -eq 8) 'Second buyer did not receive exactly their allocation'
Assert-True ($restored.HandOffPickup($a,11,$box,$buyer,8,[ref]$cash,[ref]$merchant) -eq 8 -and $cash -eq 60 -and $merchant -eq 68) 'First buyer was not charged only for their own goods'
Assert-True ($restored.HandOffPickup($a,11,$box,$buyer,8,[ref]$cash,[ref]$merchant) -eq 0 -and (Count-Sku $box) -eq 0 -and (Count-Sku $buyer) -eq 8 -and $merchant -eq 68) 'Claim retry duplicated stock or money'
Write-Output 'PASS: unpaid pickup storage, second order while buyer away, binary reload, looted or contaminated box safety, and exact single-claim billing.'

# Recovery when only part of an order was unloaded before the carrier was lost.
$box=Grid 0; $shelf=Grid 0; $warehouse=Grid 6; $cargo=Grid 0; $buyer=Grid 0
$split=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$id=$split.Reserve(11,6,5,$shelf,$warehouse)
Assert-True ($split.CollectOrder($id,7,$warehouse,$cargo,6) -eq 6 -and $split.StagePickup($id,7,$cargo,$box,2) -eq 2) 'Failed to stage first split'
Assert-True ($split.ReportCargoLost(7) -and $split.Order($id).AtPickup -eq 2 -and $split.Order($id).InTransit -eq 0) 'Cargo loss discarded shipment already in pickup'
[long]$cash=100; [long]$merchant=0
Assert-True ($split.HandOffPickup($id,11,$box,$buyer,6,[ref]$cash,[ref]$merchant) -eq 2 -and $cash -eq 90 -and $merchant -eq 10) 'Lost cargo was sold or staged goods lost'
Write-Output 'PASS: loss of unparked cargo preserves only physical staged units.'

# The deadline is absolute game time. At expiry goods travel back with the porter, no payment/refund.
$box=Grid 0; $shelf=Grid 0; $warehouse=Grid 6; $cargo=Grid 0; $buyer=Grid 0
$expiry=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$id=$expiry.Reserve(11,6,5,$shelf,$warehouse)
Assert-True ($expiry.CollectOrder($id,7,$warehouse,$cargo,6) -eq 6 -and $expiry.StagePickup($id,7,$cargo,$box,6,1440) -eq 6) 'Could not stage an order with a deadline'
[long]$cash=100; [long]$merchant=0
Assert-True ($expiry.CollectExpiredPickup($id,7,$box,$cargo,2,1439) -eq 0) 'Early return'
Assert-True ($expiry.HandOffPickup($id,11,$box,$buyer,6,[ref]$cash,[ref]$merchant,1440) -eq 0) 'Expired goods sold'
Assert-True ($expiry.CollectExpiredPickup($id,7,$box,$cargo,2,1440) -eq 2 -and (Count-Sku $box) -eq 4 -and (Count-Sku $cargo) -eq 2 -and (Count-Sku $warehouse) -eq 0) 'Expiry credited warehouse before the carrier arrived'
$stream=[IO.MemoryStream]::new()
$adapter=$adapterType.GetConstructors()[0].Invoke([object[]]@($settings,$expiry,$status,[Action[string]]{param($message)}))
$adapter.Write($stream)
$stream.Position=0
$restored=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5)
$reloaded=$adapterType.GetConstructors()[0].Invoke([object[]]@($settings,$restored,$status,[Action[string]]{param($message)}))
$reloaded.Read($stream)
Assert-True ($restored.Order($id).Returning -and $restored.Order($id).PickupDeadline -eq 1440 -and $restored.Order($id).InTransit -eq 2) 'Deadlines or reverse freight were lost from save'
Assert-True ($restored.DeliverExpiredPickup($id,7,(Grid 0),$warehouse) -eq 0) 'Return manufactured missing cargo'
Assert-True ($restored.DeliverExpiredPickup($id,7,$cargo,$warehouse) -eq 2 -and $restored.DeliverExpiredPickup($id,7,$cargo,$warehouse) -eq 0) 'Return was duplicated'
Assert-True ($restored.CollectExpiredPickup($id,7,$box,$cargo,4,1441) -eq 4 -and $restored.DeliverExpiredPickup($id,7,$cargo,$warehouse) -eq 4 -and (Count-Sku $warehouse) -eq 6 -and $cash -eq 100 -and $merchant -eq 0) 'Returned goods or money were not conserved'
Write-Output 'PASS: expired pickup returns physical stock after binary reload, no early credit or payment.'

$reserve=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5,10)
$shelf=Grid 5; $warehouse=Grid 24; $cargo=Grid 0
Assert-True ($reserve.View($shelf,$warehouse).AtWarehouse -eq 14 -and $reserve.DesiredRefill($shelf,$warehouse) -eq 14) 'Emergency reserve advertised to the public'
Assert-True ($reserve.Reserve(11,20,5,$shelf,$warehouse) -eq 0) 'An order consumed emergency stock'
$id=$reserve.Reserve(11,19,5,$shelf,$warehouse)
Assert-True ($id -gt 0 -and $reserve.CollectOrder($id,7,(Grid 11),$cargo,14) -eq 1) 'A shortage since quoting may not eat into the reserve'
$refillReserve=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5,10)
$cargo=Grid 0
Assert-True ($refillReserve.CollectRefill(7,$shelf,$warehouse,$cargo,25) -eq 14 -and (Count-Sku $warehouse) -eq 10) 'Refill consumed town reserve'
Write-Output 'PASS: warehouse floor survives order reservations, late stock loss and shelf refill.'
