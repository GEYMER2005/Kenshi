using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using EngineShop = Meitou.Simulation.Trading.Shop;

namespace LivingEconomyBridge.Market;

public readonly record struct StockEvidence(long? PhysicalUnits, long? WindowCopyUnits,
    int BoxesExpected, int BoxesResolved, string Reason);

/// Records physical and projected stock independently. Unknown is never represented as a physical zero.
public static class PhysicalStockEvidence
{
    public static StockEvidence Read(EngineShop shop, string record, Func<string, Inventory?> resolve)
    {
        if (shop.Building is null)
            return new(Count(shop.Stock, record), null, 0, 0, "squad-stock");
        long window = Count(shop.Stock, record);
        if (shop.Containers.Count == 0) return new(null, window, 0, 0, "no-container-definition");
        if (shop.Containers.Count > 1_024) return new(null, window, shop.Containers.Count, 0, "too-many-containers");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var grids = new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
        long total = 0;
        foreach (var id in shop.Containers)
        {
            if (string.IsNullOrWhiteSpace(id) || !ids.Add(id))
                return new(null, window, shop.Containers.Count, grids.Count, "duplicate-or-missing-container-id");
            if (resolve(id) is not { } stock)
                return new(null, window, shop.Containers.Count, grids.Count, "missing-container");
            if (ReferenceEquals(stock, shop.Stock) || !grids.Add(stock))
                return new(null, window, shop.Containers.Count, grids.Count, "aliased-container");
            total = checked(total + Count(stock, record));
        }
        return new(total, window, shop.Containers.Count, grids.Count, "building-containers");
    }

    static long Count(Inventory grid, string record) =>
        grid.Items.Where(x => x.Record == record).Sum(x => (long)x.Quantity);
}

internal sealed class PhysicalStockProbe(string building, string record, Action<string> log) : ITickSystem
{
    string? last;
    internal static void TryRegister(ModContext context, string inputFolder)
    {
        string path = Path.Combine(inputFolder, "stock-probe.txt");
        if (!File.Exists(path)) return;
        try
        {
            if (new FileInfo(path).Length > 1024) throw new InvalidDataException("file too long");
            string[] lines = File.ReadAllLines(path);
            if (lines.Length != 2 || lines.Any(x => x.Length is 0 or > 200 || x.Any(char.IsControl) || x.Trim() != x))
                throw new InvalidDataException("expected exact building and record ID on two lines");
            context.AddSystem("physical-stock-probe", _ => new PhysicalStockProbe(lines[0], lines[1], context.Log),
                SystemAnchor.End);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            context.LogError("STOCK_PROBE disabled: " + e.GetType().Name);
        }
    }

    public void SlowWorld(World world)
    {
        var matches = world.Squads.All.Where(s => s.Shop?.Building == building).Take(2).ToArray();
        string result;
        if (matches.Length != 1 || matches[0].Shop is not { } shop)
            result = matches.Length == 0 ? "shop=unloaded-or-not-found" : "shop=ambiguous";
        else
        {
            var s = matches[0];
            var evidence = PhysicalStockEvidence.Read(shop, record, id => world.Fixtures.Find(id)?.Contents);
            string Value(long? units) => units?.ToString(CultureInfo.InvariantCulture) ?? "unknown";
            result = FormattableString.Invariant(
                $"squad={s.Id} faction={s.Faction} boxes={evidence.BoxesResolved}/{evidence.BoxesExpected} physical={Value(evidence.PhysicalUnits)} windowCopy={Value(evidence.WindowCopyUnits)} fills={shop.Fills} nextRestock={shop.NextRestockTick} purse={s.Money} reason={evidence.Reason}");
        }
        if (last == result) return;
        last = result;
        log(FormattableString.Invariant($"STOCK_PROBE tick={world.Tick} building={building} record={record} {result}"));
    }
}
