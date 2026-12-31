using System.Numerics;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.Meitou;
using A=LivingEconomyBridge.Meitou.NativePaidFlowAudit052;

int checks=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);checks++;Console.WriteLine("PASS "+name);}
ItemInstance Item(string id,int n,int x=0)=>new(){Record=id,Name="detached",Type=FcsRecordType.Item,Quantity=n,Width=1,Height=1,StackLimit=10,Section="main",X=x,Charges=1,MaxCharges=1};
(A Audit,A.Cut Before,A.Cut After,A.Cut End,TradeSale Sale) Test(bool delivered,long tick=3535,int buyer=20,int seller=17,
    string item="43961-rebirth.mod",int stock=3,long price=730,long initialBuyer=1300,long initialSeller=10310)
{
    var actor=new CharacterId(110,0);var bag=new Inventory(6,2);var grid=new Inventory(6,2);var counter=new Inventory(6,2);
    var unit=Item(item,stock);grid.Items.Add(unit);counter.Items.Add(Item("second",2));
    var native=new A.Binding("native-town","home","counter",9,buyer,seller,actor,[new CharacterId(109,0),actor],
        new(),new(),new(),new(),bag,new Dictionary<string,Inventory>{{"sold",grid},{"counter",counter}});
    var before=A.Capture(tick-1,4,native,Vector3.Zero,tick,initialBuyer,initialSeller,750)!;
    unit.Quantity--;if(delivered)bag.Items.Add(unit.WithQuantity(1));
    var after=A.Capture(tick,4,native,Vector3.Zero,tick,initialBuyer-price,initialSeller+price,750)!;
    var end=A.Capture(tick,4,native,Vector3.Zero,tick+600,initialBuyer-price,initialSeller+price,750)!;
    var sale=new TradeSale(tick,TradeSaleKind.Shopping,item,1,price,new TradeParty(actor,buyer,9),new TradeParty(CharacterId.None,seller,9),"sold",delivered,false);
    return(new(),before,after,end,sale);
}
A.Receipt? Run((A Audit,A.Cut Before,A.Cut After,A.Cut End,TradeSale Sale) data,TradeSale? additional=null)
{
    Check(data.Audit.Begin(data.Before.Tick,[data.Before]),"adjacent candidate armed");
    data.Audit.Callback(data.Sale);if(additional is {} other)data.Audit.Callback(other);
    return data.Audit.Close(data.Sale.Tick,[(data.After,data.End)]).SingleOrDefault();
}
var c=Test(false);var consumed=Run(c);Check(consumed is {Intake:A.Route.EligibleConsumedOnly,Cats:730,Units:1},"observed historical consumptive shape qualifies only for future supplemental demand");
Check(c.Audit.Close(c.Sale.Tick,[(c.After,c.End)]).Count==0&&!c.Audit.Begin(c.Before.Tick,[c.Before]),"same tick receipt replay denied");
var r=Test(true,3944,18,7,"42310-changes_otto.mod",4,428,1222,25078);Check(Run(r) is {Intake:A.Route.AlreadyCountedNativeDelivered,Cats:428},"observed retained shape classified already counted, not supplemental");
var d=Test(false);Check(Run(d,d.Sale)==null,"duplicate callback invalidates same purse sale");
d=Test(false);Check(Run(d,d.Sale with{Buyer=new TradeParty(new CharacterId(4,0),55,9),Kind=TradeSaleKind.WindowBuy})==null,"other native kind same payee confounds");
d=Test(false);Check(Run(d,d.Sale with{Buyer=new TradeParty(new CharacterId(4,0),55,9),Seller=new TradeParty(CharacterId.None,56,9)})!=null,"disjoint native transaction does not confound");
d=Test(false);Check(Run(d with{After=d.After with{BuyerMoney=d.After.BuyerMoney+1}})==null,"cash mismatch denies");
d=Test(false);Check(Run(d with{After=d.After with{PlayerMoney=749},End=d.End with{PlayerMoney=749}})==null,"unchanged player cash mandatory");
d=Test(false);Check(Run(d with{After=d.After with{SellerMoney=d.After.SellerMoney-1}})==null,"seller exact credit mandatory");
d=Test(false);Check(Run(d with{After=d.After with{GridRows=d.Before.GridRows},End=d.End with{GridRows=d.Before.GridRows}})==null,"no physical source debit denies");
d=Test(false);Check(Run(d with{End=d.End with{Tick=d.End.Tick+1}})==null,"end-of-tick gap denies");
d=Test(false);Check(Run(d with{After=d.After with{Position=new(2,0,0)}})==null,"actor movement denies");
d=Test(false);Check(Run(d with{End=d.End with{Native=d.End.Native with{World=new()}}})==null,"different native world denies");
d=Test(false);Check(Run(d with{After=d.After with{Native=d.After.Native with{Members=[d.Before.Native.Actor]}}})==null,"changed member set denies");
d=Test(true);var fake=d.End.BagRows.Select(x=>x with{Object=x.Object.Copy()}).ToArray();Check(Run(d with{End=d.End with{BagRows=fake}})==null,"new-looking retained object at end denied");
d=Test(true);Check(Run(d with{Sale=d.Sale with{Delivered=false}})==null,"consumed callback cannot attest retained changed bag");
d=Test(false);Check(Run(d with{Sale=d.Sale with{Delivered=true}})==null,"retained callback cannot attest empty bag");
d=Test(false);Check(Run(d with{Sale=d.Sale with{Buyback=true}})==null,"buyback outside scope");
d=Test(false);Check(Run(d with{Sale=d.Sale with{Units=2}})==null,"unqualified multi-unit callback denied");
d=Test(false);Check(Run(d with{Sale=d.Sale with{Site="counter"}})==null,"actual sold grid cannot be swapped with chosen native counter");
d=Test(false);Check(!d.Audit.Begin(d.Before.Tick,[d.Before,d.Before])&&d.Audit.Close(d.Sale.Tick,[(d.After,d.End)]).Count==0,"duplicate candidates fail closed");
d=Test(false);Check(d.Audit.Begin(d.Before.Tick,[d.Before]),"bounded callback test armed");for(int i=0;i<257;i++)d.Audit.Callback(d.Sale);Check(d.Audit.Close(d.Sale.Tick,[(d.After,d.End)]).Count==0,"callback overflow fails closed");

// Native inventory regressions: aggregate -1 stock and exact cats do NOT prove a legal
// shelf debit if the surviving stack was silently replaced, split, or repositioned.
(A Audit,A.Cut Before,A.Cut After,A.Cut End,TradeSale Sale) Recapture((A Audit,A.Cut Before,A.Cut After,A.Cut End,TradeSale Sale) x)
{
    var a=x.After;var z=x.End;
    return x with{After=A.Capture(a.Tick,a.Hour,a.Native,a.Position,a.NextBuy,a.BuyerMoney,a.SellerMoney,a.PlayerMoney)!,
        End=A.Capture(z.Tick,z.Hour,z.Native,z.Position,z.NextBuy,z.BuyerMoney,z.SellerMoney,z.PlayerMoney)!};
}
var reboxed=Test(false);var shelf=reboxed.After.Native.Grids["sold"];
shelf.Items[0]=shelf.Items[0].Copy();
Check(Run(Recapture(reboxed)) is null,"matching stock count with substituted surviving physical stack is refused");
var split=Test(false);shelf=split.After.Native.Grids["sold"];shelf.Items[0].Quantity=1;shelf.Items.Add(shelf.Items[0].WithQuantity(1));shelf.Items[1].X=1;
Check(Run(Recapture(split)) is null,"matched aggregate stock with split/reinserted residual stacks is refused");
var relocated=Test(false);relocated.After.Native.Grids["sold"].Items[0].X=2;
Check(Run(Recapture(relocated)) is null,"same sold object at different physical cell is refused");
var unrelated=Test(false);unrelated.After.Native.Grids["counter"].Items[0].Y=1;
Check(Run(Recapture(unrelated)) is null,"unrelated native grid cell drift is refused");
var drift=Test(true);drift.End.Native.Bag.Items[0].X=2;
Check(Run(drift with{End=A.Capture(drift.End.Tick,drift.End.Hour,drift.End.Native,drift.End.Position,drift.End.NextBuy,drift.End.BuyerMoney,drift.End.SellerMoney,drift.End.PlayerMoney)!}) is null,"retained physical bag cell drift between callback and terminal denied");
var alias=Test(false);var n=alias.End.Native;n.Grids["counter"].Items.Add(n.Grids["sold"].Items[0]);
Check(A.Capture(alias.End.Tick,alias.End.Hour,n,alias.End.Position,alias.End.NextBuy,alias.End.BuyerMoney,alias.End.SellerMoney,alias.End.PlayerMoney) is null,"same native item object aliased between inventories refuses capture");
var reusedSource=new Inventory(3,3);var fakeBag=new Inventory(3,3);var removed=Item("native-singleton",1);reusedSource.Items.Add(removed);
var fakeActor=new CharacterId(99,0);var fakeBinding=new A.Binding("native-town","home","sold",9,20,17,fakeActor,[fakeActor],new(),new(),new(),new(),fakeBag,new Dictionary<string,Inventory>{{"sold",reusedSource}});
var fakeBefore=A.Capture(80,4,fakeBinding,Vector3.Zero,81,100,1000,750)!;reusedSource.Items.Remove(removed);fakeBag.Items.Add(removed);
var fakeAfter=A.Capture(81,4,fakeBinding,Vector3.Zero,81,75,1025,750)!;var fakeEnd=A.Capture(81,4,fakeBinding,Vector3.Zero,100,75,1025,750)!;
Check(Run((new(),fakeBefore,fakeAfter,fakeEnd,new TradeSale(81,TradeSaleKind.Shopping,removed.Record,1,25,new TradeParty(fakeActor,20,9),new TradeParty(CharacterId.None,17,9),"sold",true,false))) is null,"retained item cannot be reused source object: native WithQuantity creates a copy");
var malformed=Test(false);malformed.End.Native.Grids["sold"].Items[0].Charges=float.NaN;
Check(A.Capture(malformed.End.Tick,malformed.End.Hour,malformed.End.Native,malformed.End.Position,malformed.End.NextBuy,malformed.End.BuyerMoney,malformed.End.SellerMoney,malformed.End.PlayerMoney) is null,"nonfinite native item fields fail closed before fingerprint serialization");
NativePurchaseCanary.Run(Check);
var historical=Environment.GetEnvironmentVariable("LEB_PAID_RETAINED_ARCHIVE");
if(historical is not null)
{
    var line=File.ReadLines(historical).Single(x=>x.Contains("NPC_SHOP_RETAIN052 PAID_RETAINED ",StringComparison.Ordinal));
    var j=JsonDocument.Parse(line[(line.IndexOf("PAID_RETAINED ",StringComparison.Ordinal)+14)..]).RootElement;
    long N(string k)=>j.GetProperty(k).GetInt64();
    Check(N("tick")==3944&&N("beforeTick")==3943&&N("callbackTick")==3944&&N("price")==428&&N("buyerBefore")-N("buyerAfter")==428&&N("sellerAfter")-N("sellerBefore")==428&&N("stockBefore")-N("stockAfter")==1&&N("bagAfter")-N("bagBefore")==1&&N("playerBefore")==N("playerAfter")&&j.GetProperty("sameObject").GetBoolean()&&j.GetProperty("delivered").GetBoolean(),"actual archive exact paid-retained receipt, read-only corroboration not a live sink");
}
var flow=new CityFlow(72,40,25);
Check(flow.Commit("native-town","native-item",4,1)&&flow.Commit("native-town","native-item",4,1)&&flow.Rows().Single().Units==2,"current v1 sink demonstrably not idempotent by receipt identity");
Console.WriteLine($"PASS {checks} SDK/pure and detached stock native transaction checks; no installed-game launch, no release mount or pressure intake.");
