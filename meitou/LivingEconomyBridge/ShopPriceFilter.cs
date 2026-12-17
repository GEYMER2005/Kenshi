using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

internal sealed class ShopPriceFilter(ShopPriceRule rule, ProducerPressure[] producers, Action<string> log)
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
            !MatchesItem(deal.Record, deal.Customer))
            return price;

        var squad = world.Squads.Find(deal.ShopSquad);
        if (squad?.Shop is not { Building: not null } shop || !MatchesShop(deal.ShopSquad, shop))
            return price;

        decimal stockFactor = StockPricing.Factor(initial, CountStock(shop));
        decimal? cheapest = null;
        foreach (var producer in producers)
        {
            if (producer.Factor(world, squad.Faction, shop.Terms.Site, deal.Record) is not { } factor)
                continue;
            if (cheapest is null || factor < cheapest)
                cheapest = factor;
            if (cheapest == 1m)
                break;
        }
        decimal productionFactor = cheapest ?? 1m;
        return StockPricing.Apply(price, Math.Min(5m, stockFactor * productionFactor));
    }

    public void Traded(World world, in TradeSale sale)
    {
        if (sale.Kind != TradeSaleKind.WindowBuy ||
            !sale.Delivered || sale.Buyback ||
            !MatchesItem(sale.Record, sale.Buyer.Character) ||
            world.Squads.Find(sale.Seller.Squad)?.Shop is not { Building: not null } shop || !MatchesShop(sale.Seller.Squad, shop))
            return;

        long stock = CountStock(shop);
        log($"Trade delivered: shop {shop.Building}; item {sale.Record}; units {sale.Units}; reported price {sale.Price}; stock {stock}; tick {sale.Tick}.");
        if (rule.InitialStock.HasValue || learned != Unlearned)
            return;

        learned = stock;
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
        foreach (var producer in producers)
            foreach (var input in producer.Inputs ?? [])
                hasher.Add(input.NominalPrice.GetValueOrDefault());
    }

    private bool MatchesItem(string record, CharacterId customer) =>
        record == rule.Record && customer.ToString() == rule.Customer;

    private bool MatchesShop(int squad, Shop shop) =>
        rule.ShopBuilding is { } building ? shop.Building == building : squad == rule.ShopSquad;

    private long CountStock(Shop shop)
    {
        long current = 0;
        foreach (var item in shop.Stock.Items)
            if (item.Record == rule.Record)
                current += item.Quantity;
        return current;
    }
}
