using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Modding;
using LivingEconomyBridge.Market;
using Meitou.Data.World;
using System.Linq;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal sealed record ScopedProcurementOrder(string SaveFolder, int CarrierSlot, int CarrierGeneration,
    string ShopBuilding, string Item, int Units, long UnitPrice,
    float CounterRange, int? TargetCargoUnits = null, string? DestinationSite = null, float? UnloadRange = null, int? ReorderAt = null, ulong StableCarrier = 0, FreightApproach? OffscreenApproach = null, bool DispatchLoadedCargo = false, float? SupplierRadius = null, int? OfflineCoverageTicks = null)
{
    internal static string KeyFor(ScopedProcurementOrder order)
    {
            var hash = SHA256.HashData(order.ReorderAt is null && order.StableCarrier == 0
                ? JsonSerializer.SerializeToUtf8Bytes(new { order.SaveFolder, order.CarrierSlot, order.CarrierGeneration,
                    order.ShopBuilding, order.Item, order.Units, order.UnitPrice, order.CounterRange,
                    order.TargetCargoUnits, order.DestinationSite, order.UnloadRange })
                : order.OffscreenApproach is null && order.SupplierRadius is null ? JsonSerializer.SerializeToUtf8Bytes(new { order.SaveFolder, order.CarrierSlot,
                    order.CarrierGeneration, order.ShopBuilding, order.Item, order.Units, order.UnitPrice, order.CounterRange,
                    order.TargetCargoUnits, order.DestinationSite, order.UnloadRange, order.ReorderAt, order.StableCarrier })
                : order.OfflineCoverageTicks is null
                    // Preserve q036.6 wire order when this new feature is not configured.
                    ? JsonSerializer.SerializeToUtf8Bytes(new { order.SaveFolder, order.CarrierSlot, order.CarrierGeneration,
                        order.ShopBuilding, order.Item, order.Units, order.UnitPrice, order.CounterRange,
                        order.TargetCargoUnits, order.DestinationSite, order.UnloadRange, order.ReorderAt, order.StableCarrier,
                        order.OffscreenApproach, order.DispatchLoadedCargo, order.SupplierRadius })
                    : JsonSerializer.SerializeToUtf8Bytes(order));
            return  "procurement-order-" + Convert.ToHexString(hash.AsSpan(0, 16));
    }

    private static ScopedProcurementOrder RequireValid(ScopedProcurementOrder? order)
    {
        if (order is null || string.IsNullOrWhiteSpace(order.SaveFolder) ||
            !Path.IsPathFullyQualified(order.SaveFolder) ||
            !Path.GetFileName(Path.TrimEndingDirectorySeparator(order.SaveFolder)).StartsWith("Bridge-QA-", StringComparison.Ordinal) ||
            order.CarrierSlot < 0 || order.CarrierGeneration < 0 ||
            string.IsNullOrWhiteSpace(order.ShopBuilding) || string.IsNullOrWhiteSpace(order.Item) ||
            !VanillaPriceScope.Contains(order.Item) || order.Units <= 0 || order.UnitPrice <= 0 ||
            order.TargetCargoUnits is <= 0 ||
            (order.DestinationSite is not null &&
                (string.IsNullOrWhiteSpace(order.DestinationSite) || order.TargetCargoUnits is null)) ||
            ((order.DestinationSite is null) != (order.UnloadRange is null)) ||
            (order.UnloadRange is float unload && (!float.IsFinite(unload) || unload <= 0)) ||
            (order.ReorderAt is int low && (order.DestinationSite is null || order.StableCarrier == 0 ||
                low < 0 || low >= order.TargetCargoUnits)) ||
            (order.OffscreenApproach is { } approach && (!approach.Valid || order.DestinationSite is null || order.StableCarrier == 0)) ||
            (order.DispatchLoadedCargo && (order.OffscreenApproach is null || order.ReorderAt is not null)) ||
            (order.SupplierRadius is float search && (!float.IsFinite(search) || search is <= 0 or > 10000 ||
                order.ReorderAt is null || order.DispatchLoadedCargo)) ||
            (order.OfflineCoverageTicks is int window && (window is <300 or >30000 || order.ReorderAt is null || order.OffscreenApproach is null || order.DispatchLoadedCargo)) ||
            !float.IsFinite(order.CounterRange) || order.CounterRange <= 0)
            throw new InvalidDataException("Expected a complete order for one Bridge QA save.");
        return order;
    }

    internal static ScopedProcurementOrder[] ReadOrders(string folder,bool strictSingle=false)
    {
        string single=Path.Combine(folder,"procurement-order.json");
        string plural=Path.Combine(folder,"procurement-orders.json");
        bool one=File.Exists(single),many=File.Exists(plural);
        if(!one&&!many)return [];
        if(one&&many)throw new InvalidDataException("Choose the single or the plural procurement file, not both.");
        string file=one?single:plural;
        if(new FileInfo(file).Length>(one?4096:32768))throw new InvalidDataException("Procurement configuration is too large.");
        string json=File.ReadAllText(file);
        var opts=new JsonSerializerOptions{RespectRequiredConstructorParameters=true};
        if(one)
        {
            if(strictSingle)opts.UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
            return [RequireValid(JsonSerializer.Deserialize<ScopedProcurementOrder>(json,opts))];
        }

        // First rollout deliberately excludes mixed-role writers; legacy single-route behavior is unchanged.
        if(new[]{"auto-haul.json","qa-shop-porter.json","qa-shop-porters.json"}.Any(n=>File.Exists(Path.Combine(folder,n))))
            throw new InvalidDataException("Plural procurement cannot share this profile with farm or shop porter rules.");
        opts.UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow;
        var rows=JsonSerializer.Deserialize<ScopedProcurementOrder[]>(json,opts);
        if(rows is null || rows.Length is <2 or >4)
            throw new InvalidDataException("Expected two to four exact routes.");
        var orders=rows.Select(RequireValid).ToArray();
        if(MultiRouteGuard.Validate(orders.Select(o=>new RouteIdentity(o.SaveFolder,o.StableCarrier,o.DestinationSite??"")).ToArray()) is {} error)
            throw new InvalidDataException(error);
        if(orders.Any(o=>o.OffscreenApproach is null) || orders.Select(KeyFor).Distinct(StringComparer.Ordinal).Count()!=orders.Length)
            throw new InvalidDataException("Every plural order needs an explicit dedicated route and a distinct key.");

        var depots=DepotScope.ReadConfigs(folder);
        var paths=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        foreach(var order in orders)
            if(depots.Count(d=>string.Equals(d.SaveFolder,order.SaveFolder,paths) &&
                  d.Site==order.DestinationSite && d.Item==order.Item)!=1)
                throw new InvalidDataException("Every plural route needs exactly one matching physical depot and item scope.");
        return orders.OrderBy(KeyFor,StringComparer.Ordinal).ToArray();
    }

    internal static void RegisterApproved(ModContext context,ScopedProcurementOrder order)
    {
        string key=KeyFor(order);
        if(order.OffscreenApproach is not null)
            context.AddSystem("anchor-"+key["procurement-order-".Length..],_=>new FreightFormation036(order,key,context.Log),SystemAnchor.End);
        context.AddSystem(key,_=>new ScopedProcurement(order,context.Log,key),SystemAnchor.End);
    }

    internal static void Register(ModContext context)
    {
        try
        {
            var orders=ReadOrders(context.Folder);
            // Validate the entire configuration before adding any native tick system.
            foreach(var order in orders)RegisterApproved(context,order);
            if(orders.Length>1)context.Log($"Procurement registered {orders.Length} distinct stable routes.");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {context.Log($"Procurement order ignored: {ex.Message}");}
    }
}

internal sealed class ScopedProcurement(ScopedProcurementOrder order, Action<string> log, string routeTag)
    : ITickSystem, IWorldReady, IModSaveData, IStateHashed
{
    internal ScopedProcurement(ScopedProcurementOrder order, Action<string> log) : this(order, log, "qa-freight-test") { }

    private readonly NativeFreightRoute? route = order.OffscreenApproach is { } target ? new NativeFreightRoute(target, routeTag) : null;
    // Only the current live game epoch can issue an offline purchasing authorization.
    // Cold reload resumes paid inTransit via the existing ledger, never an old authorization.
    private readonly OfflinePurchaseAuthorization? offline = order.OfflineCoverageTicks is int window
        ? new(order.TargetCargoUnits!.Value,order.ReorderAt!.Value,order.Units,window) : null;
    private bool enabled;
    private bool completed;
    private bool replenishing;
    private bool Recurring => order.ReorderAt is not null;
    private int inTransit;
    private LastingId carrierInTransit;
    private LocalPurchaseResult? lastResult;
    private string? lastDeliveryWait;

    public void Ready(World world, bool fromSave)
    {
        enabled = fromSave && CanResumeIn(world.Start.SaveFolder) && (!Recurring && route is null || world.Settings.Server is null);
        if (enabled)
            log(completed ? "Procurement order already completed." :
                inTransit > 0 ? $"Procurement resumed with {inTransit} units in transit." : "Procurement order armed for this QA save.");
    }

    internal bool CanResumeIn(string? saveFolder) =>
        string.Equals(saveFolder, order.SaveFolder, StringComparison.OrdinalIgnoreCase) ||
        (inTransit > 0 && !string.IsNullOrEmpty(saveFolder) &&
         Path.GetFileName(Path.TrimEndingDirectorySeparator(saveFolder)).StartsWith("Bridge-QA-", StringComparison.Ordinal) &&
         string.Equals(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(saveFolder)),
             Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(order.SaveFolder)), StringComparison.OrdinalIgnoreCase));

    public void SlowWorld(World world)
    {
        bool slow = world.Tick % 300 == 0;
        if (!enabled || completed || (!slow && (inTransit == 0 || world.Tick % 15 != 0)))
            return;

        var carrier = order.StableCarrier == 0
            ? new CharacterId(order.CarrierSlot, order.CarrierGeneration)
            : world.LastingIds.Find(new LastingId(order.StableCarrier));
        if (inTransit > 0 && order.DestinationSite is { } site && order.UnloadRange is float range)
        {
            if (carrierInTransit.IsNone)
                return;
            if (slow && route is not null && route.ConfirmedLost(world, carrierInTransit, order.Item))
            {
                log($"Procurement stopped: confirmed loss of {inTransit} units in transit; warehouse unchanged.");
                inTransit = 0;
                carrierInTransit = default;
                completed = true;
                replenishing = false;
                route.Release(world);
                return;
            }
            var restoredCarrier = world.LastingIds.Find(carrierInTransit);
            if (restoredCarrier.IsNone)
            {
                if (slow && route is not null) DeliveryNote(world, site, route.Unloaded(world, carrierInTransit, order.Item));
                return;
            }

            var depot = world.Machines.Find(site);
            if (route is not null && (depot is null || offline is not null &&
                world.Buildings.Find(site) is {} physicalSite && !DepotZoneActive(world,physicalSite.Zone)))
            {
                if (slow) DeliveryNote(world, site, route.Loaded(world, restoredCarrier, carrierInTransit, order.Item, depotLoaded: false));
                return;
            }

            // Capture the short unloading window before the NPC returns to its routine.
            // Out-of-range movement and off-screen routing retain the slower cadence.
            if (!slow && (depot is null || !world.Characters.TryResolveNext(restoredCarrier, out int deliverySlot) ||
                System.Numerics.Vector3.DistanceSquared(world.Characters.Next[deliverySlot].Position, depot.Position) > range * range))
                return;

            int allowedUnloading=inTransit;
            if(offline is not null)
            {
                if(!LocalProcurementDelivery.Coverage(world,restoredCarrier,site,order.Item,order.TargetCargoUnits!.Value,out int covered))
                    return;
                allowedUnloading=Math.Min(inTransit,order.TargetCargoUnits.Value-covered);
                if(allowedUnloading<=0){DeliveryNote(world,site,"live warehouse target already met; paid cargo stays on carrier");return;}
            }
            // Even when a native stand-in arrived, only the real, loaded carrier may unload.
            int arrived = LocalProcurementDelivery.Advance(world, restoredCarrier, site, order.Item, allowedUnloading, range, out var reason,
                order.StableCarrier != 0 && carrierInTransit.Value == order.StableCarrier && route?.OwnsLoadedCarrier(world, restoredCarrier) == true);
            if (arrived == 0 && route is not null && (reason is "carrier started walking" or "carrier is busy or walking"))
                route.Loaded(world, restoredCarrier, carrierInTransit, order.Item, depotLoaded: true);
            DeliveryNote(world, site, reason);
            if (arrived > 0)
            {
                inTransit -= arrived;
                completed = inTransit == 0 && !Recurring;
                if (inTransit == 0)
                {
                    carrierInTransit = default;
                    route?.Release(world);
                }
                log($"Procurement unloaded at {site}: {arrived} {order.Item}; remaining {inTransit}; tick {world.Tick}.");
            }
            return;
        }
        // Observation is a property of the physical depot, not whether the distant carrier is loaded.
        if(offline is not null)
        {
            ClearUnpaidOfflineLease(world);
            ObserveOfflineDepot(world);
        }
        if (order.DispatchLoadedCargo)
        {
            // Dispatch-only mode cannot buy or mint cargo. The designated expedition is already loaded.
            if (order.DestinationSite is not { } delivery || route is null ||
                !world.Characters.TryResolveNext(carrier, out int slot) ||
                world.Characters.Cold(slot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo })
                return;
            if (world.Buildings.Find(delivery) is { } known && (!known.Complete || known.Owner != order.OffscreenApproach!.Faction))
            {
                DeliveryNote(world, delivery, "known warehouse is incomplete or belongs to a different faction");
                return;
            }
            int units = (int)Math.Min(Math.Min(order.Units, order.TargetCargoUnits!.Value), NativeFreightRoute.Units(cargo, order.Item));
            if (units <= 0)
                return;
            var id = new LastingId(order.StableCarrier);
            var outcome = route.Loaded(world, carrier, id, order.Item, world.Machines.Find(delivery) is not null);
            DeliveryNote(world, delivery, outcome);
            if (!route.HasRoute(world))
                return;
            carrierInTransit = id;
            inTransit = units;
            log($"Procurement dispatched {units} already loaded units to {delivery}.");
            return;
        }
        int need = order.Units;
        if (Recurring)
        {
            if(order.DestinationSite is not {} destination || order.TargetCargoUnits is not int target)return;
            if(offline is not null &&
               (world.Buildings.Find(destination) is not {} actualDepot || !DepotZoneActive(world,actualDepot.Zone)))
            {
                TryOfflinePurchase(world,carrier,destination);
                return;
            }
            if(!LocalProcurementDelivery.Coverage(world,carrier,destination,order.Item,target,out int covered))
            {
                if(offline is not null)TryOfflinePurchase(world,carrier,destination);
                return;
            }
            replenishing = ProcurementRestockPolicy.Active(replenishing, covered, order.ReorderAt!.Value, target);
            if (!replenishing)
                return;
            need = Math.Min(need, target - covered);
        }

        LastingId persistentCarrier = default;
        if (order.DestinationSite is not null &&
            world.Characters.TryResolveNext(carrier, out int carrierSlot) && world.Characters.IsAlive(carrier) &&
            world.Characters.Cold(carrierSlot) is { IsPlayer: false })
        {
            persistentCarrier = world.LastingIds.GetOrGive(carrier);
            if (persistentCarrier.IsNone)
            {
                if (lastResult != LocalPurchaseResult.CarrierUnavailable)
                    log("Procurement waiting: carrier has no persistent identity.");
                lastResult = LocalPurchaseResult.CarrierUnavailable;
                return;
            }
        }

        string shop = order.ShopBuilding;
        long cap = order.UnitPrice;
        if (order.SupplierRadius is float radius && order.DestinationSite is { } depotSite)
        {
            // Cargo on hand has precedence over any new order, even when today's market is empty.
            if (world.Characters.TryResolveNext(carrier, out int cs) &&
                world.Characters.Cold(cs)?.Inventory is { } inventory &&
                NativeFreightRoute.Units(inventory, order.Item) is > 0 and var onHand)
            {
                inTransit = (int)Math.Min(need, onHand);
                carrierInTransit = persistentCarrier;
                if (route is not null)
                    DeliveryNote(world, depotSite, route.Loaded(world, carrier, persistentCarrier, order.Item, depotLoaded: true));
                return;
            }
            if (LocalSupplierSelection.Find(world, carrier, order.Item, need, radius, cap) is not { } offer)
                return;
            shop = offer.Building;
            need = offer.Units;
            cap = offer.UnitPrice;
        }

        var result = LocalProcurement.Buy(world, carrier, shop, order.Item, need,
            cap, order.CounterRange, out _, out int deliveryUnits, order.TargetCargoUnits, order.DestinationSite,
            priceIsCeiling: Recurring && order.SupplierRadius is null);
        if (deliveryUnits > 0)
        {
            inTransit = deliveryUnits;
            carrierInTransit = persistentCarrier;
            if (route is not null && order.DestinationSite is { } delivery)
                DeliveryNote(world, delivery, route.Loaded(world, carrier, persistentCarrier, order.Item,
                    world.Machines.Find(delivery) is not null));
        }
        if (Recurring && result == LocalPurchaseResult.OutOfRange)
            LocalProcurementDelivery.WalkToShop(world, carrier, shop);
        completed = !Recurring && inTransit == 0 &&
            (result == LocalPurchaseResult.TargetStockMet || result == LocalPurchaseResult.Delivered);
        if (result == LocalPurchaseResult.Delivered)
            log($"Procurement delivered to carrier {carrier}: {order.Item} at {(Recurring ? "up to " : "")}{order.UnitPrice} cats each; tick {world.Tick}.");
        else if (result == LocalPurchaseResult.TargetStockMet && inTransit > 0)
            log($"Procurement loaded from existing cargo: {inTransit} {order.Item}; carrier {carrier}; tick {world.Tick}.");
        else if (result == LocalPurchaseResult.TargetStockMet)
            log($"Procurement skipped: the target stock of {order.Item} is already covered; carrier {carrier}; tick {world.Tick}.");
        else if (result != lastResult)
            log($"Procurement waiting: {result}; tick {world.Tick}.");
        lastResult = result;
    }

    private static bool DepotZoneActive(World world,ZoneCoordinate zone) =>
        world.ActiveZones?.Contains(zone)==true && world.LoadedZones?.Contains(zone)==true;

    private static bool DepotZoneUnloaded(World world,ZoneCoordinate zone) =>
        world.ActiveZones?.Contains(zone)==false && world.LoadedZones?.Contains(zone)==false &&
        world.RequestedZones?.Contains(zone)==false;

    private void ClearUnpaidOfflineLease(World world)
    {
        if(offline is null || route is null || inTransit!=0 || !route.HasRoute(world))return;
        if(offlineDepotZone is {} zone && DepotZoneUnloaded(world,zone) &&
           offline.Quote(world.Tick,0)>0 && order.DestinationSite is {} id &&
           (world.Buildings.Find(id) is not {} seen || seen.Complete && seen.TownBuilt &&
              seen.Owner==order.OffscreenApproach!.Faction && seen.Zone==zone))
            return;
        route.Release(world);
        offlineSupplierClaim=false;
        log($"Procurement released unpaid supplier lease; no cargo settlement; tick {world.Tick}.");
    }

    private int lastOfflineObserved=-1;
    private bool offlineSupplierClaim;
    private ZoneCoordinate? offlineDepotZone;

    private void ObserveOfflineDepot(World world)
    {
        if(offline is null || order.DestinationSite is not {} destination ||
           order.OffscreenApproach is not {} approach ||
           world.Settings.Server is not null || world.Players.Seats.Count!=1 ||
           !string.Equals(world.Start.SaveFolder,order.SaveFolder,
               OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
            return;
        var machine=world.Machines.Find(destination);
        if(world.Buildings.Find(destination) is {} seen &&
            (!seen.Complete || !seen.TownBuilt || seen.Owner!=approach.Faction))
        {offline.Invalidate(world.Tick);return;}
        if(machine is null || world.Buildings.Find(destination) is not {} known || !DepotZoneActive(world,known.Zone))return;
        // A retained registry object outside an active zone is not a new physical observation.
        if(world.Buildings.Find(destination) is not {Complete:true,TownBuilt:true} building ||
           building.Owner!=approach.Faction || machine.Storage is not {} warehouse ||
           !machine.Data.IsStorage || machine.Data.IsProducer ||
           !machine.Data.Accepts(order.Item,global::Meitou.Data.Fcs.FcsRecordType.Item))
        {offline.Invalidate(world.Tick);return;}
        int covered=(int)Math.Min(int.MaxValue,NativeFreightRoute.Units(warehouse,order.Item));
        offlineDepotZone=building.Zone;
        offline.Observe(world.Tick,covered,0);
        if(lastOfflineObserved!=covered)
        {
            lastOfflineObserved=covered;
            log($"Procurement observed exact live depot {destination}: physical={covered}; offline budget={offline.Quote(world.Tick,0)}; tick {world.Tick}.");
        }
    }

    private void TryOfflinePurchase(World world,CharacterId carrier,string destination)
    {
        if(offline is null || route is null || order.OffscreenApproach is not {} approach ||
           offlineDepotZone is not {} zone || !DepotZoneUnloaded(world,zone) ||
           world.Settings.Server is not null || world.Players.Seats.Count!=1 ||
           !string.Equals(world.Start.SaveFolder,order.SaveFolder,
               OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal))
            return;
        // A known changed owner, building or zone is disqualifying even if a cached machine remains.
        if(world.Buildings.Find(destination) is {} site && (!site.Complete || !site.TownBuilt || site.Owner!=approach.Faction || site.Zone!=zone))
        {
            offline.Invalidate(world.Tick);
            return;
        }
        var stable=new LastingId(order.StableCarrier);
        int budget=offline.Quote(world.Tick,0);
        if(budget<=0)
        {
            if(offlineSupplierClaim || route.HasRoute(world)){route.Release(world);offlineSupplierClaim=false;}
            return;
        }
        if(!world.Characters.TryResolveNext(carrier,out int slot) || !world.Characters.IsAlive(carrier) ||
           world.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Inventory:{} bag} buyer ||
           buyer.LastingId!=stable || buyer.Faction!=approach.Faction ||
           !route.CanAuthorizeLoadedCarrier(world,carrier,stable))return;
        long before=NativeFreightRoute.Units(bag,order.Item);
        int acceptedExisting=(int)Math.Min(budget,before);
        if(acceptedExisting>0)
        {
            DeliveryNote(world,destination,route.Loaded(world,carrier,stable,order.Item,depotLoaded:false));
            if(!route.HasAssignedDestination(world) || !offline.TryConsume(world.Tick,0,acceptedExisting))return;
            offlineSupplierClaim=false;
            replenishing=true;inTransit=acceptedExisting;carrierInTransit=stable;
            log($"Procurement dispatched {acceptedExisting} existing physical units on offline authorization; new debit=0; tick {world.Tick}.");
            return;
        }
        string shop=order.ShopBuilding;
        long cap=order.UnitPrice;
        if(order.SupplierRadius is float radius)
        {
            if(LocalSupplierSelection.Find(world,carrier,order.Item,budget,radius,cap) is not {} offer)return;
            shop=offer.Building;budget=Math.Min(budget,offer.Units);cap=offer.UnitPrice;
        }
        // Separate, narrow purchase path: ordinary checkout charges real stock into the native carrier.
        // Never reinterpret the observation as inventory or credit it to the remote warehouse.
        var result=LocalProcurement.Buy(world,carrier,shop,order.Item,budget,cap,order.CounterRange,
            out int purchased,out _,budget,null,priceIsCeiling:order.SupplierRadius is null);
        if(result==LocalPurchaseResult.OutOfRange && route.ClaimLoadedCarrierForPurchase(world,carrier,stable))
        {
            if(!offlineSupplierClaim)log($"Procurement acquired unpaid supplier lease; tick {world.Tick}.");
            offlineSupplierClaim=true;
            LocalProcurementDelivery.WalkToShop(world,carrier,shop,dedicatedFreight:true);
        }
        if(result!=LocalPurchaseResult.Delivered || purchased<=0)
        {
            if(result!=lastResult)log($"Procurement offline checkout deferred: {result}; tick {world.Tick}.");
            lastResult=result;
            return;
        }
        offlineSupplierClaim=false;
        bool exact=offline.TryConsume(world.Tick,before,purchased);
        if(!exact)offline.Invalidate(world.Tick);
        // Payment already occurred: retain the shipment even if its authorization must be quarantined.
        replenishing=true;inTransit=purchased;carrierInTransit=stable;
        DeliveryNote(world,destination,route.Loaded(world,carrier,stable,order.Item,depotLoaded:false));
        log($"Procurement purchased {purchased} physical units for verified unloaded depot {destination}; bounded authorization spent={exact}; tick {world.Tick}.");
    }

    private void DeliveryNote(World world, string site, string? reason)
    {
        if (reason != lastDeliveryWait && reason is not null)
            log($"Procurement delivery waiting: {reason}; site {site}; tick {world.Tick}.");
        lastDeliveryWait = reason;
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, System.Text.Encoding.UTF8, leaveOpen: true);
        writer.Write(completed);
        writer.Write(inTransit);
        if (Recurring)
        {
            writer.Write(carrierInTransit.Value);
            writer.Write(replenishing ? (byte)1 : (byte)0);
            return;
        }
        if (!carrierInTransit.IsNone)
            writer.Write(carrierInTransit.Value);
    }

    public void Read(Stream stream)
    {
        int state = stream.ReadByte();
        Span<byte> count = stackalloc byte[sizeof(int)];
        int length = stream.ReadAtLeast(count, count.Length, throwOnEndOfStream: false);
        inTransit = length == count.Length ? BinaryPrimitives.ReadInt32LittleEndian(count) : 0;
        Span<byte> identity = stackalloc byte[sizeof(ulong)];
        int identityLength = stream.ReadAtLeast(identity, identity.Length, throwOnEndOfStream: false);
        carrierInTransit = identityLength == identity.Length
            ? new LastingId(BinaryPrimitives.ReadUInt64LittleEndian(identity)) : default;
        int refillState = Recurring ? stream.ReadByte() : 0;
        if ((Recurring && (identityLength != identity.Length || refillState is < 0 or > 1 ||
            (inTransit > 0) != !carrierInTransit.IsNone ||
            (inTransit > 0 && (refillState != 1 || carrierInTransit.Value != order.StableCarrier)) || stream.ReadByte() != -1)) ||
            state is < 0 or > 1 || (length != 0 && length != count.Length) ||
            (identityLength != 0 && identityLength != identity.Length) ||
            inTransit < 0 || inTransit > order.Units || (state == 1 && inTransit != 0) ||
            (inTransit > 0 && (carrierInTransit.IsNone || order.DestinationSite is null || order.UnloadRange is null ||
                (order.StableCarrier != 0 && carrierInTransit.Value != order.StableCarrier))) ||
            (!Recurring && ((identityLength != 0 && inTransit == 0) || stream.ReadByte() != -1)))
        {
            completed = true;
            replenishing = false;
            inTransit = 0;
            carrierInTransit = default;
            log("Procurement order disabled: invalid saved delivery state.");
            return;
        }
        completed = state == 1;
        replenishing = refillState == 1;
    }

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(completed ? 1 : 0);
        hasher.Add(inTransit);
        hasher.Add(carrierInTransit.Value);
        if (Recurring) hasher.Add(replenishing ? 1 : 0);
    }
}








