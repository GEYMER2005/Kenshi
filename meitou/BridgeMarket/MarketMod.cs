using System;
using System.Globalization;
using System.IO;
using System.Linq;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;

/// The first build is observation-only. No pricing, world, save or UI replacement hooks.
public sealed class MarketMod : IMod
{
    const string ModelUsage = "tsd-model <item ID> <units> <native stack total> <original unit value> <category share 0..1> <listed true|false> <budget>";

    public void Initialize(ModContext context)
    {
        string input = Path.Combine(context.Folder, "local-input");
        MarketRules? loaded = null;
        try
        {
            if (Directory.Exists(input))
                loaded = MarketRules.Read(input);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or FormatException or ArgumentException or Microsoft.VisualBasic.FileIO.MalformedLineException)
        {
            context.LogError("INIT observation retained; market input rejected: " + e.GetType().Name);
        }
        var rules = loaded;
        context.AddConsoleCommand("tsd-quote", "tsd-quote [record ID or name]", "Read the native shop quote.",
            cmd => WriteQuote(cmd, false));
        context.AddConsoleCommand("tsd-preview", "tsd-preview <initial stock> [record ID or name]", "Legacy stock pricing scenario.",
            cmd => WriteQuote(cmd, true));
        context.AddConsoleCommand("tsd-model", ModelUsage, "Hypothetical first sale only; no effects on the world.",
            cmd => { string report = Model(cmd, rules); context.Log("MODEL " + report); return report; });
        if (File.Exists(Path.Combine(input, "observe-trades")))
            context.AddSystem("observe-trades", _ => new MarketObserver(context.Log, rules), SystemAnchor.End);
        PhysicalStockProbe.TryRegister(context, input);
        ScopedNativeRestock.TryRegister(context, context.Folder);
        DepotScope.TryRegister(context);
        context.Log(FormattableString.Invariant($"REGISTERED mode=observe-only model={rules is not null} items={rules?.TradeCount ?? 0} game=0.36.0"));
    }

    static string Model(ConsoleCommandContext command, MarketRules? rules)
    {
        var a = command.Arguments;
        if (rules is null) return "No validated local-input tables; native prices unchanged.";
        if (a.Count != 7 || !int.TryParse(a[1], NumberStyles.None, CultureInfo.InvariantCulture, out int units) ||
            !long.TryParse(a[2], NumberStyles.None, CultureInfo.InvariantCulture, out long total) ||
            !decimal.TryParse(a[3], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal original) ||
            !decimal.TryParse(a[4], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal share) ||
            !bool.TryParse(a[5], out bool listed) ||
            !long.TryParse(a[6], NumberStyles.None, CultureInfo.InvariantCulture, out long budget)) return ModelUsage;
        var (item, source) = rules.Classify(a[0], null);
        var q = new Listing(new("hypothetical", "hypothetical", 0), item, new(share, listed), Direction.PlayerSells,
            units, total, original, budget, 0, true);
        var offer = DemandModel.Quote(q, item is null ? null : rules.FindCategory(item.Category), rules.Policy, default);
        return FormattableString.Invariant($"hypothetical only; record={a[0]} source={source} rule={offer.Decision} nativeStack={offer.NativeTotal} candidate={offer.ModelTotal} units={offer.AllowedUnits}/{units} remaining={offer.RemainingAfter} initialLoss={offer.OwnLoss}/{offer.CategoryLoss}/{offer.WorldLoss} nextLoss={offer.After.Item.Loss}/{offer.After.Category.Loss} worldUnits={offer.After.World.Units} changeApplied=false");
    }

    static string WriteQuote(ConsoleCommandContext command, bool preview)
    {
        long initial = 0;
        if (preview && (command.Arguments.Count == 0 ||
            !long.TryParse(command.Arguments[0], NumberStyles.None, CultureInfo.InvariantCulture, out initial)))
            return "Usage: tsd-preview <initial stock> [record ID or name]";
        if (command.Snapshot.Trade is not { } trade) return "Open a trader's shop first.";
        string query = string.Join(" ", command.Arguments.Skip(preview ? 1 : 0));
        var match = trade.Stock.FirstOrDefault(x => query.Length == 0 ||
            string.Equals(x.Record, query, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(x.Name, query, StringComparison.OrdinalIgnoreCase));
        if (match is null) return "No matching item in this shop.";
        var rows = trade.Stock.Where(x => x.Record == match.Record).ToArray();
        long count = rows.Sum(x => (long)x.Quantity);
        long low = rows.Min(x => x.UnitPrice), high = rows.Max(x => x.UnitPrice);
        if (!preview)
            return $"{trade.TraderName}: {match.Name} [{match.Record}]; visible stock={count}; native buying quote={low}–{high}";
        decimal factor = StockPricing.Factor(initial, count);
        return FormattableString.Invariant(
            $"legacy scenario only, not a forecast or physical stock: factor={factor:0.####}; unit={StockPricing.Apply(low, factor)}–{StockPricing.Apply(high, factor)}");
    }
}

internal sealed class MarketObserver(Action<string> log, MarketRules? rules) : ITradeObserver
{
    public void Traded(World world, in TradeSale sale)
    {
        if (!sale.Delivered || sale.Units <= 0) return;
        var source = rules?.Classify(sale.Record, null).Source ?? "no-tables";
        var kind = sale.Buyback ? "Buyback/" + sale.Kind : sale.Kind.ToString();
        // Tick is trace context only. No durable transaction ID is implied or synthesized.
        log(FormattableString.Invariant(
            $"OBSERVED kind={kind} tick={sale.Tick} day={Math.Floor(world.GameHours / 24d)} record={sale.Record} source={source} units={sale.Units} paid={sale.Price} buyerSquad={sale.Buyer.Squad} sellerSquad={sale.Seller.Squad} site={sale.Site} demandRecorded=false"));
    }
}
