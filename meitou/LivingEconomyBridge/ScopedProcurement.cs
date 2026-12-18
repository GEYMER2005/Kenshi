using System;
using System.Buffers.Binary;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal sealed record ScopedProcurementOrder(string SaveFolder, int CarrierSlot, int CarrierGeneration,
    string ShopBuilding, string Item, int Units, long UnitPrice,
    float CounterRange, int? TargetCargoUnits = null, string? DestinationSite = null, float? UnloadRange = null, int? ReorderAt = null, ulong StableCarrier = 0)
{
    internal static void Register(ModContext context)
    {
        string path = Path.Combine(context.Folder, "procurement-order.json");
        if (!File.Exists(path))
            return;

        try
        {
            if (new FileInfo(path).Length > 4096)
                throw new InvalidDataException("Order file exceeds 4 KiB.");
            var order = JsonSerializer.Deserialize<ScopedProcurementOrder>(File.ReadAllText(path),
                new JsonSerializerOptions { RespectRequiredConstructorParameters = true });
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
                !float.IsFinite(order.CounterRange) || order.CounterRange <= 0)
                throw new InvalidDataException("Expected a complete order for one Bridge QA save.");

            var hash = SHA256.HashData(order.ReorderAt is null && order.StableCarrier == 0
                ? JsonSerializer.SerializeToUtf8Bytes(new { order.SaveFolder, order.CarrierSlot, order.CarrierGeneration,
                    order.ShopBuilding, order.Item, order.Units, order.UnitPrice, order.CounterRange,
                    order.TargetCargoUnits, order.DestinationSite, order.UnloadRange })
                : JsonSerializer.SerializeToUtf8Bytes(order));
            context.AddSystem("procurement-order-" + Convert.ToHexString(hash.AsSpan(0, 16)),
                _ => new ScopedProcurement(order, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            context.Log($"Procurement order ignored: {ex.Message}");
        }
    }
}

internal sealed class ScopedProcurement(ScopedProcurementOrder order, Action<string> log)
    : ITickSystem, IWorldReady, IModSaveData, IStateHashed
{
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
        enabled = fromSave && CanResumeIn(world.Start.SaveFolder) && (!Recurring || world.Settings.Server is null);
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
        if (!enabled || completed || world.Tick % 300 != 0)
            return;

        var carrier = order.StableCarrier == 0
            ? new CharacterId(order.CarrierSlot, order.CarrierGeneration)
            : world.LastingIds.Find(new LastingId(order.StableCarrier));
        if (inTransit > 0 && order.DestinationSite is { } site && order.UnloadRange is float range)
        {
            if (carrierInTransit.IsNone || world.LastingIds.Find(carrierInTransit) is not { IsNone: false } restoredCarrier)
                return;
            int arrived = LocalProcurementDelivery.Advance(world, restoredCarrier, site, order.Item, inTransit, range, out var reason);
            if (reason != lastDeliveryWait && reason is not null)
                log($"Procurement delivery waiting: {reason}; site {site}; tick {world.Tick}.");
            lastDeliveryWait = reason;
            if (arrived > 0)
            {
                inTransit -= arrived;
                completed = inTransit == 0 && !Recurring;
                if (inTransit == 0)
                    carrierInTransit = default;
                log($"Procurement unloaded at {site}: {arrived} {order.Item}; remaining {inTransit}; tick {world.Tick}.");
            }
            return;
        }
        if (Recurring)
        {
            if (order.DestinationSite is not { } destination || order.TargetCargoUnits is not int target ||
                !LocalProcurementDelivery.Coverage(world, carrier, destination, order.Item, target, out int covered))
                return;
            replenishing = ProcurementRestockPolicy.Active(replenishing, covered, order.ReorderAt!.Value, target);
            if (!replenishing)
                return;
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

        var result = LocalProcurement.Buy(world, carrier, order.ShopBuilding, order.Item, order.Units,
            order.UnitPrice, order.CounterRange, out _, out int deliveryUnits, order.TargetCargoUnits, order.DestinationSite, priceIsCeiling: Recurring);
        if (deliveryUnits > 0)
        {
            inTransit = deliveryUnits;
            carrierInTransit = persistentCarrier;
        }
        if (Recurring && result == LocalPurchaseResult.OutOfRange)
            LocalProcurementDelivery.WalkToShop(world, carrier, order.ShopBuilding);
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
            (inTransit > 0 && (carrierInTransit.IsNone || order.DestinationSite is null || order.UnloadRange is null)) ||
            (!Recurring && identityLength != 0 && inTransit == 0))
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
