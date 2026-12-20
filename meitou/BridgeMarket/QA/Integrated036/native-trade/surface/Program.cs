using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
var folder=Path.GetFullPath(args[0]);
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    var file=Path.Combine(folder,name.Name+".dll");
    return File.Exists(file)?ctx.LoadFromAssemblyPath(file):null;
};
var game=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"MeitouClient.dll"));
var simulation=AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(folder,"Meitou.Simulation.dll"));
void Verify(Assembly assembly,string type,string method,params string[] signature)
{
    var resolved=assembly.GetType(type,true)!;
    var selected=resolved.GetMethods(Flags).Where(x=>x.Name==method&&x.GetParameters().Select(p=>p.ParameterType.Name).SequenceEqual(signature)).ToArray();
    if(selected.Length!=1)throw new Exception($"{type}.{method} expected one exact signature; found {selected.Length}");
    Console.WriteLine($"PASS {type}.{method}({string.Join(", ",signature)}) -> {selected[0].ReturnType.Name} public={selected[0].IsPublic}");
}
Verify(game,"Meitou.Game.Ui.TradeWindows","BindTraderScreen","UiBindings");
Verify(game,"Meitou.Game.Ui.TradeWindows","AddTraderContent","List`1");
Verify(game,"Meitou.Game.Ui.InventoryWindows","LiftAt","String","UiControl","Vector2");
Verify(game,"Meitou.Game.Ui.InventoryWindows","StockLift","String");
Verify(game,"Meitou.Game.Ui.InventoryWindows","LiftUnits","Lift","Int32","UiRect","Vector2","Boolean");
Verify(game,"Meitou.Game.Ui.InventoryWindows","PlaceHeldAt","Vector2");
Verify(simulation,"Meitou.Simulation.Trading.TradeSystem","Buy","World","TradeWindow","BuyItem");
Verify(simulation,"Meitou.Simulation.Trading.TradeSystem","PayHeld","World","PlayerSeat","ItemInstance","Int32","Boolean");
Verify(simulation,"Meitou.Simulation.Trading.ShopView","Build","World","Shop","IReadOnlyList`1");
Verify(simulation,"Meitou.Simulation.Trading.ShopView","Write","Shop","IReadOnlyList`1");
Verify(simulation,"Meitou.Simulation.Population.ShopVendorRespawn","Respawn","World","Squad","Shop","IReadOnlyList`1");
Console.WriteLine("Metadata only; no patch installed, no saved game or native method invoked.");
