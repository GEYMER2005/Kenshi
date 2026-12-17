using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

internal enum ProcurementPriority
{
    Food,
    Medicine,
    Production,
    Operations,
    Expansion,
}

internal sealed record ProcurementNeed(string Item, int Units, ProcurementPriority Priority);
internal sealed record ProcurementOffer(string Lot, string Item, int Units, long UnitCost, bool CanTrade);
internal sealed record ProcurementScenario(long Budget, ProcurementNeed[] Needs, ProcurementOffer[] Offers);
internal sealed record ProcurementLine(string Lot, string Item, int Units, long UnitCost);
internal sealed record ProcurementPlan(long RemainingBudget, ProcurementLine[] Purchases, ProcurementNeed[] Unmet);

internal static class TownProcurement
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        RespectRequiredConstructorParameters = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter<ProcurementPriority>(allowIntegerValues: false) },
    };

    internal static void Register(ModContext context)
    {
        string path = Path.Combine(context.Folder, "procurement-preview.json");
        context.AddConsoleCommand("leb-procurement", "leb-procurement",
            "Preview town purchases from explicit needs, available lots and a budget.", _ => Preview(path));
    }

    private static string Preview(string path)
    {
        if (!File.Exists(path))
            return "No procurement-preview.json in the Bridge folder.";
        try
        {
            if (new FileInfo(path).Length > 65536)
                throw new InvalidDataException("Preview file exceeds 64 KiB.");
            var scenario = JsonSerializer.Deserialize<ProcurementScenario>(File.ReadAllText(path), JsonOptions)
                ?? throw new InvalidDataException("Expected a procurement scenario.");
            return JsonSerializer.Serialize(Plan(scenario), JsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            return $"Procurement preview unavailable: {ex.Message}";
        }
    }

    private static ProcurementPlan Plan(ProcurementScenario scenario)
    {
        if (scenario.Budget < 0 || scenario.Needs is null || scenario.Offers is null ||
            scenario.Needs.Any(need => need is null || string.IsNullOrWhiteSpace(need.Item) || need.Units <= 0 ||
                !Enum.IsDefined(need.Priority)) ||
            scenario.Offers.Any(offer => offer is null || string.IsNullOrWhiteSpace(offer.Lot) ||
                string.IsNullOrWhiteSpace(offer.Item) || offer.Units <= 0 || offer.UnitCost <= 0) ||
            scenario.Offers.Select(offer => offer.Lot).Distinct(StringComparer.Ordinal).Count() != scenario.Offers.Length)
            throw new InvalidDataException("Expected a nonnegative budget, positive needs and positive unique stock lots.");

        var offersByItem = scenario.Offers.Where(offer => offer.CanTrade && VanillaPriceScope.Contains(offer.Item))
            .OrderBy(offer => offer.UnitCost).ThenBy(offer => offer.Lot, StringComparer.Ordinal)
            .ToLookup(offer => offer.Item, StringComparer.Ordinal);
        var stock = scenario.Offers.ToDictionary(offer => offer.Lot, offer => offer.Units, StringComparer.Ordinal);
        var purchases = new List<ProcurementLine>();
        var unmet = new List<ProcurementNeed>();
        long balance = scenario.Budget;
        foreach (var need in scenario.Needs.OrderBy(need => need.Priority))
        {
            int remaining = need.Units;
            foreach (var offer in offersByItem[need.Item])
            {
                int units = (int)Math.Min(Math.Min(remaining, stock[offer.Lot]), balance / offer.UnitCost);
                if (units == 0)
                    continue;

                purchases.Add(new ProcurementLine(offer.Lot, offer.Item, units, offer.UnitCost));
                stock[offer.Lot] -= units;
                remaining -= units;
                balance -= units * offer.UnitCost;
                if (remaining == 0)
                    break;
            }
            if (remaining > 0)
                unmet.Add(need with { Units = remaining });
        }
        return new ProcurementPlan(balance, purchases.ToArray(), unmet.ToArray());
    }
}
