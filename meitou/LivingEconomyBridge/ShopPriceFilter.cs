using System;
using System.IO;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

internal sealed record ShopPriceRule(int ShopSquad, string Customer, string Record, long InitialStock)
{
    internal static ShopPriceRule? Read(ModContext context)
    {
        string path = Path.Combine(context.Folder, "shop-price-rule.json");
        if (!File.Exists(path))
            return null;

        try
        {
            var rule = JsonSerializer.Deserialize<ShopPriceRule>(File.ReadAllText(path), new JsonSerializerOptions { RespectRequiredConstructorParameters = true });
            if (rule is not null && rule.ShopSquad >= 0 && !string.IsNullOrWhiteSpace(rule.Customer) &&
                !string.IsNullOrWhiteSpace(rule.Record) && rule.InitialStock >= 0)
                return rule;

            context.Log("Shop price rule ignored: invalid scope or stock.");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            context.Log($"Shop price rule ignored: {ex.Message}");
        }

        return null;
    }
}

internal sealed class ShopPriceFilter(ShopPriceRule rule) : ITradePriceFilter
{
    public long Price(World world, in TradeDeal deal, long price)
    {
        if (deal.Sell || deal.ShopSquad != rule.ShopSquad || deal.Record != rule.Record ||
            deal.Customer.ToString() != rule.Customer || price <= 0 ||
            world.Squads.Find(deal.ShopSquad)?.Shop is not { Building: not null } shop)
            return price;

        // For a building shop, Stock is the grid the trade window prices and trades on.
        long current = 0;
        foreach (var item in shop.Stock.Items)
            if (item.Record == rule.Record)
                current += item.Quantity;

        return StockPricing.Apply(price, StockPricing.Factor(rule.InitialStock, current));
    }
}
