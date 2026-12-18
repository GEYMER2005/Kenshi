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
$settings=$settingsType.GetConstructors()[0].Invoke([object[]]@('/Bridge-QA-Test','counter','warehouse',$item,[uint64]7,30,5,20,[single]40,[uint64]13,[long]5,'pickup',0,$null,$null,$null))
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

# Check the actual Harmony patch against the pinned engine method, not just string matching.
[void][Reflection.Assembly]::LoadFrom((Join-Path $ClientDirectory '0Harmony.dll'))
$scope=[LivingEconomyBridge.Meitou.NativeShopScope]::new('/Bridge-QA-Test','home-A','template-A',42)
Assert-True ($scope.Matches('/Bridge-QA-Test',$true,'home-A','home-A','template-A',42)) 'Exact managed shop rejected'
Assert-True (!$scope.Matches('/Bridge-QA-Other',$true,'home-A','home-A','template-A',42)) 'Wrong save affected'
Assert-True (!$scope.Matches('/Bridge-QA-Test',$false,'home-A','home-A','template-A',42)) 'Server affected'
Assert-True (!$scope.Matches('/Bridge-QA-Test',$true,'home-B','home-A','template-A',42)) 'Wrong shop affected'
Assert-True (!$scope.Matches('/Bridge-QA-Test',$true,'home-A','home-B','template-A',42)) 'Wrong home affected'
Assert-True (!$scope.Matches('/Bridge-QA-Test',$true,'home-A','home-A','template-B',42)) 'Wrong trader template affected'
Assert-True (!$scope.Matches('/Bridge-QA-Test',$true,'home-A','home-A','template-A',43)) 'Replacement faction affected'

$guard=$assembly.GetType('LivingEconomyBridge.Meitou.ScopedNativeRestock',$true)
$flags=[Reflection.BindingFlags]'Static,NonPublic'
$method=$guard.GetMethod('Target',$flags).Invoke($null,$null)
$patch=[HarmonyLib.Harmony]::new('living-economy-bridge.qa-porters')
[void]$guard.GetMethod('Install',$flags).Invoke($null,[object[]]@($patch,$scope))
Assert-True ([HarmonyLib.Harmony]::GetPatchInfo($method).Owners.Contains($patch.Id)) 'Managed refill guard not installed'
$walk=[Meitou.Simulation.OpenGroundWalkability]::new([Func[single,single,single]]{param($x,$z) [single]0})
$world=[Meitou.Simulation.World]::new([Meitou.Simulation.WorldSettings]::new(),$walk,$null,$null)
$scene=[Meitou.Simulation.WorldStart]::new([Meitou.Simulation.WorldStartKind]::Load,'/Bridge-QA-Test')
$world.TellReady($scene)
$squad=[Meitou.Simulation.Factions.Squad]::new()
$squad.Id=7; $squad.TemplateId='template-A'; $squad.Faction=42; $squad.Money=123
$squad.HomeBuilding=[Meitou.Data.World.TownBuilding]::new('home-A','Fixture','fixture-record',[Numerics.Vector3]::Zero,0,$false,$false,[Meitou.Data.World.HomeSpot[]]@())
$shop=[Meitou.Simulation.Trading.Shop]::new()
$shop.Building='home-A'
$template=[Meitou.Data.Gameplay.SquadTemplate]::new()
# The engine would need live trade data to execute Refill. A matching prefix must prevent it entirely.
$engine=[Runtime.CompilerServices.RuntimeHelpers]::GetUninitializedObject([Meitou.Simulation.Trading.TradeSystem])
[void]$method.Invoke($engine,[object[]]@($world,$squad,$shop,$template))
Assert-True ($shop.Fills -eq 0 -and $shop.Stock.Items.Count -eq 0 -and $squad.Money -eq 123) 'First fill created stock or money'
$shop.Fills=1; $shop.NextRestockTick=31
$itemLot=(Grid 3).Items[0]
Assert-True ($shop.Stock.Add($itemLot)) 'Could not add pre-existing inventory to test shop'
[void]$method.Invoke($engine,[object[]]@($world,$squad,$shop,$template))
Assert-True ($shop.Fills -eq 1 -and $shop.NextRestockTick -eq 31 -and (Count-Sku $shop.Stock) -eq 3 -and $squad.Money -eq 123) 'Restock replaced physical goods or money'
$patch.Unpatch($method,[HarmonyLib.HarmonyPatchType]::Prefix,$patch.Id)
Write-Output 'PASS: scoped native refill prefix prevents first and later fills without clearing stock or affecting other saves/shops.'

# Drive the actual serial order, porter and pickup commands in a minimal Meitou world.
# Test placement only: this validates distance gates and stock moves, not pathfinding.
$sceneWorld=[Meitou.Simulation.World]::new([Meitou.Simulation.WorldSettings]::new(),$walk,$null,$null)
$sceneWorld.TellReady($scene)
$data=[Meitou.Data.Gameplay.Construction.MachineData]::new()
$data.Id='fixture-machine'; $data.Name='Fixture medicine box'
$registerMachine=$sceneWorld.Machines.GetType().GetMethod('Add',[Reflection.BindingFlags]'Instance,NonPublic')
function Add-Box([string]$id,[single]$x,[int]$stock) {
    $pos=[Numerics.Vector3]::new($x,0,0)
    $site=[Meitou.Simulation.Construction.BuildSite]::new()
    $site.Id=$id; $site.Record='fixture-machine'; $site.Name='fixture'; $site.Position=$pos
    $site.Owner=42; $site.Complete=$true
    $sceneWorld.Buildings.Add($site)
    $m=[Meitou.Simulation.Production.Machine]::new()
    $m.Site=$id; $m.Data=$data; $m.Position=$pos; $m.Storage=Grid $stock
    [void]$registerMachine.Invoke($sceneWorld.Machines,[object[]]@($m))
    return $m
}
function Add-Actor([single]$x,[bool]$player,[int]$squadId) {
    $hot=[Meitou.Simulation.CharacterHot]::new()
    $hot.Position=[Numerics.Vector3]::new($x,0,0)
    $cold=[Meitou.Simulation.CharacterCold]::new()
    $cold.Name="Fixture at $x"; $cold.IsPlayer=$player
    $cold.Faction=42
    $cold.SquadId=$squadId; $cold.Inventory=Grid 0
    return $sceneWorld.Characters.Spawn($hot,$cold,0)
}
$counter=Add-Box 'counter' 0 30
$depot=Add-Box 'warehouse' 40 20
$pickupBox=Add-Box 'pickup' 8 0
$buyerId=Add-Actor 0 $true -1
$sellerId=Add-Actor 0 $false 9
$carrierId=Add-Actor 40 $false -1
$fixtureMerchant=[Meitou.Simulation.Factions.Squad]::new()
$fixtureMerchant.Id=9; $fixtureMerchant.Faction=42; $fixtureMerchant.Leader=$sellerId; $fixtureMerchant.TemplateId='template-A'
$fixtureMerchant.Shop=[Meitou.Simulation.Trading.Shop]::new()
$sceneWorld.Squads.Add($fixtureMerchant)
$sceneWorld.Player.Money=500
[uint64]$sellerPersistent=$sceneWorld.LastingIds.GetOrGive($sellerId).Value
[uint64]$porterPersistent=$sceneWorld.LastingIds.GetOrGive($carrierId).Value
$domain=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,$porterPersistent,30,5)
$settings=$settingsType.GetConstructors()[0].Invoke([object[]]@('/Bridge-QA-Test','counter','warehouse',$item,$porterPersistent,30,5,30,[single]15,$sellerPersistent,[long]5,'pickup',0,$null,$null,$null))
$status=[Activator]::CreateInstance($statusType,$true)
$adapter=$adapterType.GetConstructors()[0].Invoke([object[]]@($settings,$domain,$status,[Action[string]]{param($message) Write-Host $message}))
$adapter.Ready($sceneWorld,$true)
$orderCommand=$assembly.GetType('LivingEconomyBridge.Meitou.PorterOrderCommand',$true).GetConstructors()[0].Invoke([object[]]@($buyerId,50,30,20,[long]0,'counter'))
$claimCommand=$assembly.GetType('LivingEconomyBridge.Meitou.PorterClaimCommand',$true).GetConstructors()[0].Invoke([object[]]@($buyerId,[long]1,'counter'))
$adapter.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($orderCommand,$orderCommand))
$buyerBag=$sceneWorld.Characters.Cold($buyerId.Slot).Inventory
$porterBag=$sceneWorld.Characters.Cold($carrierId.Slot).Inventory
Assert-True ((Count-Sku $buyerBag) -eq 30 -and $sceneWorld.Player.Money -eq 350 -and $fixtureMerchant.Money -eq 150) 'First handoff was not physical or the command was double charged'
$sceneWorld.Characters.Place($buyerId.Slot,[Numerics.Vector3]::new(500,0,0),0)
$adapter.SlowWorld($sceneWorld)
Assert-True ((Count-Sku $depot.Storage) -eq 0 -and (Count-Sku $porterBag) -eq 20 -and $sceneWorld.Player.Money -eq 350) 'Away buyer prevented warehouse pickup or was charged remotely'
$sceneWorld.Characters.Place($carrierId.Slot,[Numerics.Vector3]::new(8,0,0),0)
$adapter.SlowWorld($sceneWorld)
Assert-True ((Count-Sku $pickupBox.Storage) -eq 20 -and (Count-Sku $porterBag) -eq 0 -and $sceneWorld.Player.Money -eq 350) 'No physical unloaded shipment in pickup box'
$adapter.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($claimCommand))
Assert-True ((Count-Sku $pickupBox.Storage) -eq 20 -and $sceneWorld.Player.Money -eq 350) 'Distant player claimed order remotely'
$sceneWorld.Characters.Place($buyerId.Slot,[Numerics.Vector3]::new(8,0,0),0)
$adapter.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($claimCommand,$claimCommand))
Assert-True ((Count-Sku $pickupBox.Storage) -eq 0 -and (Count-Sku $buyerBag) -eq 50 -and $sceneWorld.Player.Money -eq 250 -and $fixtureMerchant.Money -eq 250) 'Pickup settlement lost stock or double charged'
# Two actual scoped adapters in one world share the very same warehouse inventory.
$restockLot=(Grid 20).Items[0]
[void]$depot.Storage.Add($restockLot)
$counterB=Add-Box 'counter-b' 7 0
$sellerB=Add-Actor 7 $false 10
$porterB=Add-Actor 40 $false -1
$standB=[Meitou.Simulation.Factions.Squad]::new()
$standB.Id=10; $standB.Faction=42; $standB.TemplateId='template-B'; $standB.Leader=$sellerB
$standB.Shop=[Meitou.Simulation.Trading.Shop]::new()
$sceneWorld.Squads.Add($standB)
[uint64]$pidB=$sceneWorld.LastingIds.GetOrGive($porterB).Value
[uint64]$sidB=$sceneWorld.LastingIds.GetOrGive($sellerB).Value
$domainB=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,$pidB,30,5)
$settingsB=$settingsType.GetConstructors()[0].Invoke([object[]]@('/Bridge-QA-Test','counter-b','warehouse',$item,$pidB,30,5,30,[single]15,$sidB,[long]5,$null,0,$null,$null,$null))
$statusB=[Activator]::CreateInstance($statusType,$true)
$adapterB=$adapterType.GetConstructors()[0].Invoke([object[]]@($settingsB,$domainB,$statusB,[Action[string]]{param($message)}))
$adapterB.Ready($sceneWorld,$true)
$typeOrder=$assembly.GetType('LivingEconomyBridge.Meitou.PorterOrderCommand',$true).GetConstructors()[0]
$cross=$typeOrder.Invoke([object[]]@($buyerId,15,0,20,[long]1,'counter'))
$adapterB.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($cross))
Assert-True ($domainB.Save().LastOrder -eq 0) 'A distant or neighbouring shop accepted a command not addressed to it'
$adapter.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($cross))
Assert-True ($domain.Order(2).AtWarehouse -eq 15 -and $domainB.View($counterB.Storage,$depot.Storage).AtWarehouse -eq 5) 'Shared warehouse did not deduct the reservation from the other shop'
$stale=$typeOrder.Invoke([object[]]@($buyerId,10,0,20,[long]0,'counter-b'))
$adapterB.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($stale))
Assert-True ($domainB.Save().LastOrder -eq 0) 'A stale competing quote oversold the warehouse'
$good=$typeOrder.Invoke([object[]]@($buyerId,5,0,5,[long]0,'counter-b'))
$adapterB.Inputs($sceneWorld,[Meitou.Simulation.SimCommand[]]@($good))
Assert-True ($domainB.Order(1).AtWarehouse -eq 5 -and $domain.View($counter.Storage,$depot.Storage).AtWarehouse -eq 0 -and
    (Count-Sku $depot.Storage) -eq 20 -and $sceneWorld.Player.Money -eq 250) 'The two adapters overbooked the depot or charged for reserved goods'
Write-Output 'PASS: two scoped shops share one warehouse, route commands to their own counter and reject a stale competing quote.'
$sceneWorld.Dispose()
$world.Dispose()
Write-Output 'PASS: actual Meitou serial adapter moved 30 at counter and 20 via pickup, refused remote claim, charged 250 once.'

# Save records are independent, but reservations must rejoin one pool before the first simulation phase.
$stock=Grid 30; $shelf=Grid 0; $otherShelf=Grid 5; $carry=Grid 0
$one=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5,10)
$two=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,8,30,5,10)
$pool=[LivingEconomyBridge.Meitou.SharedWarehouseReservations]::new(10)
$pool.Attach($one,$true); $pool.Attach($two,$true)
$id1=$one.Reserve(11,14,5,$shelf,$stock)
$id2=$two.Reserve(12,11,5,$otherShelf,$stock)
Assert-True ($id1 -gt 0 -and $id2 -gt 0 -and $two.DesiredRefill($otherShelf,$stock) -eq 0) 'A second shop refilled using reserved stock'
$re1=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,7,30,5,10)
$re2=[LivingEconomyBridge.Meitou.ShopPorterLedger]::new($item,8,30,5,10)
Assert-True ($re1.Restore($one.Save()) -and $re2.Restore($two.Save())) 'Could not restore the two ledgers'
$pool=[LivingEconomyBridge.Meitou.SharedWarehouseReservations]::new(10)
$pool.Attach($re2,$true); $pool.Attach($re1,$true)
Assert-True ($re1.View($shelf,$stock).AtWarehouse -eq 0 -and $re2.View($otherShelf,$stock).AtWarehouse -eq 0) 'Reload duplicated reservations'
$damagedStock=Grid 18
Assert-True ($re1.CollectOrder($id1,7,$damagedStock,$carry,14) -eq 2 -and (Count-Sku $damagedStock) -eq 16) 'An order consumed another shop allocation after stock loss'
$pool.Attach($re2,$false)
Assert-True ($re1.CollectOrder($id1,7,$stock,$carry,14) -eq 0 -and $re1.View($shelf,$stock).AtWarehouse -eq 0) 'A corrupt peer order did not fail closed'
Write-Output 'PASS: group reservations survive reload, retain the shared floor, and protect other shops after loss or unreadable state.'
