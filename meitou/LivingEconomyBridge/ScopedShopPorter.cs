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
    ulong Porter, int Capacity, int RefillAt, int Batch, float AccessRange);

internal sealed class ShopPorterStatus
{
    internal volatile string Text = "Porter is waiting for the configured QA scene.";
}

internal sealed class ScopedShopPorter(ShopPorterSettings settings, ShopPorterLedger ledger, ShopPorterStatus status, Action<string> log)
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
                !float.IsFinite(set.AccessRange) || set.AccessRange is <= 0 or > 200)
                throw new InvalidDataException("Expected one explicit QA save, two storage sites and one vanilla item.");

            var status = new ShopPorterStatus();
            string key = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(set)).AsSpan(0, 16));
            context.AddConsoleCommand("leb-porter", "leb-porter",
                "Show the physical counter and warehouse for the QA porter.", _ => status.Text);
            context.AddSystem("shop-porter-" + key, _ => new ScopedShopPorter(set,
                new ShopPorterLedger(set.Item, set.Porter, set.Capacity, set.RefillAt), status, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            context.Log($"QA shop porter ignored: {ex.Message}");
        }
    }

    public void Ready(World world, bool fromSave)
    {
        enabled = fromSave && world.Start.SaveFolder is { } folder &&
            string.Equals(Path.TrimEndingDirectorySeparator(folder),
                Path.TrimEndingDirectorySeparator(settings.SaveFolder), StringComparison.OrdinalIgnoreCase);
        if (corrupt) { status.Text = "QA porter disabled: malformed saved shipment state."; return; }
        status.Text = enabled ? "QA porter armed; waiting for the designated worker and storage." : "Porter disabled in this save.";
    }

    public void SlowWorld(World world)
    {
        if (!enabled || corrupt || world.Tick % 300 != 0)
            return;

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

        if (ledger.RefillInTransit == 0 && ledger.DesiredRefill(shelf, store) <= 0)
        {
            var v = ledger.View(shelf, store);
            Publish($"Counter {v.AtCounter}; warehouse {v.AtWarehouse}; in transit 0.");
            return;
        }

        var target = ledger.RefillInTransit > 0 ? counter : warehouse;
        if (Vector3.Distance(characters.Next[slot].Position, target.Position) > settings.AccessRange)
        {
            if (porter.AmIdle && porter.OrderQueue.Count == 0)
            {
                var move = TaskStart.Walk(world, slot, target.Position, porter.RunSpeed, TaskType.MoveOnFreeWill, TaskSource.Npc);
                Publish($"Porter travel {move}; destination {target.Site}; carrying {ledger.RefillInTransit}.");
            }
            else
                Publish($"Porter busy or walking; destination {target.Site}; carrying {ledger.RefillInTransit}.");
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

    // This first adapter only moves stock for display: there are no buyer reservations through the UI yet.
    // The full order ledger is tested separately and intentionally is not registered as a trade-window handler.
    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(corrupt ? -1 : ledger.RefillInTransit);
    }

    public void Read(Stream stream)
    {
        using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
        try
        {
            int inTransit = reader.ReadInt32();
            corrupt = reader.BaseStream.ReadByte() != -1 || !ledger.Restore(new ShelfPorterState(0, [], inTransit));
        }
        catch (EndOfStreamException)
        {
            corrupt = true;
        }

        if (corrupt)
            status.Text = "QA porter disabled: malformed saved shipment state.";
    }

    public void Hash(ref StateHasher hasher)
    {
        hasher.Add(ledger.RefillInTransit);
        hasher.Add(corrupt ? 1 : 0);
    }
}
