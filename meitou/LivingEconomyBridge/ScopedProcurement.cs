using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal sealed record ScopedProcurementOrder(string SaveFolder, int CarrierSlot, int CarrierGeneration,
    string ShopBuilding, string Item, int Units, long UnitPrice,
    float CounterRange, int? TargetCargoUnits = null, string? DestinationSite = null)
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
                !float.IsFinite(order.CounterRange) || order.CounterRange <= 0)
                throw new InvalidDataException("Expected a complete order for one Bridge QA save.");

            var hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(order));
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
    private LocalPurchaseResult? lastResult;

    public void Ready(World world, bool fromSave)
    {
        enabled = fromSave && string.Equals(world.Start.SaveFolder, order.SaveFolder, StringComparison.OrdinalIgnoreCase);
        if (enabled)
            log(completed ? "Procurement order already completed." : "Procurement order armed for this QA save.");
    }

    public void SlowWorld(World world)
    {
        if (!enabled || completed || world.Tick % 300 != 0)
            return;

        var carrier = new CharacterId(order.CarrierSlot, order.CarrierGeneration);
        var result = LocalProcurement.Buy(world, carrier, order.ShopBuilding, order.Item, order.Units,
            order.UnitPrice, order.CounterRange, order.TargetCargoUnits, order.DestinationSite);
        completed = result is LocalPurchaseResult.Delivered or LocalPurchaseResult.TargetStockMet;
        if (result == LocalPurchaseResult.Delivered)
            log($"Procurement delivered to carrier {carrier}: {order.Item} at {order.UnitPrice} cats each; tick {world.Tick}.");
        else if (result == LocalPurchaseResult.TargetStockMet)
            log($"Procurement skipped: the target stock of {order.Item} is already covered; carrier {carrier}; tick {world.Tick}.");
        else if (result != lastResult)
            log($"Procurement waiting: {result}; tick {world.Tick}.");
        lastResult = result;
    }

    public void Write(Stream stream) => stream.WriteByte(completed ? (byte)1 : (byte)0);
    public void Read(Stream stream) => completed = stream.ReadByte() == 1;
    public void Hash(ref StateHasher hasher) => hasher.Add(completed ? 1 : 0);
}
