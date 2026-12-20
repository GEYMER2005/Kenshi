using System;
using System.IO;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai; using Meitou.Simulation.Movement; using Meitou.Simulation.Locks; using Meitou.Simulation.Player;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;
using Meitou.Simulation.Factions;

namespace LivingEconomyBridge.Meitou;

internal sealed record ShopPorterSettings(string SaveFolder, string CounterSite, string WarehouseSite, string Item,
    ulong Porter, int Capacity, int RefillAt, int Batch, float AccessRange, ulong Seller = 0, long UnitPrice = 0, string? PickupSite = null, int WarehouseReserve = 0, string? NativeShopBuilding = null, string? NativeShopTemplate = null, int? NativeShopFaction = null, bool ClaimNativePorter = false);

internal sealed class ShopPorterStatus
{
    internal volatile PorterOffer? Offer;
    internal volatile string Text = "Porter is waiting for the configured QA scene.";
}

internal sealed partial class ScopedShopPorter(ShopPorterSettings settings, ShopPorterLedger ledger, ShopPorterStatus status, Action<string> log, string controlOwner = "living-economy-bridge")
    : ITickSystem, IWorldReady, IModSaveData, IStateHashed
{
    private bool enabled;
    private bool corrupt;
    private SharedWarehouseReservations? attachedWarehouse;
    private string? last;

    private static readonly ConditionalWeakTable<World, Dictionary<(string Site, string Item), SharedWarehouseReservations>> pools = new();

    internal static void Register(ModContext context)
    {
        string one = Path.Combine(context.Folder, "qa-shop-porter.json");
        string many = Path.Combine(context.Folder, "qa-shop-porters.json");
        bool multiple = File.Exists(many);
        if (!multiple && !File.Exists(one))
            return;

        try
        {
            if (multiple && File.Exists(one))
                throw new InvalidDataException("Use only one QA porter config, not both.");
            string path = multiple ? many : one;
            if (new FileInfo(path).Length > (multiple ? 65536 : 4096))
                throw new InvalidDataException("Porter config is too large.");
            var json = new JsonSerializerOptions { RespectRequiredConstructorParameters = true };
            var raw = File.ReadAllText(path);
            ShopPorterSettings?[]? configs = multiple ? JsonSerializer.Deserialize<ShopPorterSettings?[]>(raw, json)
                : [JsonSerializer.Deserialize<ShopPorterSettings>(raw, json)];
            if (configs is null || configs.Length is < 1 or > 16 || configs.Any(x => !Valid(x)))
                throw new InvalidDataException("Expected 1-16 explicit QA shops with distinct storage and configured staff.");
            var rules = configs.Cast<ShopPorterSettings>().ToArray();
            if (!ValidTopology(rules))
                throw new InvalidDataException("Shops may share a warehouse, not staff, counters or pickup boxes; shared SKU reserves must agree.");
            if (rules.Any(set => set.NativeShopBuilding is not null)) throw new InvalidDataException("This QA candidate accepts two real storage machines only; native storefront integration is disabled.");
            for (int i = 0; i < rules.Length; i++)
                RegisterShop(context, rules[i], i, multiple);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or NotSupportedException)
        {
            context.Log($"QA shop porter ignored: {ex.Message}");
        }
    }

    internal static bool ValidTopology(ShopPorterSettings[] rules)
    {
        static bool Unique<T>(IEnumerable<T> values) => values.Distinct().Count() == values.Count();
        return rules.Length is >= 1 and <= 16 &&
            rules.Select(o => Path.TrimEndingDirectorySeparator(o.SaveFolder)).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 &&
            Unique(rules.Select(r => r.Porter).Concat(rules.Where(r => r.Seller != 0).Select(r => r.Seller))) &&
            Unique(rules.Where(r => r.NativeShopBuilding is not null).Select(r => r.NativeShopBuilding)) &&
            Unique(rules.Select(r => r.CounterSite).Concat(rules.Select(r => r.PickupSite).OfType<string>())
                .Concat(rules.Select(r => r.WarehouseSite).Distinct(StringComparer.Ordinal))) &&
            rules.GroupBy(r => (r.WarehouseSite, r.Item)).All(group => group.Select(r => r.WarehouseReserve).Distinct().Count() == 1);
    }

    internal static bool Valid(ShopPorterSettings? s) => s is not null && !string.IsNullOrWhiteSpace(s.SaveFolder) &&
        Path.IsPathFullyQualified(s.SaveFolder) &&
        Path.GetFileName(Path.TrimEndingDirectorySeparator(s.SaveFolder)).StartsWith("Bridge-QA-", StringComparison.Ordinal) &&
        !string.IsNullOrWhiteSpace(s.CounterSite) && !string.IsNullOrWhiteSpace(s.WarehouseSite) && s.Porter != 0 &&
        !string.IsNullOrWhiteSpace(s.Item) && VanillaPriceScope.Contains(s.Item) &&
        s.Capacity is > 0 and <= 1000 && s.RefillAt >= 0 && s.RefillAt < s.Capacity &&
        s.Batch > 0 && s.Batch <= s.Capacity &&
        (s.Seller == 0 ? s.UnitPrice == 0 : s.Seller != s.Porter && s.UnitPrice is > 0 and <= 100000) &&
        (s.PickupSite is null || s.Seller != 0 && !string.IsNullOrWhiteSpace(s.PickupSite)) &&
        (s.NativeShopBuilding is null && s.NativeShopTemplate is null && s.NativeShopFaction is null ||
            s.Seller != 0 && !string.IsNullOrWhiteSpace(s.NativeShopBuilding) &&
            !string.IsNullOrWhiteSpace(s.NativeShopTemplate) && s.NativeShopFaction is >= 0) &&
        s.WarehouseReserve is >= 0 and <= 10000 && float.IsFinite(s.AccessRange) && s.AccessRange is > 0 and <= 200;

    private static void RegisterShop(ModContext context, ShopPorterSettings set, int index, bool multiple)
    {
        var status = new ShopPorterStatus();
        var keyData = set.WarehouseReserve == 0 && set.Seller == 0 ? JsonSerializer.SerializeToUtf8Bytes(new { set.SaveFolder, set.CounterSite,
            set.WarehouseSite, set.Item, set.Porter, set.Capacity, set.RefillAt, set.Batch, set.AccessRange })
            : set.WarehouseReserve == 0 && set.PickupSite is null ? JsonSerializer.SerializeToUtf8Bytes(new { set.SaveFolder, set.CounterSite,
                set.WarehouseSite, set.Item, set.Porter, set.Capacity, set.RefillAt, set.Batch, set.AccessRange,
                set.Seller, set.UnitPrice }) : JsonSerializer.SerializeToUtf8Bytes(new { set.SaveFolder, set.CounterSite,
                set.WarehouseSite, set.Item, set.Porter, set.Capacity, set.RefillAt, set.Batch, set.AccessRange,
                set.Seller, set.UnitPrice, set.PickupSite, set.WarehouseReserve });
        string key = Convert.ToHexString(SHA256.HashData(keyData).AsSpan(0, 16));
        string command = index == 0 ? "leb-porter" : $"leb-porter-{index + 1}";
        context.AddConsoleCommand(command, command,
            "Show the physical counter and warehouse for the QA porter.", _ => status.Text);
        if (set.Seller != 0)
            ScopedShopPorterUi.Register(context, set, status, multiple ? key : "order", multiple ? index + 1 : null);
        context.AddSystem("shop-porter-" + key, _ => new ScopedShopPorter(set,
            new ShopPorterLedger(set.Item, set.Porter, set.Capacity, set.RefillAt, set.WarehouseReserve), status, context.Log, context.Id), SystemAnchor.End);
    }

    public void Ready(World world, bool fromSave)
    {
        status.Offer = null;
        enabled = fromSave && world.Start.SaveFolder is { } folder &&
            string.Equals(Path.TrimEndingDirectorySeparator(folder),
                Path.TrimEndingDirectorySeparator(settings.SaveFolder), StringComparison.OrdinalIgnoreCase);
        if (enabled)
        {
            var byWarehouse = pools.GetValue(world, _ => new());
            var key = (settings.WarehouseSite, settings.Item);
            if (!byWarehouse.TryGetValue(key, out var shared))
                byWarehouse.Add(key, shared = new SharedWarehouseReservations(settings.WarehouseReserve));
            attachedWarehouse = shared;
            shared.Attach(ledger, canVerify: !corrupt);
        }
        if (corrupt) { status.Text = "QA porter disabled: malformed saved shipment state."; return; }
        status.Text = enabled ? "QA porter armed; waiting for the designated worker and storage." : "Porter disabled in this save.";
    }

    public void SlowWorld(World world)
    {
        if (!enabled || corrupt || world.Tick % 300 != 0 || (Orders && !LocalOnly(world)))
            return;

        if (Orders)
        {
            status.Offer = Seller(world) is { } seller && Stock(world, seller.Id, out var cs, out var ws)
                ? new PorterOffer(ledger.View(cs, ws), revision, orderNote, PickupOffers(world)) : null;
        }
        var carrier = world.LastingIds.Find(new LastingId(settings.Porter));
        var characters = world.Characters;
        if (carrier.IsNone || !characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } porter)
        {
            Publish("Porter unavailable, unloaded or in combat.");
            return;
        }

        if (OwnedStorage(world, settings.CounterSite, porter.Faction, settings.Item) is not { Storage: { } shelf } counter ||
            OwnedStorage(world, settings.WarehouseSite, porter.Faction, settings.Item) is not { Storage: { } store } warehouse ||
            ReferenceEquals(shelf, store) || ReferenceEquals(shelf, cargo) || ReferenceEquals(store, cargo))
        {
            Publish("The counter and warehouse must be separate, completed storage owned by the porter's faction.");
            return;
        }

        if (settings.ClaimNativePorter && !ClaimPorter(world, porter, carrier))
        {
            Publish("The configured porter is not an available dedicated native platoon.");
            return;
        }

        var shipments=ledger.Save();
        bool inFlight=shipments.RefillInTransit>0 || shipments.Active.Any(o=>o.InTransit>0);
        bool hasPhysicalUnits=cargo.Items.Any(i=>i.Record==settings.Item && i.Quantity>0) ||
             cargo.Backpack?.Contents?.Items.Any(i=>i.Record==settings.Item && i.Quantity>0)==true;
        // The configured, loaded worker was resolved above. Never infer loss from an unloaded
        // character or from a worn container whose contents cannot be inspected.
        if(inFlight && cargo.Backpack is not {Contents:null} && !hasPhysicalUnits &&
           ledger.ReportCargoLost(settings.Porter))
        {
            revision++;
            status.Offer=null;
            Publish("Observed empty cargo on the designated live porter; delivery canceled without payment.");
            return;
        }

        if (Orders && ledger.RefillInTransit == 0 && ProcessOrder(world, slot, cargo, warehouse))
            return;

        if (ledger.RefillInTransit == 0 && ledger.DesiredRefill(shelf, store) <= 0)
        {
            var v = ledger.View(shelf, store);
            Publish($"Counter {v.AtCounter}; warehouse {v.AtWarehouse}; in transit 0.");
            return;
        }

        var target = ledger.RefillInTransit > 0 ? counter : warehouse;
        if (Vector3.Distance(characters.Next[slot].Position, target.Position) > settings.AccessRange)
        {
            Walk(world, slot, target.Position);
            Publish($"Porter travel requested; destination {target.Site}; carrying {ledger.RefillInTransit}.");
            return;
        }

        if (ledger.RefillInTransit > 0)
        {
            int put = ledger.DeliverRefill(settings.Porter, cargo, shelf);
            if (put > 0)
                log($"QA porter stocked {put} {settings.Item} from cargo; remaining in transit {ledger.RefillInTransit}.");
        }
        else
        {
            int taken = ledger.CollectRefill(settings.Porter, shelf, store, cargo, settings.Batch);
            if (taken > 0)
                log($"QA porter collected {taken} {settings.Item} from the warehouse.");
        }

        var view = ledger.View(shelf, store);
        Publish($"Counter {view.AtCounter}; warehouse {view.AtWarehouse}; in transit {ledger.RefillInTransit}.");
    }


    private static void Walk(World world, int slot, Vector3 target)
    {
        if(world.SystemOf<MovementSystem>() is not {} movement ||
           world.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Fleeing:false,InSomething:HeldState.None} porter ||
           porter.Medical is {Incapacitated:true} || !porter.Carrying.IsNone || !porter.CarriedBy.IsNone ||
           porter.OrderQueue.Count!=0)return;
        var order=new OrderEntry(TaskType.MoveCusOrdered,movement){Point=target,TaskPoint=target};
        if(PlayerOrders.CanRun(world,slot,order).CanRun)PlayerOrders.Give(world,slot,order,queued:true,show:false);
    }


    private void Publish(string text)
    {
        status.Text = text;
        if (last == text)
            return;
        last = text;
        log("QA porter: " + text);
    }

    private bool ClaimPorter(World world, CharacterCold cold, CharacterId id)
    {
        if (!LocalOnly(world) || world.Squads.Find(cold.SquadId) is not {} squad || squad.Leader != id ||
            world.Platoons.Find(squad.PlatoonId) is not { ModSpawned: true, State: PlatoonState.Loaded, Pinned: false } platoon)
            return false;
        if (platoon.HoldOwner == controlOwner) return true;
        if (platoon.HoldOwner is not null) return false;
        return PopulationSystem.HoldPlatoon(world,platoon.Id,controlOwner,true);
    }

    private static Machine? OwnedStorage(World world,string site,int owner,string item)
    {
        if(world.Buildings.Find(site) is not {Complete:true} building || building.Owner!=owner) return null;
        var active=world.Machines.Find(site) ?? world.SystemOf<ProductionSystem>()?.Ensure(world,building);
        return active is {Storage:not null} && active.Data.IsStorage && active.Data.Accepts(item,FcsRecordType.Item) ? active : null;
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        var state = ledger.Save();
        writer.Write(corrupt ? -1 : state.RefillInTransit);
        if (!Orders || corrupt)
            return;
        writer.Write(state.LastOrder);
        writer.Write(state.Active.Length);
        foreach (var o in state.Active)
        {
            writer.Write(o.Id); writer.Write(o.Customer); writer.Write(o.UnitPrice);
            writer.Write(o.AtCounter); writer.Write(o.AtWarehouse); writer.Write(o.InTransit);
            if (settings.PickupSite is not null)
            {
                writer.Write(o.AtPickup); writer.Write(o.PickupDeadline); writer.Write(o.Returning ? (byte)1 : (byte)0);
            }
        }
    }

    public void Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        try
        {
            int inTransit = reader.ReadInt32();
            long lastOrder = Orders ? reader.ReadInt64() : 0;
            int n = Orders ? reader.ReadInt32() : 0;
            if (n is < 0 or > 4096)
                throw new InvalidDataException("Invalid order count.");
            var rows = new ShelfOrderView[n];
            for (int i = 0; i < n; i++)
                rows[i] = new(reader.ReadInt64(), reader.ReadUInt64(), reader.ReadInt64(), reader.ReadInt32(),
                    reader.ReadInt32(), reader.ReadInt32(), settings.PickupSite is null ? 0 : reader.ReadInt32(),
                    settings.PickupSite is null ? 0 : reader.ReadInt64(), settings.PickupSite is not null && ReadReturning(reader));
            corrupt = reader.BaseStream.ReadByte() != -1 || !ledger.Restore(new ShelfPorterState(lastOrder, rows, inTransit));
            revision = lastOrder;
        }
        catch (Exception ex) when (ex is EndOfStreamException or InvalidDataException)
        {
            corrupt = true;
        }

        attachedWarehouse?.Attach(ledger, canVerify: !corrupt);
        if (corrupt)
            status.Text = "QA porter disabled: malformed saved shipment state.";
    }

    private static bool ReadReturning(BinaryReader reader) => reader.ReadByte() switch
    {
        0 => false,
        1 => true,
        _ => throw new InvalidDataException("Invalid pickup return flag.")
    };

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(ledger.RefillInTransit);
        hasher.Add(corrupt ? 1 : 0);
        if (!Orders)
            return;
        var state = ledger.Save();
        hasher.Add((ulong)state.LastOrder);
        hasher.Add(state.Active.Length);
        foreach (var o in state.Active)
        {
            hasher.Add((ulong)o.Id); hasher.Add(o.Customer); hasher.Add((ulong)o.UnitPrice);
            hasher.Add(o.AtCounter); hasher.Add(o.AtWarehouse); hasher.Add(o.InTransit);
            if (settings.PickupSite is not null)
            {
                hasher.Add(o.AtPickup); hasher.Add((ulong)o.PickupDeadline); hasher.Add(o.Returning ? 1 : 0);
            }
        }
    }
}

