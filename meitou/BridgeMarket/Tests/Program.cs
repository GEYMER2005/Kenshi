using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Text;
using LivingEconomyBridge.Market;

var settings = new Policy(.5m, .05m, 1, 1000, .20m, .25m, .5m, .5m, .1m, .01m, .5m, .75m);
var medical = new Category("Medical", .02m, .05m, .05m, 20, 5, .2m, false, 500, 25);
var minerals = medical with { Name = "Minerals", PreferredLimit = 50, WorldThreshold = 1000, WorldDailyDecrease = 50 };
var weapons = medical with { Name = "Weapons", Shared = true, PreferredLimit = 5 };
var shop = new Shop("s:shop", "npc:seller", 23);
var bandage = new CatalogItem("medicine-fixture", "Medical", 999, true);
Listing Buy(int count = 10, int day = 0) => new(shop, bandage, new(.2m, true), Direction.PlayerSells, count,
    count * 500, 500, 10_000_000, day, true);
static void Expect(bool b, string test)
{
    if (!b) throw new Exception(test);
}
static void Test(string name, Action run) { run(); Console.WriteLine("PASS " + name); }

Test("T01 native refusal, NPC sales unaffected and unstable shop fails neutral", () =>
{
    var listed = Buy();
    var stock = DemandModel.Quote(listed, medical, settings, default);
    Expect(stock.NativeTotal == 5000 && stock.ModelTotal == 4440, "native/model price distinction");
    var native = DemandModel.Quote(listed with { Direction = Direction.PlayerBuys }, medical, settings, default);
    Expect(native.Decision == Decision.NativeBuy && native.ModelTotal == 5000, "must not affect direction");
    Expect(DemandModel.Quote(listed with { NativeAllows = false }, medical, settings, default).Decision == Decision.NativeRefusal, "permission not overridden");
    Expect(DemandModel.Quote(listed with { Shop = null }, medical, settings, default).ModelTotal == 5000, "unknown identity");
    Expect(DemandModel.Quote(listed with { Assortment = null }, medical, settings, default).Decision == Decision.UnknownAssortment, "unknown profile");
});
Test("T02 repeated previews, declined receipt and duplicate receipt do not append", () =>
{
    var b = new DemandBook(settings);
    var first = b.Preview(Buy(), medical);
    for (int n = 0; n < 10; n++) Expect(b.Preview(Buy(), medical) == first, "preview wrote state");
    Expect(!b.Delivered("r", Buy(), medical, 0) && b.EventCount == 0, "declined delivery");
    Expect(b.Delivered("r", Buy(), medical, 3) && !b.Delivered("r", Buy(), medical, 3), "stable receipt identity");
    Expect(b.Preview(Buy(), medical).OwnLoss == .06m, "actual not requested count");
});
Test("T03 10 in one stack equals 10 single trades; wallet and limit bound quantity", () =>
{
    var b = new DemandBook(settings);
    long sum = 0;
    for (int n = 0; n < 10; n++)
    {
        sum += b.Preview(Buy(1), medical).ModelTotal;
        Expect(b.Delivered("single-" + n, Buy(1), medical, 1), "unit");
    }
    Expect(sum == b.Preview(Buy(10) with { Shop = shop with { Building = "independent" } }, medical).ModelTotal, "batch vs single");
    Expect(sum == 4440, "expected 4440");
    Expect(DemandModel.Quote(Buy() with { BuyerBudget = 500 }, medical, settings, default).AllowedUnits == 1, "wallet");
    Expect(DemandModel.Quote(Buy(100), medical, settings, default).AllowedUnits == 20, "cap");
    Expect(DemandModel.Quote(Buy(100) with { Assortment = new(.10m, true) }, medical, settings, default).AllowedUnits == 10, "profile share");
    Expect(DemandModel.Quote(Buy(100) with { Assortment = new(.10m, false) }, medical, settings, default).AllowedUnits == 5, "unlisted");
    var outside = DemandModel.Quote(Buy(100) with { Assortment = new(0, false) }, medical, settings, default);
    Expect(outside.AllowedUnits == 5 && outside.ModelTotal <= 1250, "outside cap");
});
Test("T04 shared equipment key, stable ownership scope and unknown item", () =>
{
    var b = new DemandBook(settings);
    Listing Weapon(string id) => Buy(10) with { Item = bandage with { Id = id, Category = "Weapons" } };
    Expect(b.Delivered("blade", Weapon("blade"), weapons, 5), "weapon delivery");
    Expect(b.Preview(Weapon("club"), weapons).AllowedUnits == 0, "shared limit");
    Expect(b.Preview(Weapon("club") with { Shop = shop with { Faction = 24 } }, weapons).AllowedUnits == 5, "new owner scope");
    Expect(b.Preview(Buy(), medical).AllowedUnits == 10, "unrelated group");
    Expect(b.Preview(Weapon("unknown") with { Item = null }, weapons).Decision == Decision.Unclassified, "unknown");
});
Test("T05 partial buyback is idempotent and cannot refund another item/shop/day", () =>
{
    var b = new DemandBook(settings);
    var q = Buy();
    Expect(b.Delivered("purchase", q, medical, 8), "delivery");
    Expect(b.Delivered("independent", q, medical, 2), "intervening receipt");
    Expect(!b.Returned("x", "purchase", shop, "wrong-item", 3, 0)
        && !b.Returned("x", "purchase", shop with { Owner = "other" }, bandage.Id, 3, 0)
        && !b.Returned("x", "purchase", shop, bandage.Id, 3, 1), "wrong lineage");
    Expect(b.Returned("back", "purchase", shop, bandage.Id, 3, 0)
        && !b.Returned("back", "purchase", shop, bandage.Id, 3, 0)
        && !b.Returned("too-many", "purchase", shop, bandage.Id, 6, 0), "returns");
    Expect(b.Preview(q, medical).OwnLoss == .14m && b.EventCount == 3, "net seven sales");
    Expect(b.Returned("back-rest", "purchase", shop, bandage.Id, 5, 0)
        && b.Preview(q, medical).OwnLoss == .04m, "independent two survive");
});
Test("T06 fractional midnight recovery, catch-up, repeated quote and world hysteresis", () =>
{
    var b = new DemandBook(settings);
    Listing Outside(int day) => Buy(10, day) with { Assortment = new(0, false) };
    Expect(b.Delivered("outside", Outside(0), medical, 5), "outside source");
    Expect(b.Preview(Outside(1), medical).AllowedUnits == 0 &&
        b.Preview(Outside(1), medical).After.Item.Used == 4.5m, "half recovery");
    Expect(b.Preview(Outside(2), medical).AllowedUnits == 1 && b.Preview(Outside(3), medical).After.Item.Used == 4.5m,
        "fraction retained (includes one hypothetical sale at day 3)");
    var q = Buy() with { Item = bandage with { Category = "Minerals" } };
    decimal At(int n, bool active) => DemandModel.Quote(q, minerals, settings, new(default, default, new(0, n, active))).WorldLoss;
    foreach (var (n, active, want) in new (int, bool, decimal)[] {
        (749,true,0),(750,true,0),(751,true,.10m),(999,true,.10m),(1000,false,0),
        (1001,false,.101m),(1200,false,.30m),(1500,false,.50m) })
        Expect(At(n, active) == want, "oversupply " + n);
    Expect(b.Preview(Outside(3), medical) == b.Preview(Outside(3), medical), "same day harmless repeat");
});
Test("capacity-limited simulator preserves previous entries without eviction", () =>
{
    var b = new DemandBook(settings, 1);
    Expect(b.Delivered("one", Buy(), medical, 1), "first");
    Expect(!b.Delivered("two", Buy(), medical, 1) && b.EventCount == 1 &&
        b.Preview(Buy(), medical).OwnLoss == .02m, "full without eviction");
});
Test("invalid prices fail neutral and model quote never overflows purse", () =>
{
    Expect(DemandModel.Quote(Buy() with { NativeTotal = -1 }, medical, settings, default).Decision == Decision.InvalidInput, "negative");
    Expect(DemandModel.Quote(Buy(), medical, settings with { FullShare = 0 }, default).Decision == Decision.InvalidInput, "bad policy");
    Expect(DemandModel.Quote(Buy(), medical, settings, new(new(-1, 0, .1m, 1, 1), default, default))
        .Decision == Decision.InvalidInput, "bad day");
    var q = Buy(10) with { NativeTotal = long.MaxValue, BuyerBudget = long.MaxValue };
    var p = DemandModel.Quote(q, medical, settings, default);
    Expect(p.ModelTotal > 0 && p.ModelTotal <= q.BuyerBudget, "large price");
    Expect(DemandModel.Quote(Buy(5) with { NativeTotal = 1, Assortment = new(0, false) }, medical, settings, default)
        .AllowedUnits == 0, "no free transfer");
});

if (args.Length is < 1 or > 2) throw new ArgumentException("Pass path to privately held input tables, or '-' for built-in fixtures only.");
if (args[0] != "-")
{
    Test("provided local config is readable and deterministic", () =>
    {
        var a = MarketRules.Read(args[0]); var b = MarketRules.Read(args[0]);
        Expect(a.CategoryCount == 23 && a.CatalogCount == 115 && a.TradeCount == 92, "file snapshot counts");
        Expect(a.Policy == b.Policy && a.TryItem("580-gamedata.base", out var x) &&
            b.TryItem("580-gamedata.base", out var y) && x == y, "deterministic");
        Console.WriteLine(FormattableString.Invariant($"private-input categories={a.CategoryCount} records={a.CatalogCount} tradable={a.TradeCount}"));
        string temp = Path.Combine(Path.GetTempPath(), "market-csv-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            foreach (string f in new[] { "categories.csv", "settings.csv" }) File.Copy(Path.Combine(args[0], f), Path.Combine(temp, f));
            var cat = Path.Combine(temp, "catalog.csv");
            string row = "Medical,\"name, with \"\"quoted\"\" text\",test-id,100,true,\n";
            File.WriteAllText(cat, "category,item name,item id,value,trade item,notes\n" + row, new UTF8Encoding(true));
            var rules = MarketRules.Read(temp);
            Expect(rules.TradeCount == 1 && rules.Classify("test-id", null).Source == "catalog-id", "quotes/comma/BOM");
            File.AppendAllText(cat, row);
            try { MarketRules.Read(temp); throw new Exception("duplicate accepted"); }
            catch (InvalidDataException e) { Expect(e.Message.Contains("Duplicate"), "duplicate error"); }
        }
        finally { Directory.Delete(temp, true); }
    });
}

if (args.Length == 2)
{
    Test("built plugin declares exact release, observer and no mutating hook interfaces", () =>
    {
        using var manifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(args[1], "meitou.json")));
        var m = manifest.RootElement;
        Expect(m.GetProperty("gameVersion").GetString() == "0.36.0" && m.GetProperty("apiVersion").GetInt32() == 10, "release/API pin");
        using var input = File.OpenRead(Path.Combine(args[1], m.GetProperty("assemblies")[0].GetString()!));
        using var pe = new PEReader(input);
        var md = pe.GetMetadataReader();
        var interfaces = (from handle in md.TypeDefinitions
            from iface in md.GetTypeDefinition(handle).GetInterfaceImplementations()
            let target = md.GetInterfaceImplementation(iface).Interface
            where target.Kind == HandleKind.TypeReference
            select md.GetString(md.GetTypeReference((TypeReferenceHandle)target).Name)).ToArray();
        Expect(interfaces.Contains("IMod") && interfaces.Contains("ITradeObserver"), "missing entry/observer");
        Expect(!interfaces.Intersect(new[] {"ITradePriceFilter", "IModSaveData", "IStateHashed"}).Any(), "mutating or state hook");
        var entry = m.GetProperty("entry").GetString();
        Expect(md.TypeDefinitions.Select(md.GetTypeDefinition).Any(type =>
            md.GetString(type.Namespace) + "." + md.GetString(type.Name) == entry), "manifest entry name");
    });
}
