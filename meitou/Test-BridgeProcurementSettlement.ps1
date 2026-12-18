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
$assembly = [Reflection.Assembly]::LoadFrom((Resolve-Path -LiteralPath $BridgeAssembly).Path)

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

$move = $assembly.GetType('LivingEconomyBridge.Meitou.InventoryTransfer', $true).GetMethod('TryMoveUpTo', [Reflection.BindingFlags]'Static,NonPublic')
$carrierStock = [Meitou.Simulation.Items.Inventory]::new(1, 1)
$warehouse = [Meitou.Simulation.Items.Inventory]::new(1, 1)
$batch = $lot.Copy()
$batch.Quantity = 2
$carrierStock.Items.Add($batch)
if ($move.Invoke($null, @($carrierStock, $batch, $warehouse, 2)) -ne 1 -or
    $batch.Quantity -ne 1 -or $warehouse.Items.Count -ne 1 -or $warehouse.Items[0].Quantity -ne 1 -or
    $move.Invoke($null, @($carrierStock, $batch, $warehouse, 1)) -ne 0 -or $batch.Quantity -ne 1) {
    throw 'Partial warehouse unload did not conserve the batch.'
}
Write-Output 'Verified: a warehouse with one free slot receives one of two units and leaves the rest with the carrier.'

$orderType = $assembly.GetType('LivingEconomyBridge.Meitou.ScopedProcurementOrder', $true)
$systemType = $assembly.GetType('LivingEconomyBridge.Meitou.ScopedProcurement', $true)
$order = $orderType.GetConstructors()[0].Invoke(@(
    'C:/QA/Bridge-QA-Test', 0, 0, 'test-shop', '1515-gamedata.base', 3, [long]20,
    [float]60, 3, 'test-storage', [float]5, $null, [uint64]0
))
$logger = [Action[string]]{ param($line) }
$system = $systemType.GetConstructors()[0].Invoke(@($order, $logger))
$resume = $systemType.GetMethod('CanResumeIn', [Reflection.BindingFlags]'Instance,NonPublic')
if ($resume.Invoke($system, @('C:/QA/Bridge-QA-Followup'))) {
    throw 'An unrelated QA save must not start a fresh order.'
}
$testCases = @(
    @{ Input = [byte[]](0, 2, 0, 0, 0, 37, 0, 0, 0, 0, 0, 0, 0); Expected = '0,2,0,0,0,37,0,0,0,0,0,0,0'; CanResume = $true }
    @{ Input = [byte[]](0, 2, 0, 0, 0, 37, 0); Expected = '1,0,0,0,0' }
    @{ Input = [byte[]](0, 2, 0, 0, 0); Expected = '1,0,0,0,0' }
    @{ Input = [byte[]](1); Expected = '1,0,0,0,0' }
    @{ Input = [byte[]](0, 1, 0); Expected = '1,0,0,0,0' }
    @{ Input = [byte[]](0, 4, 0, 0, 0); Expected = '1,0,0,0,0' }
    @{ Input = [byte[]](1, 2, 0, 0, 0); Expected = '1,0,0,0,0' }
)
foreach ($test in $testCases) {
    $inputState = [IO.MemoryStream]::new($test.Input)
    $outputState = [IO.MemoryStream]::new()
    try {
        $system.Read($inputState)
        $system.Write($outputState)
        if (($outputState.ToArray() -join ',') -ne $test.Expected) {
            throw 'Unexpected restored procurement state.'
        }
        if ($resume.Invoke($system, @('C:/QA/Bridge-QA-Followup')) -ne [bool]$test.CanResume -or
            $resume.Invoke($system, @('C:/QA/OrdinarySave')) -or
            $resume.Invoke($system, @('C:/OtherProfile/Bridge-QA-Followup'))) {
            throw 'Unexpected delivery continuation scope.'
        }
    } finally {
        $inputState.Dispose()
        $outputState.Dispose()
    }
}
Write-Output 'Verified: in-transit quantity round-trips; completed legacy and invalid saves cannot start another purchase.'

if ([LivingEconomyBridge.Meitou.ProcurementRestockPolicy]::Active($false, 6, 5, 20) -or
    ![LivingEconomyBridge.Meitou.ProcurementRestockPolicy]::Active($false, 5, 5, 20) -or
    ![LivingEconomyBridge.Meitou.ProcurementRestockPolicy]::Active($true, 6, 5, 20) -or
    [LivingEconomyBridge.Meitou.ProcurementRestockPolicy]::Active($true, 20, 5, 20)) {
    throw 'Warehouse replenishment oscillates or stops before reaching the target.'
}
$automatic = $orderType.GetConstructors()[0].Invoke([object[]]@(
    'C:/QA/Bridge-QA-Test', 0, 0, 'test-shop', '1515-gamedata.base', 3, [long]20,
    [float]60, 20, 'test-storage', [float]5, 5, [uint64]37
))
$system = $systemType.GetConstructors()[0].Invoke(@($automatic, $logger))
foreach ($test in @(
    @{ Bytes = [byte[]](0, 2, 0, 0, 0, 37, 0, 0, 0, 0, 0, 0, 0, 1); Valid = $true },
    @{ Bytes = [byte[]](0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1); Valid = $true },
    @{ Bytes = [byte[]](0, 2, 0, 0, 0, 21, 0, 0, 0, 0, 0, 0, 0, 1); Valid = $false },
    @{ Bytes = [byte[]](0, 2, 0, 0, 0, 37, 0, 0, 0, 0, 0, 0, 0, 0); Valid = $false }
)) {
    $in = [IO.MemoryStream]::new($test.Bytes)
    $out = [IO.MemoryStream]::new()
    $system.Read($in)
    $system.Write($out)
    $expected=if($test.Valid){ $test.Bytes -join ',' } else { '1,0,0,0,0,0,0,0,0,0,0,0,0,0' }
    if (($out.ToArray() -join ',') -ne $expected) {
        throw 'Recurring procurement state failed a valid or invalid save round-trip.'
    }
}
Write-Output 'Verified: the low watermark starts one replenishment cycle, the high watermark closes it, and reload retains the same carrier and open cycle.'
