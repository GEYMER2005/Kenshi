using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using LivingEconomyBridge.Market;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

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
