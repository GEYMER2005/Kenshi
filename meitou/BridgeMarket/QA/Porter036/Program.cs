using System;
using System.Linq;
using System.Text.Json;
using LivingEconomyBridge.Meitou;
using Meitou.Simulation.Items;
const string item = "209-gamedata.base";
static void Check(bool success, string detail) { if (!success) throw new Exception(detail); }
Inventory Grid(int units)
{
    var grid = new Inventory(10,10);
    if (units > 0) Check(grid.Add(new ItemInstance { Record=item, Quantity=units, Width=1, Height=1, StackLimit=60, Section="main" }), "fixture");
    return grid;
}
int Qty(Inventory g) => g.Items.Where(x => x.Record == item).Sum(x => x.Quantity);
{
    var shelf=Grid(30); var warehouse=Grid(20); var bag=Grid(0); var porter=Grid(0);
    var ledger=new ShopPorterLedger(item,7,30,5);
    var quoted=ledger.View(shelf,warehouse);
    Check(quoted.AtCounter==30 && quoted.AtWarehouse==20 && quoted.Total==50,"quote");
    long order=ledger.Reserve(11,50,5,shelf,warehouse); long buyer=400,seller=7;
    Check(order>0 && ledger.Reserve(12,1,5,shelf,warehouse)==0,"oversold");
    Check(Qty(shelf)==30 && Qty(warehouse)==20 && Qty(porter)==0,"reservation moved stock");
    Check(ledger.HandOffCounter(order,12,shelf,bag,30,ref buyer,ref seller)==0,"wrong buyer");
    Check(ledger.HandOffCounter(order,11,shelf,bag,30,ref buyer,ref seller)==30 && buyer==250 && seller==157 && Qty(bag)==30,"counter");
    Check(ledger.DesiredRefill(shelf,warehouse)==0 && ledger.CollectOrder(order,7,warehouse,porter,20)==20 &&
        Qty(warehouse)==0 && Qty(porter)==20 && buyer==250 && seller==157,"porter transit");
    Console.WriteLine("PASS 30+20 / physical counter / exclusivity / no advance fee");
    var replay=new ShopPorterLedger(item,7,30,5);
    var state=JsonSerializer.Deserialize<ShelfPorterState>(JsonSerializer.Serialize(ledger.Save()));
    Check(replay.Restore(state),"restore");
    Check(replay.HandOffCargo(order,11,7,Grid(0),bag,20,ref buyer,ref seller)==0,"missing cargo generated");
    Check(replay.HandOffCargo(order,11,7,porter,bag,20,ref buyer,ref seller)==20,"no cargo handoff");
    Check(replay.HandOffCargo(order,11,7,porter,bag,20,ref buyer,ref seller)==0 && buyer==150 && seller==257 &&
        Qty(bag)==50 && Qty(porter)==0 && Qty(shelf)==0 && Qty(warehouse)==0,"duplicate or broken conservation");
    Console.WriteLine("PASS serialized reservation / real cargo-only handoff / no duplicate charge");
}
{
    var shelf=Grid(5);var warehouse=Grid(35);var porter=Grid(0);
    var ledger=new ShopPorterLedger(item,7,30,5);
    Check(ledger.DesiredRefill(shelf,warehouse)==25 && ledger.CollectRefill(7,shelf,warehouse,porter,25)==25 &&
        Qty(shelf)==5 && Qty(warehouse)==10 && Qty(porter)==25,"refill before delivery");
    Check(ledger.DeliverRefill(7,porter,shelf)==25 && Qty(shelf)==30 && Qty(warehouse)==10 && Qty(porter)==0,"refill conservation");
    Console.WriteLine("PASS refill 5 to 30 by moving physical goods only");
}
