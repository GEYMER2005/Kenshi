using System;
using System.Linq;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Economy;
using System.Text.Json.Serialization;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

internal sealed record InputCost(string Item, int Target, long? NominalPrice = null)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(Item) && Item.Length <= 256 && Target > 0 && (NominalPrice is null or > 0);
}

internal sealed record ProducerPressure(string Site, string? Input = null, int Target = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InputCost[]? Inputs = null)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(Site) && Site.Length <= 256 &&
        (Inputs is null
            ? !string.IsNullOrWhiteSpace(Input) && Input.Length <= 256 && Target > 0
            : Input is null && Target == 0 && Inputs.Length is >= 1 and <= 16 &&
                Inputs.All(cost => cost is { IsValid: true }) &&
                Inputs.Select(cost => cost.Item).Distinct(StringComparer.Ordinal).Count() == Inputs.Length);

    internal ProducerPressure? ResolveNominalPrices(GameDatabase database)
    {
        if (Inputs is null || Inputs.All(cost => cost.NominalPrice.HasValue))
            return this;

        var constants = PriceConstants.FromDatabase(database);
        var resolved = new InputCost[Inputs.Length];
        for (int i = 0; i < Inputs.Length; i++)
        {
            var cost = Inputs[i];
            if (cost.NominalPrice is null)
            {
                if (database.Find(cost.Item) is not { Type: FcsRecordType.Item } record)
                    return null;

                int nominal = ItemValue.Of(database, record, 0, true, constants);
                if (nominal <= 0)
                    return null;
                cost = cost with { NominalPrice = nominal };
            }
            resolved[i] = cost;
        }

        return this with { Inputs = resolved };
    }

    internal decimal Factor(World world, int faction, string product)
    {
        if (faction < 0 || world.Buildings.Find(Site) is not { Complete: true } building ||
            building.Owner != faction || world.Machines.Find(Site) is not { Output: { } output } machine ||
            output.Recipe.Item != product)
            return 1m;

        return Inputs is null ? SingleInput(machine) : RecipeCost(machine, Inputs);
    }

    private decimal SingleInput(Machine machine)
    {
        long stock = 0;
        bool found = false;
        foreach (var slot in machine.Inputs)
        {
            if (!slot.Takes(Input!) || slot.Rate <= 0)
                continue;
            found = true;
            stock += slot.Count;
        }
        return found ? Math.Max(1m, StockPricing.Factor(Target, stock)) : 1m;
    }

    private static decimal RecipeCost(Machine machine, InputCost[] inputs)
    {
        foreach (var slot in machine.Inputs)
            if (!slot.Idle && slot.Rate > 0 && !inputs.Any(cost => slot.Takes(cost.Item)))
                return 1m;

        decimal nominal = 0;
        decimal current = 0;
        foreach (var cost in inputs)
        {
            decimal rate = 0;
            long stock = 0;
            foreach (var slot in machine.Inputs)
            {
                if (!slot.Takes(cost.Item) || slot.Rate <= 0)
                    continue;
                if (!float.IsFinite(slot.Rate) || slot.Rate > 1000000f)
                    return 1m;
                rate += (decimal)slot.Rate;
                stock += slot.Count;
            }
            if (rate == 0)
                return 1m;

            decimal weight = rate * cost.NominalPrice.GetValueOrDefault();
            nominal += weight;
            current += weight * StockPricing.Factor(cost.Target, stock);
        }
        return nominal > 0 ? Math.Clamp(current / nominal, 1m, 5m) : 1m;
    }
}
