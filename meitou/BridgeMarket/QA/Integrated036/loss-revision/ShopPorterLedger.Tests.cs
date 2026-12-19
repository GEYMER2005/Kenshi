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

{
    var shelfA=Grid(0);var shelfB=Grid(0);var warehouse=Grid(20); var bag=Grid(0);
    var a=new ShopPorterLedger(item,7,30,5,0);
    var b=new ShopPorterLedger(item,8,30,5,0);
    var pool=new SharedWarehouseReservations(0);pool.Attach(a,true);pool.Attach(b,true);
    long first=a.Reserve(11,15,5,shelfA,warehouse);
    Check(first>0 && b.View(shelfB,warehouse).AtWarehouse==5 && b.Reserve(12,10,5,shelfB,warehouse)==0,"shared reserve oversold");
    var a2=new ShopPorterLedger(item,7,30,5,0); var b2=new ShopPorterLedger(item,8,30,5,0);
    Check(a2.Restore(JsonSerializer.Deserialize<ShelfPorterState>(JsonSerializer.Serialize(a.Save()))) &&
          b2.Restore(JsonSerializer.Deserialize<ShelfPorterState>(JsonSerializer.Serialize(b.Save()))),"shared state restore");
    var replayPool=new SharedWarehouseReservations(0);replayPool.Attach(a2,true);replayPool.Attach(b2,true);
    Check(b2.View(shelfB,warehouse).AtWarehouse==5 && b2.Reserve(12,10,5,shelfB,warehouse)==0,"oversold after restart");
    Check(a2.CollectOrder(first,7,warehouse,bag,15)==15 && Qty(warehouse)==5 && Qty(bag)==15 &&
        b2.View(shelfB,warehouse).AtWarehouse==5,"physical shared pickup");
    long second=b2.Reserve(12,5,5,shelfB,warehouse);
    Check(second>0 && a2.View(shelfA,warehouse).AtWarehouse==0,"double-reserved remaining stock");
    Console.WriteLine("PASS two shops / same physical pool / reload / no double reservation");
}
{
    var shelf=Grid(0);var warehouse=Grid(20);
    var a=new ShopPorterLedger(item,7,30,5,10);
    var b=new ShopPorterLedger(item,8,30,5,10);
    var pool=new SharedWarehouseReservations(10);pool.Attach(a,true);pool.Attach(b,true);
    Check(a.View(shelf,warehouse).AtWarehouse==10 && a.Reserve(11,12,5,shelf,warehouse)==0 &&
          a.Reserve(11,6,5,shelf,warehouse)>0 && b.View(shelf,warehouse).AtWarehouse==4 &&
          b.Reserve(12,5,5,shelf,warehouse)==0 && b.Reserve(12,4,5,shelf,warehouse)>0 &&
          Qty(warehouse)==20,"city reserve not protected");
    a=new ShopPorterLedger(item,7,30,5,10);
    b=new ShopPorterLedger(item,8,30,5,10);
    pool=new SharedWarehouseReservations(10);pool.Attach(a,true);pool.Attach(b,false);
    Check(a.View(shelf,warehouse).AtWarehouse==0 && a.Reserve(11,1,5,shelf,warehouse)==0 &&
          Qty(warehouse)==20,"unknown orders did not freeze pool");
    Console.WriteLine("PASS shared city floor / unknown persisted reservation fails closed");
}

{
    var counter=Grid(0);var warehouse=Grid(2);var buyer=Grid(0);
    var porter=new Inventory(0,0);
    var bag=Grid(0);
    porter.Items.Add(new ItemInstance {Record="qa-pack",Type=Meitou.Data.Fcs.FcsRecordType.Container,
        Section="backpack_attach",Quantity=1, Width=1,Height=1,StackLimit=1,Contents=bag});
    var ledger=new ShopPorterLedger(item,7,30,5);
    long order=ledger.Reserve(11,2,5,counter,warehouse);
    Check(order>0 && ledger.CollectOrder(order,7,warehouse,porter,2)==2 &&
          Qty(porter)==0 && Qty(bag)==2 && Qty(warehouse)==0,"physical cargo missed inside a worn backpack");
    long money=100,seller=0;
    Check(ledger.ReturnCargo(order,11,7,porter,bag)==0 && Qty(bag)==2,"aliased backpack transfer was accepted");
    var replay=new ShopPorterLedger(item,7,30,5);
    Check(replay.Restore(JsonSerializer.Deserialize<ShelfPorterState>(JsonSerializer.Serialize(ledger.Save()))),"backpack reservation restore");
    Check(replay.HandOffCargo(order,11,7,porter,buyer,2,ref money,ref seller)==2 &&
          Qty(bag)==0 && Qty(buyer)==2 && money==90 && seller==10,"physical backpack payout");
    Check(replay.HandOffCargo(order,11,7,porter,buyer,2,ref money,ref seller)==0 && money==90,"duplicate backpack payout");
    Console.WriteLine("PASS worn backpack physical inventory / no alias transfer / exact post-handoff charge");
}
