using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

internal sealed record ShopPriceRule(int ShopSquad, string Customer, string Record, long? InitialStock = null)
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
                !string.IsNullOrWhiteSpace(rule.Record) && rule.InitialStock is null or >= 0)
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

internal sealed class ShopPriceFilter(ShopPriceRule rule, Action<string> log)
    : ITradePriceFilter, ITradeObserver, IModSaveData, IStateHashed
{
    private const int SaveVersion = 1;
    private const long Unlearned = -1;
    private const long Invalid = -2;
    private readonly byte[] scope = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(rule));
    private long learned = Unlearned;

    public long Price(World world, in TradeDeal deal, long price)
    {
        long initial = rule.InitialStock ?? learned;
        if (initial < 0 || deal.Sell || price <= 0 ||
            !Matches(deal.ShopSquad, deal.Record, deal.Customer.ToString()) ||
            world.Squads.Find(deal.ShopSquad)?.Shop is not { Building: not null } shop)
            return price;

        return StockPricing.Apply(price, StockPricing.Factor(initial, CountStock(shop)));
    }

    public void Traded(World world, in TradeSale sale)
    {
        if (rule.InitialStock.HasValue || learned != Unlearned || sale.Kind != TradeSaleKind.WindowBuy ||
            !sale.Delivered || sale.Buyback ||
            !Matches(sale.Seller.Squad, sale.Record, sale.Buyer.Character.ToString()) ||
            world.Squads.Find(sale.Seller.Squad)?.Shop is not { Building: not null } shop)
            return;

        learned = CountStock(shop);
        log($"Captured initial stock after purchase: {learned} units of {rule.Record}.");
    }

    public void Write(Stream stream)
    {
        using var writer = new BinaryWriter(stream, Encoding.UTF8, leaveOpen: true);
        writer.Write(SaveVersion);
        writer.Write(scope);
        writer.Write(learned);
        writer.Write(~learned);
    }

    public void Read(Stream stream)
    {
        if (rule.InitialStock.HasValue)
            return;

        try
        {
            using var reader = new BinaryReader(stream, Encoding.UTF8, leaveOpen: true);
            int version = reader.ReadInt32();
            byte[] savedScope = reader.ReadBytes(scope.Length);
            long value = reader.ReadInt64();
            long check = reader.ReadInt64();
            if (version != SaveVersion || value < Invalid || check != ~value || stream.ReadByte() != -1)
                throw new InvalidDataException("Unrecognized stock baseline.");

            if (!scope.AsSpan().SequenceEqual(savedScope))
            {
                log("Saved stock baseline belongs to a different rule; waiting for a matching purchase.");
                return;
            }

            learned = value;
            if (learned >= 0)
                log($"Restored initial stock: {learned} units of {rule.Record}.");
            else if (learned == Invalid)
                log("Automatic pricing remains off for this save because its stock baseline was invalid.");
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException)
        {
            learned = Invalid;
            log($"Automatic pricing disabled for this save: {ex.Message}");
        }
    }

    public void Hash(ref StateHasher hasher)
    {
        foreach (byte value in scope)
            hasher.Add((int)value);
        hasher.Add(learned);
    }

    private bool Matches(int squad, string record, string customer) =>
        squad == rule.ShopSquad && record == rule.Record && customer == rule.Customer;

    private long CountStock(Shop shop)
    {
        long current = 0;
        foreach (var item in shop.Stock.Items)
            if (item.Record == rule.Record)
                current += item.Quantity;
        return current;
    }
}
