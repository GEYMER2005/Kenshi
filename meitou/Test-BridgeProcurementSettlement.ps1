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


# A seated NPC is not AmIdle, but ordinary rest is interruptible for the designated freight carrier.
$walk = $assembly.GetType('LivingEconomyBridge.Meitou.LocalProcurementDelivery', $true).GetMethod('CanStartWalk', [Reflection.BindingFlags]'Static,NonPublic')
$walker = [Meitou.Simulation.CharacterCold]::new()
$walker.AmIdle = $false
$seated = [Meitou.Simulation.Movement.CharacterTask]::Rest
if (!$walk.Invoke($null, @($walker, $seated))) { throw 'An unassigned seated carrier must be able to leave for freight.' }
foreach ($held in [Meitou.Simulation.Locks.HeldState]::Bed, [Meitou.Simulation.Locks.HeldState]::Imprisoned) {
    $walker.InSomething = $held
    if ($walk.Invoke($null, @($walker, $seated))) { throw 'Freight must not pull a carrier out of a bed or custody.' }
}
$walker.InSomething = [Meitou.Simulation.Locks.HeldState]::None
$walker.InCombat = $true
if ($walk.Invoke($null, @($walker, $seated))) { throw 'Freight must leave combat alone.' }
$walker.InCombat = $false
$walker.Fleeing = $true
if ($walk.Invoke($null, @($walker, $seated))) { throw 'Freight must not stop flight.' }
$walker.Fleeing = $false
$walker.AmIdle = $true  # stale health cache must not take over a current walking task
if ($walk.Invoke($null, @($walker, [Meitou.Simulation.Movement.CharacterTask]::GoTo))) {
    throw 'Freight must not replace a walk based on a stale AmIdle flag.'
}
$walker.Running = [Meitou.Simulation.Ai.RunningTask]::new($seated, [Meitou.Data.Gameplay.Ai.TaskType]::Rest,
    [Meitou.Simulation.Ai.TaskSource]::Order, -1, [Meitou.Simulation.CharacterId]::None, $null, 1)
if ($walk.Invoke($null, @($walker, $seated))) { throw 'Freight must not replace another rest order.' }
Write-Output 'Verified: voluntary sitting does not stall freight; active tasks, beds and custody are respected.'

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
    [float]60, 3, 'test-storage', [float]5, $null, [uint64]0, $null, $false, $null
))
$logger = [Action[string]]{ param($line) }
$system = ($systemType.GetConstructors([Reflection.BindingFlags]"Instance,NonPublic,Public") | Where-Object {$_.GetParameters().Length -eq 2}).Invoke(@($order, $logger))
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
    [float]60, 20, 'test-storage', [float]5, 5, [uint64]37, $null, $false, $null
))
$system = ($systemType.GetConstructors([Reflection.BindingFlags]"Instance,NonPublic,Public") | Where-Object {$_.GetParameters().Length -eq 2}).Invoke(@($automatic, $logger))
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

# Native route handover with a native platoon of stored members and real inventory.
# Test unload/load setup is explicit; off-screen motion and the arrival event are native. No original game roads are loaded.
$walk=[Meitou.Simulation.OpenGroundWalkability]::new([Func[single,single,single]]{param($x,$z) [single]0})
$world=[Meitou.Simulation.World]::new([Meitou.Simulation.WorldSettings]::new(),$walk,$null,$null)
$world.TellReady([Meitou.Simulation.WorldStart]::new([Meitou.Simulation.WorldStartKind]::Load,'/Bridge-QA-Freight'))
$point=[Numerics.Vector3]::new(70,0,40)
$hot=[Meitou.Simulation.CharacterHot]::new(); $hot.Position=$point
$cold=[Meitou.Simulation.CharacterCold]::new()
$cold.Faction=42; $cold.SquadId=9
$cold.Inventory=[Meitou.Simulation.Items.Inventory]::new(4,4)
$crate=[Meitou.Simulation.Items.ItemInstance]::new()
$crate.Record='1515-gamedata.base'; $crate.Quantity=1; $crate.Width=1; $crate.Height=1; $crate.StackLimit=5; $crate.Section='main'
[void]$cold.Inventory.Add($crate)
$carrier=$world.Characters.Spawn($hot,$cold,0)
[uint64]$identity=$world.LastingIds.GetOrGive($carrier).Value
$squad=[Meitou.Simulation.Factions.Squad]::new()
$squad.Id=9; $squad.PlatoonId=10; $squad.Leader=$carrier; $squad.TemplateId='qa-roamer'; $squad.Faction=42; $squad.Money=99
$world.Squads.Add($squad)
$platoon=[Meitou.Simulation.Factions.Platoon]::new()
$platoon.Id=10; $platoon.SquadId=9; $platoon.Faction=42; $platoon.TemplateId='qa-roamer'
$platoon.State=[Meitou.Simulation.Factions.PlatoonState]::Loaded
$platoon.Position=[Numerics.Vector2]::new(70,40)
$world.Platoons.Add($platoon)
$approach=[LivingEconomyBridge.Meitou.FreightApproach]::new(70,0,40,42)
$routeOrder=$orderType.GetConstructors()[0].Invoke([object[]]@('/Bridge-QA-Freight',0,0,'unused','1515-gamedata.base',1,[long]20,
    [single]15,1,'qa-depot',[single]8,$null,$identity,$approach,$true,$null))
$route=($systemType.GetConstructors([Reflection.BindingFlags]'Instance,NonPublic,Public') | Where-Object {$_.GetParameters().Length -eq 2}).Invoke([object[]]@($routeOrder,$logger))
$route.Ready($world,$true)
$platoon.Held=$true; $platoon.HoldOwner='different-mod'
$route.SlowWorld($world)
if ($platoon.HoldOwner -ne 'different-mod' -or $platoon.ModGoal -or $cold.Inventory.Items.Count -ne 1) {
    throw 'Route overrode a different mod or tampered with cargo.'
}
$platoon.Held=$false; $platoon.HoldOwner=$null
$route.SlowWorld($world)
if ($platoon.HoldOwner -ne 'living-economy-bridge' -or $platoon.ModGoal.X -ne 70 -or $platoon.ModGoal.Y -ne 40) {
    throw 'Loaded expedition did not start a native off-screen route.'
}
$stored=[Meitou.Simulation.Factions.StoredSquad]::new()
$stored.Name='Fixture roaming unit'; $stored.Pinned=$false
$stored.Members.Add([Meitou.Simulation.Factions.StoredMember]::new($cold,$point,0,$true))
[void]$world.Characters.Remove($carrier)
$platoon.Stored=$stored; $platoon.SquadId=-1
$platoon.State=[Meitou.Simulation.Factions.PlatoonState]::Unloaded
$populationData=[Meitou.Simulation.Population.PopulationData]::new()
$populationData.Db=[Meitou.Data.GameDatabase]::new()
foreach ($name in 'Sites','Factions') {
    $property=$populationData.GetType().GetProperty($name)
    $empty=[Array]::CreateInstance($property.PropertyType.GetGenericArguments()[0],0)
    $property.SetValue($populationData,$empty)
}
$populationSettings=[Meitou.Simulation.Population.PopulationSettings]::new()
$populationSettings.Background=$false
$native=[Meitou.Simulation.Population.PopulationSystem]::new($populationData,$populationSettings)
$flags=[Reflection.BindingFlags]'Instance,NonPublic'
$travel=$native.GetType().GetMethod('ModTravel',$flags)
$arrival=$native.GetType().GetMethod('StepModHold',$flags)
$platoon.Position=[Numerics.Vector2]::new(-1530,40)
[void]$travel.Invoke($native,[object[]]@($world,$platoon,[single]1))
[void]$arrival.Invoke($native,[object[]]@($world,$platoon))
if ($platoon.Position.X -le -1530 -or $platoon.Position.X -ge 70 -or $platoon.ModArrived) {
    throw 'Native off-screen caravan did not move gradually.'
}
[void]$travel.Invoke($native,[object[]]@($world,$platoon,[single]1000))
[void]$arrival.Invoke($native,[object[]]@($world,$platoon))
if (!$platoon.ModArrived -or $platoon.Position.X -ne 70) { throw 'Native off-screen arrival was not reached.' }
$site=[Meitou.Simulation.Construction.BuildSite]::new()
$site.Id='qa-depot'; $site.Record='fixture-machine'; $site.Name='fixture'; $site.Position=$point; $site.Owner=42; $site.Complete=$true
$world.Buildings.Add($site)
$data=[Meitou.Data.Gameplay.Construction.MachineData]::new()
$data.Id='fixture-machine'; $data.Name='Fixture depot'
$machine=[Meitou.Simulation.Production.Machine]::new()
$machine.Site='qa-depot'; $machine.Data=$data; $machine.Position=$point
$machine.Storage=[Meitou.Simulation.Items.Inventory]::new(4,4)
[void]$world.Machines.GetType().GetMethod('Add',[Reflection.BindingFlags]'Instance,NonPublic').Invoke($world.Machines,[object[]]@($machine))
$save=[IO.MemoryStream]::new()
$route.Write($save)
$save.Position=0
$restored=($systemType.GetConstructors([Reflection.BindingFlags]'Instance,NonPublic,Public') | Where-Object {$_.GetParameters().Length -eq 2}).Invoke([object[]]@($routeOrder,$logger))
$restored.Read($save)
$restored.Ready($world,$true)
$restored.SlowWorld($world)
if (!$platoon.ModArrived -or $machine.Storage.Items.Count -ne 0 -or $cold.Inventory.Items.Count -ne 1) {
    throw 'Off-screen arrival filled the depot, consumed cargo, or reset the native goal.'
}
$carrier=$world.Characters.Spawn($hot,$cold,0)
if ($world.LastingIds.Find([Meitou.Simulation.LastingId]::new($identity)) -ne $carrier) {
    throw 'Fixture did not preserve the carrier identity.'
}
$squad.Leader=$carrier; $platoon.SquadId=9
$platoon.State=[Meitou.Simulation.Factions.PlatoonState]::Loaded
$ticks = $world.GetType().GetProperty('Tick')
$ticks.SetValue($world, [long]15)
$restored.SlowWorld($world)  # critical: arrive just after the slower dispatch scan
$restored.SlowWorld($world)
$ticks.SetValue($world, [long]0)
if ($machine.Storage.Items.Count -ne 1 -or $machine.Storage.Items[0].Quantity -ne 1 -or
    $cold.Inventory.Items.Count -ne 0 -or $squad.Money -ne 99 -or $platoon.Held) {
    throw 'Returned caravan duplicated goods, charged twice, or did not release its own hold.'
}
Write-Output 'Verified: native off-screen caravan travelled at engine speed and carried the same physical goods; real carrier unloaded once after reload.'

# Missing entities do not count as losses until the native stored roster proves it.
$lostLot=[Meitou.Simulation.Items.ItemInstance]::new()
$lostLot.Record='1515-gamedata.base'; $lostLot.Quantity=1; $lostLot.Width=1; $lostLot.Height=1; $lostLot.StackLimit=5; $lostLot.Section='main'
[void]$cold.Inventory.Add($lostLot)
$loss=($systemType.GetConstructors([Reflection.BindingFlags]'Instance,NonPublic,Public') | Where-Object {$_.GetParameters().Length -eq 2}).Invoke([object[]]@($routeOrder,$logger))
$loss.Ready($world,$true)
$loss.SlowWorld($world)
[void]$world.Characters.Remove($carrier)
$platoon.State=[Meitou.Simulation.Factions.PlatoonState]::Unloaded
$platoon.SquadId=-1
$stored.Members.Clear()
$loss.SlowWorld($world)
if (!$platoon.Held) { throw 'Missing roster incorrectly failed the route.' }
$cold.DiedTick=1
$stored.Dead.Add([Meitou.Simulation.Factions.StoredMember]::new($cold,$point,0,$false))
$loss.SlowWorld($world)
$loss.SlowWorld($world)
if ($platoon.Held -or $machine.Storage.Items[0].Quantity -ne 1 -or $squad.Money -ne 99) {
    throw 'Confirmed caravan loss credited the destination or left the native hold behind.'
}
$world.Dispose()
Write-Output 'Verified: a vanishing carrier is not a loss until confirmed; confirmed death does not credit the depot or debit more money.'

# Check the actual supplier ranking used by the loaded-world scanner.
$offerType=[LivingEconomyBridge.Meitou.LocalSupplierOffer]
$offers=[LivingEconomyBridge.Meitou.LocalSupplierOffer[]]@(
    $offerType::new('far',20,8,90),
    $offerType::new('near-b',5,8,25),
    $offerType::new('near-a',4,8,25),
    $offerType::new('expensive',20,12,10),
    $offerType::new('empty',0,1,1),
    $offerType::new('ambiguous',9,2,1),
    $offerType::new('ambiguous',9,2,2)
)
$choice=[LivingEconomyBridge.Meitou.LocalSupplierSelection]::Pick($offers,8,25,11)
if ($choice.Building -ne 'near-a' -or $choice.Units -ne 3 -or $choice.UnitPrice -ne 8) {
    throw 'Supplier ranking ignored price, proximity, stable tie break or the budget.'
}
if ($null -ne [LivingEconomyBridge.Meitou.LocalSupplierSelection]::Pick($offers,8,7,10) -or
    $null -ne [LivingEconomyBridge.Meitou.LocalSupplierSelection]::Pick($offers,8,200,7)) {
    throw 'Short purse or price ceiling did not stop supplier selection.'
}
Write-Output 'Verified: local supplier ranking respects the purse, price cap, distance, stable ties and ambiguous shops.'
