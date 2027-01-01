using System;
using System.Linq;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

// Safe initial release: no active simulation mutations or QA source files.
public sealed class ReleaseMod : IMod
{
    public void Initialize(ModContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
#if LEB_WAREHOUSE
#if LEB_ORDER_RECEIPT_AUDIT
        if(!WarehouseOrderReceiptAudit052.Register(ctx))WarehousePreview052.Register(ctx);
#else
        WarehousePreview052.Register(ctx);
#endif
#endif
#if LEB_AUTONOMY
        NativeProductionAssignment.Register(ctx);
        NativeCivicProduction052.Register(ctx);
#if LEB_PRODUCER_PORTER_DISCOVERY
        NativeProducerPorterDiscovery052.Register(ctx);
#if LEB_PRODUCER_PORTER_VOLUNTARY
        NativeVoluntaryPorter052.Register(ctx);
#endif
#endif
        Freight052.Register(ctx);
        new CityPricesMod().Initialize(ctx);
#endif
        ctx.AddConsoleCommand("leb-quote", "leb-quote [имя товара или ID]", "Прочитать остаток и текущую цену в открытой лавке.",
            command => WriteQuote(ctx, command));
#if LEB_MACHINE
        ProductionAudit.RegisterReadOnly(ctx);
#endif
#if LEB_SUPPLY
        SupplyPreview.Register(ctx);
        CargoSnapshot.Register(ctx);
#endif
#if LEB_HAUL
        NativeHaulOrder.Register(ctx);
#if LEB_AUTONOMY
        ctx.Log("LEB052: experimental autonomy; exact configuration gates remain required for autonomous behavior");
#else
        ctx.Log("LEB052: inspection and manual native operate orders; no autonomous price or stock changes");
#endif
#else
        ctx.Log("LEB052: inspection only; no prices, inventory, jobs or save data modified");
#endif
    }

    private static string WriteQuote(ModContext ctx, ConsoleCommandContext cmd)
    {
        if (cmd.Snapshot.Trade is not { } trade)
            return "Сначала открой окно торговли.";
        var query = string.Join(" ", cmd.Arguments);
        var item = query.Length == 0 ? trade.Stock.FirstOrDefault()
            : trade.Stock.FirstOrDefault(x => string.Equals(x.Record, query, StringComparison.OrdinalIgnoreCase))
            ?? trade.Stock.FirstOrDefault(x => string.Equals(x.Name, query, StringComparison.OrdinalIgnoreCase));
        if (item is null) return "Такого товара на прилавке нет.";
        var rows = trade.Stock.Where(x => x.Record == item.Record).ToArray();
        long units = rows.Sum(x => (long)x.Quantity);
        long low = rows.Min(x => x.UnitPrice), high = rows.Max(x => x.UnitPrice);
        var price = low == high ? $"{low}" : $"{low}–{high}";
        var answer = $"{trade.TraderName}: {item.Name} [{item.Record}]; на прилавке: {units}; цена: {price} катов/шт.";
        ctx.Log(answer);
        return answer;
    }
}