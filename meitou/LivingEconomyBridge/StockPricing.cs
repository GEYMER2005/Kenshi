using System;

namespace LivingEconomyBridge.Meitou;

internal static class StockPricing
{
    internal static decimal Factor(long initial, long current)
    {
        decimal target = Math.Max(10L, initial);
        return Math.Clamp(1m + 0.50m * ((decimal)initial - current) / target, 0.70m, 1.50m);
    }

    internal static long Apply(long price, decimal factor)
    {
        if (price <= 0 || factor == 1m)
            return price;

        decimal adjusted = decimal.Round(price * factor, 0, MidpointRounding.AwayFromZero);
        return (long)Math.Clamp(adjusted, 1m, long.MaxValue);
    }
}
