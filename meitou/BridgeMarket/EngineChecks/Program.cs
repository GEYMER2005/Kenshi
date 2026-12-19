using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LivingEconomyBridge.Market;
using Meitou.Simulation;
using Meitou.Simulation.Trading;
using Meitou.Simulation.Items;

var lines = new List<string>();
var type = typeof(MarketMod).Assembly.GetType("LivingEconomyBridge.Market.MarketObserver", throwOnError:true)!;
var observer = (ITradeObserver)Activator.CreateInstance(type, BindingFlags.Public | BindingFlags.NonPublic |
    BindingFlags.Instance, null, new object?[]{(Action<string>)lines.Add, null}, null)!;
using var world = new World(new WorldSettings(), new OpenGroundWalkability((_, _) => 0), null, null);
world.Player.Money = 999;
var a = new TradeParty(CharacterId.None, 17, 1);
var b = new TradeParty(CharacterId.None, 27, 2);
void Report(TradeSaleKind kind, bool delivered = true, bool buyback = false)
{
    var t = new TradeSale(world.Tick, kind, "fixture-item", 3, 250, a, b, "fixture", delivered, buyback);
    observer.Traded(world, t);
}
Report(TradeSaleKind.WindowBuy, delivered:false);
Report(TradeSaleKind.WindowSell);
Report(TradeSaleKind.WindowBuy);
Report(TradeSaleKind.WindowBuy, buyback:true);
Report(TradeSaleKind.Shopping);
if (lines.Count != 4 || !lines[0].Contains("kind=WindowSell") || !lines[1].Contains("kind=WindowBuy") ||
    !lines[2].Contains("kind=Buyback/WindowBuy") || !lines[3].Contains("kind=Shopping") ||
    lines.Any(x => !x.Contains("units=3 paid=250") || !x.Contains("demandRecorded=false")) ||
    world.Player.Money != 999)
    throw new Exception("Observation affected or misclassified a synthetic receipt.");
foreach (var log in lines) Console.WriteLine(log);
Console.WriteLine("PASS 0.36.0 real engine types, synthetic receipts: observation only, no payment or price hook.");


var trader = new Meitou.Simulation.Trading.Shop { Terms = default, Building = "test-shop", Containers = ["box-one", "box-two"] };
Inventory NewGrid(int units)
{
    var b = new Inventory(10, 10);
    if (!b.Add(new ItemInstance { Record="fixture-item", Quantity=units, StackLimit=100, Width=1, Height=1, Section="main" }))
        throw new Exception("Test grid was not populated");
    return b;
}
if (!trader.Stock.Add(new ItemInstance { Record="fixture-item", Quantity=50, StackLimit=100, Width=1, Height=1, Section="main" }))
    throw new Exception("Test window was not populated");
var first = NewGrid(20);
var second = NewGrid(30);
StockEvidence Read(Func<string, Inventory?> resolve) => PhysicalStockEvidence.Read(trader, "fixture-item", resolve);
var full = Read(id => id == "box-one" ? first : second);
var missing = Read(id => id == "box-one" ? first : null);
var shared = Read(_ => first);
var windowAlias = Read(_ => trader.Stock);
var squadTrader = new Meitou.Simulation.Trading.Shop { Terms = default };
var squadOnly = PhysicalStockEvidence.Read(squadTrader, "fixture-item", _ => throw new Exception("Read squad box"));
if (full.PhysicalUnits != 50 || full.WindowCopyUnits != 50 || full.BoxesResolved != 2 ||
    missing.PhysicalUnits is not null || missing.Reason != "missing-container" ||
    shared.PhysicalUnits is not null || shared.Reason != "aliased-container" ||
    windowAlias.PhysicalUnits is not null || windowAlias.Reason != "aliased-container" ||
    squadOnly.PhysicalUnits != 0 || squadOnly.WindowCopyUnits is not null ||
    trader.Stock.Items.Sum(x => x.Quantity) != 50 || first.Items.Sum(x => x.Quantity) != 20 || second.Items.Sum(x => x.Quantity) != 30)
    throw new Exception("Stock probe used a copy, incomplete data, or mutated a grid");
Console.WriteLine("PASS 0.36.0 physical-stock observation: boxes 20+30=50; independent window 50 not counted; missing/alias unknown.");
