[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$ClientDirectory,
    [Parameter(Mandatory)][string]$BridgeAssembly
)

$ErrorActionPreference = 'Stop'
$directory = (Resolve-Path -LiteralPath $ClientDirectory).Path
foreach ($name in 'Meitou.Core.dll', 'Meitou.Data.dll', 'Meitou.Simulation.dll', 'MeitouClient.dll') {
    [void][Reflection.Assembly]::LoadFrom((Join-Path $directory $name))
}
[void][Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $BridgeAssembly).Path)

$stock = [Meitou.Simulation.Items.Inventory]::new(1, 1)
$cargo = [Meitou.Simulation.Items.Inventory]::new(1, 1)
$lot = [Meitou.Simulation.Items.ItemInstance]::new()
$lot.Record = '1515-gamedata.base'
$lot.Width = 1
$lot.Height = 1
$lot.StackLimit = 1
$lot.Quantity = 2
$lot.Section = 'main'
$stock.Items.Add($lot)
[long]$buyer = 100
[long]$seller = 0

$purchase = [LivingEconomyBridge.Meitou.ProcurementSettlement]
if ($purchase::TryPurchase($stock, $lot, $cargo, 2, 20, 20, [ref]$buyer, [ref]$seller) -or
    $purchase::TryPurchase($stock, $lot, $cargo, 1, 20, 21, [ref]$buyer, [ref]$seller) -or
    $purchase::TryPurchase($stock, $lot, $cargo, 1, 101, 101, [ref]$buyer, [ref]$seller) -or
    $cargo.Items.Count -ne 0 -or $lot.Quantity -ne 2 -or $buyer -ne 100 -or $seller -ne 0) {
    throw 'A rejected purchase changed stock, cargo or money.'
}
if (!$purchase::TryPurchase($stock, $lot, $cargo, 1, 20, 20, [ref]$buyer, [ref]$seller) -or
    $cargo.Items.Count -ne 1 -or $cargo.Items[0].Quantity -ne 1 -or
    $lot.Quantity -ne 1 -or $buyer -ne 80 -or $seller -ne 20) {
    throw 'The first accepted purchase did not conserve units and funds.'
}
$secondCargo = [Meitou.Simulation.Items.Inventory]::new(1, 1)
if (!$purchase::TryPurchase($stock, $lot, $secondCargo, 1, 20, 20, [ref]$buyer, [ref]$seller) -or
    $purchase::TryPurchase($stock, $lot, $cargo, 1, 20, 20, [ref]$buyer, [ref]$seller) -or
    $stock.Items.Count -ne 0 -or $secondCargo.Items[0].Quantity -ne 1 -or $buyer -ne 60 -or $seller -ne 40) {
    throw 'The final unit was not transferred exactly once.'
}
Write-Output 'Verified: capacity, stale price and insufficient funds reject cleanly; accepted purchases conserve goods and money.'

$missing = [LivingEconomyBridge.Meitou.LocalProcurement].GetMethod('MissingCargoUnits', [Reflection.BindingFlags]'Static,NonPublic')
$backpack = [Meitou.Simulation.Items.ItemInstance]::new()
$backpack.Record = 'qa-backpack'
$backpack.Section = 'backpack_attach'
$backpack.Contents = $secondCargo
$cargo.Items.Add($backpack)
if ($missing.Invoke($null, @($cargo, $lot.Record, 3)) -ne 1 -or
    $missing.Invoke($null, @($cargo, $lot.Record, 2)) -ne 0) {
    throw 'Expected the carrier to have one unit in its main grid and one in its equipped backpack.'
}
Write-Output 'Verified: a carrier with one unit in each inventory is short one unit at target three and none at target two.'
