using System;
using System.Linq;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

public sealed class BridgeMod : IMod
{
    public void Initialize(ModContext context)
    {
        context.AddConsoleCommand(
            "leb-quote",
            "leb-quote [item name or record ID]",
            "Read the price and quantity of one item in the open shop.",
            command =>
            {
                string quote = ReadQuote(command);
                context.Log(quote);
                return quote;
            });
        context.Log("READY 0.1.0-alpha.2; shop quote available; economy changes disabled");
    }

    private static string ReadQuote(ConsoleCommandContext command)
    {
        var trade = command.Snapshot.Trade;
        if (trade is null)
            return "Open a trader's shop first.";

        string query = string.Join(" ", command.Arguments);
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
        string price = lowest == highest ? $"{lowest}" : $"{lowest}-{highest}";

        return $"{trade.TraderName}: {item.Name} [{item.Record}]; stock {units}; buy {price} cats/unit";
    }
}
