using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

internal sealed record ShopPorterSettings(string SaveFolder, string CounterSite, string WarehouseSite, string Item,
    ulong Porter, int Capacity, int RefillAt, int Batch, float AccessRange, ulong Seller = 0, long UnitPrice = 0, string? PickupSite = null, int WarehouseReserve = 0, string? NativeShopBuilding = null, string? NativeShopTemplate = null, int? NativeShopFaction = null);

internal sealed class ShopPorterStatus
{
    internal volatile PorterOffer? Offer;
    internal volatile string Text = "Porter is waiting for the configured QA scene.";
}

internal sealed partial class ScopedShopPorter(ShopPorterSettings settings, ShopPorterLedger ledger, ShopPorterStatus status, Action<string> log)
    : ITickSystem, IWorldReady, IModSaveData, IStateHashed
{
    private bool enabled;
    private bool corrupt;
    private string? last;

    internal static void Register(ModContext context)
    {
        string path = Path.Combine(context.Folder, "qa-shop-porter.json");
        if (!File.Exists(path))
            return;

        try
        {
            if (new FileInfo(path).Length > 4096)
                throw new InvalidDataException("Config is larger than 4 KiB.");

            var set = JsonSerializer.Deserialize<ShopPorterSettings>(File.ReadAllText(path),
                new JsonSerializerOptions { RespectRequiredConstructorParameters = true });
            if (set is null || string.IsNullOrWhiteSpace(set.SaveFolder) ||
                !Path.IsPathFullyQualified(set.SaveFolder) ||
                !Path.GetFileName(Path.TrimEndingDirectorySeparator(set.SaveFolder)).StartsWith("Bridge-QA-", StringComparison.Ordinal) ||
                string.IsNullOrWhiteSpace(set.CounterSite) || string.IsNullOrWhiteSpace(set.WarehouseSite) ||
                set.CounterSite == set.WarehouseSite || set.Porter == 0 ||
                string.IsNullOrWhiteSpace(set.Item) || !VanillaPriceScope.Contains(set.Item) ||
                set.Capacity is <= 0 or > 1000 || set.RefillAt < 0 || set.RefillAt >= set.Capacity ||
                set.Batch <= 0 || set.Batch > set.Capacity ||
                (set.Seller == 0 ? set.UnitPrice != 0 : set.Seller == set.Porter || set.UnitPrice is <= 0 or > 100000) ||
                (set.PickupSite is { } pickup && (set.Seller == 0 || string.IsNullOrWhiteSpace(pickup) ||
                    pickup == set.CounterSite || pickup == set.WarehouseSite)) ||
                set.WarehouseReserve is < 0 or > 10000 ||
                !float.IsFinite(set.AccessRange) || set.AccessRange is <= 0 or > 200)
                throw new InvalidDataException("Expected one explicit QA save, two storage sites and one vanilla item.");

            bool native = set.NativeShopBuilding is not null || set.NativeShopTemplate is not null || set.NativeShopFaction is not null;
            if (native && (set.Seller == 0 || string.IsNullOrWhiteSpace(set.NativeShopBuilding) ||
                string.IsNullOrWhiteSpace(set.NativeShopTemplate) || set.NativeShopFaction is null or < 0))
                throw new InvalidDataException("A native restock guard needs an explicit shop building, template and faction.");
            if (native)
                ScopedNativeRestock.Register(context, new NativeShopScope(set.SaveFolder,
                    set.NativeShopBuilding!, set.NativeShopTemplate!, set.NativeShopFaction!.Value));

            var status = new ShopPorterStatus();
            var keyData = set.WarehouseReserve == 0 && set.Seller == 0 ? JsonSerializer.SerializeToUtf8Bytes(new { set.SaveFolder, set.CounterSite,
                set.WarehouseSite, set.Item, set.Porter, set.Capacity, set.RefillAt, set.Batch, set.AccessRange })
                : set.WarehouseReserve == 0 && set.PickupSite is null ? JsonSerializer.SerializeToUtf8Bytes(new { set.SaveFolder, set.CounterSite,
                    set.WarehouseSite, set.Item, set.Porter, set.Capacity, set.RefillAt, set.Batch, set.AccessRange,
                    set.Seller, set.UnitPrice }) : JsonSerializer.SerializeToUtf8Bytes(new { set.SaveFolder, set.CounterSite,
                    set.WarehouseSite, set.Item, set.Porter, set.Capacity, set.RefillAt, set.Batch, set.AccessRange,
                    set.Seller, set.UnitPrice, set.PickupSite, set.WarehouseReserve });
            string key = Convert.ToHexString(SHA256.HashData(keyData).AsSpan(0, 16));
            context.AddConsoleCommand("leb-porter", "leb-porter",
                "Show the physical counter and warehouse for the QA porter.", _ => status.Text);
            if (set.Seller != 0)
                ScopedShopPorterUi.Register(context, set, status);
            context.AddSystem("shop-porter-" + key, _ => new ScopedShopPorter(set,
                new ShopPorterLedger(set.Item, set.Porter, set.Capacity, set.RefillAt, set.WarehouseReserve), status, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or NotSupportedException)
        {
            context.Log($"QA shop porter ignored: {ex.Message}");
        }
    }

    public void Ready(World world, bool fromSave)
    {
        status.Offer = null;
        enabled = fromSave && world.Start.SaveFolder is { } folder &&
            string.Equals(Path.TrimEndingDirectorySeparator(folder),
                Path.TrimEndingDirectorySeparator(settings.SaveFolder), StringComparison.OrdinalIgnoreCase);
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
        if (world.Characters.Cold(slot) is { AmIdle: true } porter && porter.OrderQueue.Count == 0)
            TaskStart.Walk(world, slot, target, porter.RunSpeed, TaskType.MoveOnFreeWill, TaskSource.Npc);
    }

    private void Publish(string text)
    {
        status.Text = text;
        if (last == text)
            return;
        last = text;
        log("QA porter: " + text);
    }

    private static Machine? OwnedStorage(World world, string site, int owner, string item) =>
        world.Buildings.Find(site) is { Complete: true } building && building.Owner == owner &&
        world.Machines.Find(site) is { Storage: not null } active && active.Data.Accepts(item, FcsRecordType.Item)
            ? active : null;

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