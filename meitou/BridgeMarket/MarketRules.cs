using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.VisualBasic.FileIO;

namespace LivingEconomyBridge.Market;

/// Validated user-supplied tables are read locally; no catalog from another mod is bundled.
public sealed class MarketRules
{
    readonly Dictionary<string, Category> categories = new(StringComparer.Ordinal);
    readonly Dictionary<string, CatalogItem> items = new(StringComparer.Ordinal);
    readonly Dictionary<string, string> equipment = new(StringComparer.Ordinal);
    public Policy Policy { get; private set; } = null!;
    public int CategoryCount => categories.Count;
    public int CatalogCount => items.Count;
    public int TradeCount { get; private set; }
    public bool TryItem(string id, out CatalogItem? item) => items.TryGetValue(id, out item);
    public Category? FindCategory(string key) => categories.GetValueOrDefault(key);

    // Data record type must be supplied by an explicitly validated adapter, never a translated label.
    // An exact catalog entry (including an excluded item) always wins.
    public (CatalogItem? Item, string Source) Classify(string id, string? verifiedType)
    {
        if (items.TryGetValue(id, out var item)) return (item, item.TradeItem ? "catalog-id" : "catalog-excluded");
        if (verifiedType is not null && equipment.TryGetValue(verifiedType, out var category))
            return (new(id, category, 0, true), "verified-equipment-type");
        return (null, "unknown");
    }

    public static MarketRules Read(string directory)
    {
        var result = new MarketRules();
        foreach (var row in Rows(directory, "categories.csv", ";", 13, "RVA", "Категория"))
        {
            string key = Field(row[1], "category");
            var c = new Category(key, Percent(row[2]), Percent(row[3]), Percent(row[4]),
                Integer(row[5]), Integer(row[6]), Percent(row[7]), row[8] switch
                { "0" => false, "1" => true, _ => throw new InvalidDataException("Invalid shared flag") },
                Integer(row[9], 1), Integer(row[10]));
            Add(result.categories, key, c);
        }
        var values = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var row in Rows(directory, "settings.csv", ";", 7, "RVA", "Имя параметра"))
        {
            var low = Number(row[3], 0, 100000);
            var high = Number(row[4], low, 100000);
            var value = Number(row[2], low, high);
            var scale = Number(row[5], 0.0001m, 1);
            if (Math.Abs(Number(row[6], 0, 100000) - value * scale) >= 0.0001m)
                throw new InvalidDataException("Setting scale mismatch: " + row[1]);
            Add(values, Field(row[1], "setting"), value * scale);
        }
        decimal Get(string name, decimal lo, decimal hi)
        {
            if (!values.TryGetValue(name, out var v) || v < lo || v > hi)
                throw new InvalidDataException("Missing/out-of-range setting: " + name);
            return v;
        }
        decimal minCats = Get("Minimum price cats", 0, 1000);
        if (minCats != decimal.Truncate(minCats)) throw new InvalidDataException("Fractional currency floor");
        result.Policy = new(Get("Not stocked maximum price %", 0, 1), Get("Minimum price %", 0, 1), (long)minCats,
            Get("Category Sale Price Loss % per sale: original price divided by", 1, 100000),
            Get("Full buy limit at category share %", 0.01m, 1), Get("Minimum buy limit multiplier %", 0, 1),
            Get("Unlisted item buy limit multiplier %", 0, 1), Get("Not stocked buy limit recovery multiplier %", 0, 1),
            Get("World over-supply starting price loss %", 0, 1), Get("World over-supply price loss % per 1% over threshold", 0, 1),
            Get("World over-supply maximum price loss %", 0, 1), Get("World over-supply ends at % of threshold", 0, 1));
        foreach (var row in Rows(directory, "catalog.csv", ",", 6,
            "category", "item name", "item id", "value", "trade item", "notes"))
        {
            if (!result.categories.ContainsKey(row[0])) throw new InvalidDataException("Unknown category: " + row[0]);
            if (!bool.TryParse(row[4], out bool active)) throw new InvalidDataException("Expected true or false for trade item");
            var id = Field(row[2], "record ID");
            Add(result.items, id, new(id, row[0], Number(row[3], 0, 1_000_000_000), active));
            if (active) result.TradeCount++;
        }
        if (result.TradeCount == 0) throw new InvalidDataException("No enabled trade items.");
        if (File.Exists(Path.Combine(directory, "equipment.csv")))
            foreach (var row in Rows(directory, "equipment.csv", ",", 2, "record type", "category"))
            {
                if (result.FindCategory(row[1]) is not { Shared: true })
                    throw new InvalidDataException("Expected a shared equipment category: " + row[1]);
                Add(result.equipment, Field(row[0], "record type"), row[1]);
            }
        return result;
    }

    static void Add<T>(Dictionary<string, T> table, string key, T value)
    {
        if (!table.TryAdd(key, value)) throw new InvalidDataException("Duplicate key: " + key);
    }

    static decimal Percent(string s) => Number(s, 0, 100) / 100;
    static decimal Number(string s, decimal lo, decimal hi) =>
        decimal.TryParse(s, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v) && v >= lo && v <= hi
            ? v : throw new InvalidDataException("Invalid numeric field: " + s);
    static int Integer(string s, int lo = 0) =>
        int.TryParse(s, NumberStyles.None, CultureInfo.InvariantCulture, out var v) && v >= lo && v <= 1_000_000_000
            ? v : throw new InvalidDataException("Invalid integer field: " + s);
    static string Field(string s, string field) => s.Length is > 0 and <= 200 && !ContainsControl(s)
        ? s : throw new InvalidDataException("Invalid " + field);
    static bool ContainsControl(string s)
    {
        foreach (char c in s) if (char.IsControl(c)) return true;
        return false;
    }

    static IEnumerable<string[]> Rows(string directory, string name, string delimiter, int columns, params string[] header)
    {
        string path = Path.Combine(directory, name);
        if (new FileInfo(path).Length > 4_000_000) throw new InvalidDataException("Table too large: " + name);
        using var parser = new TextFieldParser(path, new UTF8Encoding(false, true), true)
        { TextFieldType = FieldType.Delimited, HasFieldsEnclosedInQuotes = true, TrimWhiteSpace = true };
        parser.SetDelimiters(delimiter);
        var first = parser.ReadFields();
        if (first?.Length != columns) throw new InvalidDataException("Invalid header: " + name);
        for (int i = 0; i < header.Length; i++)
            if (!string.Equals(first[i], header[i], StringComparison.Ordinal))
                throw new InvalidDataException("Invalid column " + (i + 1) + ": " + name);
        int lines = 0;
        while (!parser.EndOfData)
        {
            var row = parser.ReadFields();
            if (row?.Length != columns || ++lines > 24_000)
                throw new InvalidDataException("Invalid table row: " + name + " #" + lines);
            yield return row;
        }
    }
}
