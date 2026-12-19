using System;
using System.Collections.Generic;

namespace LivingEconomyBridge.Market;

public sealed record Category(string Name, decimal OwnStep, decimal OwnDailyRecovery, decimal CategoryDailyRecovery,
    int PreferredLimit, int OutsideLimit, decimal LimitDailyRecovery, bool Shared, int WorldThreshold, int WorldDailyDecrease);

public sealed record Policy(decimal OutsidePriceCeiling, decimal MinimumPriceFraction, long MinimumCats,
    decimal CategoryStepDivisor, decimal FullShare, decimal MinimumShareMultiplier, decimal UnlistedMultiplier,
    decimal OutsideRecoveryMultiplier, decimal WorldInitialLoss, decimal WorldLossPerPercent, decimal WorldMaximumLoss,
    decimal WorldExitRatio);

public sealed record CatalogItem(string Id, string Category, decimal ReferenceValue, bool TradeItem);
public enum Direction { PlayerSells, PlayerBuys }
public readonly record struct Shop(string Building, string Owner, int Faction);
public readonly record struct Assortment(decimal CategoryShare, bool Listed);
public readonly record struct Listing(Shop? Shop, CatalogItem? Item, Assortment? Assortment, Direction Direction,
    int Units, long NativeTotal, decimal BaseUnit, long BuyerBudget, int Day, bool NativeAllows);
public readonly record struct ItemState(int Day, decimal Used, decimal Loss, decimal DailyLimit, decimal FullLimit);
public readonly record struct CategoryState(int Day, decimal Loss);
public readonly record struct WorldState(int Day, int Units, bool Active);
public readonly record struct Sample(ItemState Item, CategoryState Category, WorldState World);
public enum Decision { Model, NativeBuy, NativeRefusal, MissingIdentity, Unclassified, UnknownAssortment, InvalidInput, NoCapacity }
public readonly record struct Offer(Decision Decision, long NativeTotal, long ModelTotal, int AllowedUnits,
    int RemainingAfter, decimal OwnLoss, decimal CategoryLoss, decimal WorldLoss, Sample After,
    string? ItemKey, string? CategoryKey);

/// Pure calculator. The returned After state is hypothetical and never written by the adapter.
public static class DemandModel
{
    const int StackCap = 10_000;
    const int CountCap = 1_000_000_000;

    public static Offer Quote(Listing q, Category? category, Policy policy, Sample sample)
    {
        Offer Native(Decision reason, int allowed = 0) => new(reason, q.NativeTotal, q.NativeTotal, allowed, 0,
            0, 0, 0, sample, null, null);
        if (!q.NativeAllows) return Native(Decision.NativeRefusal);
        if (q.Units is < 1 or > StackCap || q.NativeTotal <= 0 || q.BaseUnit <= 0
            || q.BaseUnit > long.MaxValue || q.Day < 0 || q.BuyerBudget < 0)
            return Native(Decision.InvalidInput);
        if (q.Direction is not Direction.PlayerSells) return Native(Decision.NativeBuy, q.Units);
        if (q.Shop is not { } shop || string.IsNullOrWhiteSpace(shop.Building)
            || string.IsNullOrWhiteSpace(shop.Owner) || shop.Faction < 0)
            return Native(Decision.MissingIdentity, q.Units);
        if (category is null || q.Item is not { TradeItem: true } item || item.Category != category.Name)
            return Native(Decision.Unclassified, q.Units);
        if (q.Assortment is not { CategoryShare: >= 0 and <= 1 } assortment
            || (assortment.Listed && assortment.CategoryShare == 0))
            return Native(Decision.UnknownAssortment, q.Units);
        if (policy.FullShare is <= 0 or > 1 || policy.CategoryStepDivisor < 1 || policy.MinimumCats < 0
            || !Fraction(policy.MinimumShareMultiplier) || !Fraction(policy.MinimumPriceFraction)
            || !Fraction(policy.UnlistedMultiplier) || !Fraction(policy.OutsidePriceCeiling)
            || !Fraction(policy.OutsideRecoveryMultiplier) || !Fraction(policy.WorldExitRatio)
            || !Fraction(policy.WorldInitialLoss) || !Fraction(policy.WorldMaximumLoss)
            || !Fraction(policy.WorldLossPerPercent) || category.WorldThreshold < 1 || category.WorldDailyDecrease < 0
            || category.PreferredLimit is < 0 or > CountCap || category.OutsideLimit is < 0 or > CountCap
            || !Fraction(category.OwnStep) || !Fraction(category.OwnDailyRecovery)
            || !Fraction(category.CategoryDailyRecovery) || !Fraction(category.LimitDailyRecovery))
            return Native(Decision.InvalidInput);
        if (sample.Item.Day < 0 || sample.Category.Day < 0 || sample.World.Day < 0
            || sample.Item.Day > q.Day || sample.Category.Day > q.Day || sample.World.Day > q.Day
            || sample.Item.Used < 0 || sample.Item.Loss is < 0 or > 1 || sample.Category.Loss is < 0 or > 1
            || sample.Item.DailyLimit is < 0 or > CountCap || sample.Item.FullLimit is < 0 or > CountCap || sample.World.Units is < 0 or > CountCap)
            return Native(Decision.InvalidInput);

        var c = category;
        bool outside = assortment.CategoryShare == 0;
        decimal full = outside ? c.OutsideLimit : c.PreferredLimit
            * Math.Clamp(assortment.CategoryShare / policy.FullShare, policy.MinimumShareMultiplier, 1)
            * (!assortment.Listed && !c.Shared ? policy.UnlistedMultiplier : 1);
        // Hypotheses: floor capacity only for whole units; recover by a fraction of full capacity
        // per day, not the current integer remainder. Old profile, not new profile, governs elapsed days.
        decimal dailyLimit = full * c.LimitDailyRecovery * (outside ? policy.OutsideRecoveryMultiplier : 1);
        decimal used = Math.Max(0, sample.Item.Used - (q.Day - sample.Item.Day) * sample.Item.DailyLimit);
        decimal own = Decay(sample.Item.Loss, c.OwnDailyRecovery, q.Day - sample.Item.Day);
        decimal group = Decay(sample.Category.Loss, c.CategoryDailyRecovery, q.Day - sample.Category.Day);
        int world = (int)Math.Max(0, sample.World.Units - (long)(q.Day - sample.World.Day) * c.WorldDailyDecrease);
        bool active = world > c.WorldThreshold || (sample.World.Active && world > c.WorldThreshold * policy.WorldExitRatio);
        long total = 0;
        int n = 0;

        // NativeTotal is already a stack amount. Divide once for the candidate per-unit price.
        decimal nativeUnit = (decimal)q.NativeTotal / q.Units;
        int capacity = Math.Min(q.Units, (int)Math.Max(0, decimal.Floor(full - used)));
        decimal startOwn = own, startGroup = group, startWorld = WorldLoss(c, policy, world, active);
        for (; n < capacity; n++)
        {
            decimal loss = Math.Min(1, own + group + WorldLoss(c, policy, world, active));
            decimal floor = Math.Min(nativeUnit, Math.Max(policy.MinimumCats, nativeUnit * policy.MinimumPriceFraction));
            decimal cap = outside ? nativeUnit * policy.OutsidePriceCeiling : nativeUnit;
            // Do not allow the price floor to override a stricter ceiling.
            long price = (long)Math.Min(long.MaxValue, Math.Min(decimal.Floor(cap),
                decimal.Round(Math.Max(floor, nativeUnit * (1 - loss)), 0, MidpointRounding.AwayFromZero)));
            // A zero hypothetical price is refusal guidance, not an instruction to transfer goods for free.
            if (price <= 0 || q.BuyerBudget - total < price) break;
            total += price;
            own = Math.Min(1, own + c.OwnStep);
            group = Math.Min(1, group + q.BaseUnit / policy.CategoryStepDivisor / 100);
            if (world < CountCap) world++;
            active |= world > c.WorldThreshold;
        }
        var after = new Sample(new(q.Day, used + n, own, dailyLimit, full), new(q.Day, group), new(q.Day, world, active));
        return new(n == 0 ? Decision.NoCapacity : Decision.Model, q.NativeTotal, total, n,
            (int)Math.Max(0, decimal.Floor(full - used - n)), startOwn, startGroup, startWorld, after,
            c.Shared ? "category:" + c.Name : "item:" + item.Id, c.Name);
    }

    // Hypotheses, not identified original implementation: additive losses, proportional recovery,
    // minimum oversupply loss remains until the lower hysteresis boundary.
    internal static Sample RecordDelivered(Offer inspected, Listing listing, Category rule, Policy policy, int units)
    {
        if (inspected.Decision is not (Decision.Model or Decision.NoCapacity) || units < 0 || units > StackCap)
            throw new ArgumentOutOfRangeException(nameof(units));
        var s = inspected.After; // Call with zero buyer budget to get projected pre-trade state.
        int world = Math.Min(CountCap, s.World.Units + units);
        return new(s.Item with { Used = Math.Min(CountCap, s.Item.Used + units), Loss = Math.Min(1, s.Item.Loss + units * rule.OwnStep) },
            s.Category with { Loss = Math.Min(1, s.Category.Loss + units * listing.BaseUnit / policy.CategoryStepDivisor / 100) },
            s.World with { Units = world, Active = s.World.Active || world > rule.WorldThreshold });
    }

    static decimal WorldLoss(Category c, Policy p, int sold, bool active) => active
        ? Math.Min(p.WorldMaximumLoss, p.WorldInitialLoss
            + Math.Max(0, ((decimal)sold - c.WorldThreshold) * 100 / c.WorldThreshold) * p.WorldLossPerPercent)
        : 0;

    static bool Fraction(decimal value) => value is >= 0 and <= 1;

    static decimal Decay(decimal loss, decimal rate, int days)
    {
        if (loss == 0 || rate == 0 || days == 0) return loss;
        // Decimal exponentiation by squaring gives deterministic non-mutating catch-up.
        decimal factor = 1 - rate;
        while (days != 0 && loss != 0)
        {
            if ((days & 1) != 0) loss *= factor;
            factor *= factor;
            days >>= 1;
        }
        return loss;
    }
}
