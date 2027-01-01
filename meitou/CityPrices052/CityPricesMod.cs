using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

public sealed class CityPricesMod : IMod
{
    internal sealed record Config(bool Enabled, string[] Towns, int RetentionHours = 72,
        int PressureUnits = 40, int MaxChangePercent = 25, string[]? Items = null);
    public void Initialize(ModContext ctx)
    {
        ArgumentNullException.ThrowIfNull(ctx);
        ctx.AddConsoleCommand("leb-price-towns", "leb-price-towns [название или ID]",
            "Показать идентификаторы городов для city-prices.json.", command =>
            {
                string query = string.Join(" ", command.Arguments);
                var rows = ctx.Population.Sites.Where(s => s.InstanceId is { } id && s.Buildings.Count > 0 &&
                    (id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                        s.Town.Name.Contains(query, StringComparison.OrdinalIgnoreCase)))
                    .Take(40).Select(s => $"{s.Town.Name}: {s.InstanceId}").ToArray();
                return rows.Length == 0 ? "Город не найден." : string.Join(Environment.NewLine, rows);
            });
        var path = Path.Combine(ctx.Folder, "city-prices.json");
        if (!File.Exists(path)) return;
        try
        {
            if (new FileInfo(path).Length > 65536) throw new InvalidDataException("Scope file exceeds 64 KiB.");
            var config = JsonSerializer.Deserialize<Config>(File.ReadAllText(path),
                new JsonSerializerOptions { UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow })
                ?? throw new InvalidDataException("Empty configuration.");
            if (!config.Enabled) return;
            if (config.Towns is not { Length: >= 1 and <= 128 } || config.Towns.Any(x => !CityFlow.ValidKey(x)) ||
                config.Towns.Distinct(StringComparer.Ordinal).Count() != config.Towns.Length ||
                config.RetentionHours is < 1 or > 168 || config.PressureUnits is < 1 or > 10000 ||
                config.MaxChangePercent is < 1 or > 40 ||
                (config.Items is {} items && (items.Length == 0 || items.Length > 512 ||
                    items.Any(x => !CityFlow.ValidKey(x)) ||
                    items.Distinct(StringComparer.Ordinal).Count() != items.Length)))
                throw new InvalidDataException("Invalid scope or city-market coefficients.");
            config = config with {
                Towns = config.Towns.Order(StringComparer.Ordinal).ToArray(),
                Items = config.Items?.Order(StringComparer.Ordinal).ToArray()
            };
            ctx.AddSystem("city-price-flow", build => new CityPriceHook(build.Data, config, ctx.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or JsonException)
        {
            ctx.LogError($"CityPrices052 disabled: {ex.Message}");
        }
    }
}

internal sealed class CityPriceHook : ITickSystem, ITradePriceFilter, ITradeObserver, IModSaveData, IStateHashed
{
    private readonly Dictionary<int, string> townOf = new();
    private readonly Dictionary<string, int> buildingOwner = new(StringComparer.Ordinal);
    private readonly HashSet<string> allowed;
    private readonly HashSet<string>? items;
    private readonly PopulationData population;
    private readonly CityFlow flow;
    private readonly string signature;
    private readonly Action<string> log;

    internal CityPriceHook(PopulationData population, CityPricesMod.Config config, Action<string> log)
    {
        this.population = population;
        this.log = log;
        flow = new CityFlow(config.RetentionHours, config.PressureUnits, config.MaxChangePercent);
        allowed = new HashSet<string>(config.Towns, StringComparer.Ordinal);
        items = config.Items is { } scope ? new HashSet<string>(scope, StringComparer.Ordinal) : null;
        var active = population.Sites.Where(s => s.InstanceId is { } id && allowed.Contains(id))
            .GroupBy(s => s.InstanceId, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.Single())
            .ToArray();
        foreach (var site in active) townOf.Add(site.Index, site.InstanceId!);
        foreach (var site in population.Sites)
        foreach (var building in site.Buildings)
        {
            AddOwnership(building.RuntimeKey, site.Index);
            AddOwnership(building.Key, site.Index);
        }
        string activeIds = string.Join("\n", townOf.Values.Order(StringComparer.Ordinal));
        signature = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(config) + "\n" + activeIds)));
        log($"CityPrices052: {townOf.Count}/{allowed.Count} exact city instances recognized. Other shops keep their engine price.");
    }

    private void AddOwnership(string? key, int index)
    {
        if (string.IsNullOrEmpty(key)) return;
        if (buildingOwner.TryGetValue(key, out int old) && old != index) buildingOwner[key] = -1;
        else buildingOwner.TryAdd(key, index);
    }

    // No guessed radius/faction/name; travelling merchants and player shops are out of scope.
    private (int Site, string Building)? ConfirmedShopSite(World world, int shopSquad)
    {
        if (world.Squads.Find(shopSquad) is not { Shop: { Building: { } id } shop } squad ||
            population.IsPlayerFaction(world, squad.Faction)) return null;
        int site = shop.Terms.Site;
        return buildingOwner.TryGetValue(id, out int owner) && owner == site ? (site, id) : null;
    }

    private string? Town(World world, int shopSquad) =>
        ConfirmedShopSite(world, shopSquad) is { } location &&
        townOf.TryGetValue(location.Site, out string? town) ? town : null;

#if CITY_PRICE_QA
    private readonly HashSet<(int Squad, string Leader, string Town, string Building)> reported = [];
    private int tracedSales;
    private int tracedQuoteChanges;
    private decimal? lastTracedFactor;
    public void SlowWorld(World world)
    {
        if (reported.Count >= 512) return;
        foreach (var squad in world.Squads.All)
        {
            if (reported.Count >= 512) break;
            if (ConfirmedShopSite(world, squad.Id) is not { } location ||
                !world.Characters.TryResolveNext(squad.Leader, out _) ||
                !world.Characters.IsAlive(squad.Leader) ||
                population.Sites.FirstOrDefault(x => x.Index == location.Site)?.InstanceId is not { } city ||
                population.Sites.Count(x => x.InstanceId == city) != 1)
                continue;
            string leader = squad.Leader.ToString();
            if (!reported.Add((squad.Id, leader, city, location.Building))) continue;
            log("CityPriceQA shop " + JsonSerializer.Serialize(new {
                leader, town = city, building = location.Building, active = townOf.ContainsKey(location.Site)
            }));
        }
    }
#endif

    private bool Covers(string item) => CityFlow.ValidKey(item) && (items is null || items.Contains(item));

    public long Price(World world, in TradeDeal deal, long price)
    {
        if (price <= 0 || flow.Disabled || !Covers(deal.Record) || Town(world, deal.ShopSquad) is not { } town)
            return price;
        decimal factor=flow.Factor(town, deal.Record, CityFlow.Hour(world.GameHours));
#if CITY_PRICE_QA
        if (items is not null && tracedQuoteChanges < 32 && lastTracedFactor != factor)
        {
            tracedQuoteChanges++;
            lastTracedFactor=factor;
            log($"CityPriceQA quote-hook={System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this)} record={deal.Record} factor={factor} base={price}");
        }
#endif
        return StockPricing.Apply(price, factor);
    }

    public void Traded(World world, in TradeSale sale)
    {
#if CITY_PRICE_QA
        if (tracedSales++ < 256)
        {
            log("CityPriceQA trade " + JsonSerializer.Serialize(new {
                kind=sale.Kind.ToString(), sale.Delivered, sale.Record, sale.Units, sale.Price,
                buyer=sale.Buyer.Squad, seller=sale.Seller.Squad,
                buyerTown=Town(world,sale.Buyer.Squad), sellerTown=Town(world,sale.Seller.Squad),
                hour=CityFlow.Hour(world.GameHours), itemCovered=Covers(sale.Record)
            }));
        }
#endif
        if (!sale.Delivered || sale.Units <= 0 || sale.Price <= 0 ||
            sale.Buyer.Squad == sale.Seller.Squad || !Covers(sale.Record))
            return;
        bool supply = sale.Kind == TradeSaleKind.WindowSell;
        if (!supply && sale.Kind is not (TradeSaleKind.WindowBuy or TradeSaleKind.Shopping)) return;
        int shop = supply ? sale.Buyer.Squad : sale.Seller.Squad;
        if (Town(world, shop) is not { } town) return;
        long hour = CityFlow.Hour(world.GameHours);
        // ReportDeal emits separate real transfers for ordinary and buyback portions.
        // Both count in opposite directions, cancelling an ordinary same-hour reversal;
        // never infer an original receipt from an ambiguous tick/record tuple.
#if CITY_PRICE_QA
        bool committed=flow.Commit(town, sale.Record, hour, supply ? -sale.Units : sale.Units);
        if (tracedSales <= 256) log($"CityPriceQA commit-hook={System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this)} record={sale.Record} applied={committed} factor={flow.Factor(town,sale.Record,hour)}");
#else
        flow.Commit(town, sale.Record, hour, supply ? -sale.Units : sale.Units);
#endif
    }

    public void Write(Stream stream) => stream.Write(flow.Serialize(signature));
    public void Read(Stream stream)
    {
        flow.Deserialize(stream, signature, allowed);
        if (flow.Disabled) log("CityPrices052: incompatible or damaged market save; using engine prices.");
    }

    public void Hash(ref StateHasher hasher)
    {
        foreach (char c in signature) hasher.Add((int)c);
        hasher.Add(flow.Disabled ? 1 : 0);
        foreach (var (town, item, hour, units) in flow.Rows())
        {
            hasher.Add(town.Length);
            foreach (char c in town) hasher.Add((int)c);
            hasher.Add(item.Length);
            foreach (char c in item) hasher.Add((int)c);
            hasher.Add(hour);
            hasher.Add(units);
        }
        hasher.Add(-1);
    }
}
