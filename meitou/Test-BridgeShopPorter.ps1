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
