using System;
using System.Globalization;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

public sealed class BridgeMod : IMod
{
    public void Initialize(ModContext context)
    {
        context.AddConsoleCommand(
            "leb-quote",
            "leb-quote [item name or record ID]",
            "Read the price and quantity of one item in the open shop.",
            command => WriteQuote(context, command, false));
        context.AddConsoleCommand(
            "leb-preview",
            "leb-preview <initial stock> [item name or record ID]",
            "Preview the Bridge stock adjustment without changing the quote.",
            command => WriteQuote(context, command, true));
        ProductionAudit.Register(context);
        SupplyPreview.Register(context);
        NativeHaulOrder.Register(context);
        AutoHaulRule.Register(context);
        CargoSnapshot.Register(context);
        TownProcurement.Register(context);
        ScopedProcurementOrder.Register(context);
        ScopedShopPorter.Register(context);
        var rules = ShopPriceRule.Read(context);
        foreach (var (name, rule) in rules)
            context.AddSystem(name, build =>
            {
                var producers = rule.ConfiguredProducers()
                    .Select(entry =>
                    {
                        var resolved = entry.ResolveNominalPrices(build.Data.Db);
                        if (resolved is null)
                            context.Log($"Producer {entry.Site} ignored: a configured input has no positive base value.");
                        return resolved;
                    })
                    .OfType<ProducerPressure>().ToArray();
                return new ShopPriceFilter(rule, producers, context.Log);
            }, SystemAnchor.End);
        var shops = rules.Select(entry => (entry.Rule.ShopSquad, entry.Rule.ShopBuilding)).Distinct().ToArray();
        for (int i = 0; i < shops.Length; i++)
        {
            var (squad, building) = shops[i];
            context.AddSystem($"restock-audit-{i}", _ => new ShopRestockAudit(squad, building, context.Log), SystemAnchor.End);
        }
        context.Log($"READY 0.1.3-alpha.28; scoped shop price rules: {rules.Count}; native restock audit available");
    }

    private static string WriteQuote(ModContext context, ConsoleCommandContext command, bool preview)
    {
        long initial = 0;
        if (preview && (command.Arguments.Count == 0 ||
            !long.TryParse(command.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out initial)))
            return "Usage: leb-preview <nonnegative initial stock> [item name or record ID]";

        var trade = command.Snapshot.Trade;
        if (trade is null)
            return "Open a trader's shop first.";

        string query = string.Join(" ", command.Arguments.Skip(preview ? 1 : 0));
        var stock = trade.Stock;
        var item = query.Length == 0
            ? stock.FirstOrDefault()
            : stock.FirstOrDefault(row => string.Equals(row.Record, query, StringComparison.OrdinalIgnoreCase))
                ?? stock.FirstOrDefault(row => string.Equals(row.Name, query, StringComparison.OrdinalIgnoreCase));
        if (item is null)
            return "No matching item in this shop.";

        var sameItem = stock.Where(row => string.Equals(row.Record, item.Record, StringComparison.Ordinal)).ToArray();
        long units = sameItem.Sum(row => (long)row.Quantity);
        long lowest = sameItem.Min(row => row.UnitPrice);
        long highest = sameItem.Max(row => row.UnitPrice);
        string quote = $"{trade.TraderName}: {item.Name} [{item.Record}]; stock {units}; buy {PriceRange(lowest, highest)} cats/unit";
        if (preview)
        {
            decimal factor = StockPricing.Factor(initial, units);
            long projectedLow = StockPricing.Apply(lowest, factor);
            long projectedHigh = StockPricing.Apply(highest, factor);
            quote += $"; initial stock {initial}; factor {factor.ToString("0.####", CultureInfo.InvariantCulture)}; preview {PriceRange(projectedLow, projectedHigh)} cats/unit";
        }

        int squad = command.Snapshot.Characters.FirstOrDefault(character => character.Id == trade.Trader)?.SquadId ?? -1;
        quote += $"; shop squad {squad}; customer {trade.Customer}";
        if (trade.RestockHours is float hours)
            quote += $"; native restock ETA {hours.ToString("0.#", CultureInfo.InvariantCulture)} game hours";
        context.Log(quote);
        return quote;
    }

    private static string PriceRange(long lowest, long highest) =>
        lowest == highest ? $"{lowest}" : $"{lowest}-{highest}";
}
