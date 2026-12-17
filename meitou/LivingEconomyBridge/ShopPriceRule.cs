using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

internal sealed record ShopPriceRule(int ShopSquad, string Customer, string Record, long? InitialStock = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProducerPressure? Producer = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ProducerPressure[]? Producers = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ShopBuilding = null)
{
    private const int MaxRules = 16;
    private static readonly JsonSerializerOptions Options = new() { RespectRequiredConstructorParameters = true };

    internal static IReadOnlyList<(string Name, ShopPriceRule Rule)> Read(ModContext context)
    {
        string single = Path.Combine(context.Folder, "shop-price-rule.json");
        string multiple = Path.Combine(context.Folder, "shop-price-rules.json");
        bool hasSingle = File.Exists(single);
        bool hasMultiple = File.Exists(multiple);
        if (!hasSingle && !hasMultiple)
            return [];
        if (hasSingle && hasMultiple)
        {
            context.Log("Shop price rules ignored: keep only one rule file.");
            return [];
        }

        try
        {
            string path = hasSingle ? single : multiple;
            if (new FileInfo(path).Length > 65536)
                throw new InvalidDataException("Rule file exceeds 64 KiB.");

            string json = File.ReadAllText(path);
            ShopPriceRule?[] rules = hasSingle
                ? [JsonSerializer.Deserialize<ShopPriceRule>(json, Options)]
                : JsonSerializer.Deserialize<ShopPriceRule?[]>(json, Options)
                    ?? throw new InvalidDataException("Expected an array of rules.");
            if (rules.Length > MaxRules)
                throw new InvalidDataException($"At most {MaxRules} rules are allowed.");

            if (rules.Any(rule => rule?.ShopBuilding is not null) && rules.Any(rule => rule?.ShopBuilding is null))
                throw new InvalidDataException("Do not mix building and squad rules in one file.");

            var registrations = new List<(string Name, ShopPriceRule Rule)>(rules.Length);
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var rule in rules)
            {
                if (rule is null || (rule.ShopBuilding is null ? rule.ShopSquad < 0 : rule.ShopSquad != -1 || !ValidKey(rule.ShopBuilding)) || !ValidKey(rule.Customer) || !ValidKey(rule.Record) || rule.InitialStock < 0 || !rule.ValidProducers())
                    throw new InvalidDataException("Invalid shop squad, customer, item or initial stock.");

                if (!VanillaPriceScope.Contains(rule.Record))
                {
                    context.Log($"Shop price rule ignored for {rule.Record}: item is outside the vanilla price scope.");
                    continue;
                }

                // A stable save slot per scope, independent of rule order or the configured initial stock.
                string name = hasSingle ? "shop-price" : rule.SaveName();
                if (!names.Add(name))
                    throw new InvalidDataException("A shop, customer and item may appear only once.");
                var normalized = rule.Producers is null
                    ? rule
                    : rule with { Producers = rule.Producers.OrderBy(producer => producer.Site, StringComparer.Ordinal).ToArray() };
                registrations.Add((name, normalized));
            }
            return registrations.OrderBy(registration => registration.Name, StringComparer.Ordinal).ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            context.Log($"Shop price rules ignored: {ex.Message}");
            return [];
        }
    }

    internal ProducerPressure[] ConfiguredProducers() =>
        Producers ?? (Producer is null ? [] : [Producer]);

    private bool ValidProducers() => Producers is null
        ? Producer is null or { IsValid: true }
        : Producer is null && Producers.Length is >= 1 and <= 8 &&
          Producers.All(producer => producer is { IsValid: true }) &&
          Producers.Select(producer => producer.Site).Distinct(StringComparer.Ordinal).Count() == Producers.Length;

    private static bool ValidKey(string key) => !string.IsNullOrWhiteSpace(key) && key.Length <= 256;

    private string SaveName()
    {
        object scope = ShopBuilding is null ? new { ShopSquad, Customer, Record } : new { ShopBuilding, Customer, Record };
        byte[] hash = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(scope));
        return "shop-" + Convert.ToHexString(hash.AsSpan(0, 16)).ToLowerInvariant();
    }
}
