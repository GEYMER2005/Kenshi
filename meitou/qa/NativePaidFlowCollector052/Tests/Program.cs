using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.Qa;
using A=LivingEconomyBridge.Meitou.NativePaidFlowAudit052;
using P=LivingEconomyBridge.Qa.NativePaidFlowCollector052.CandidatePolicy;
using static LivingEconomyBridge.Qa.NativePaidFlowCollector052.NativeShopAuthority;
int passes=0;void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);passes++;}
var b=new TownBuilding("native-home","native-record","not authority",Vector3.Zero,0,false,false,[]);
var other=b with{};
Check(Shape&&UniqueReference([b],b)&&!UniqueReference([other],b)&&!UniqueReference([b,b],b)&&!Contains(null,1,b,out _),"actual SDK native Places/Shops shape, reference identity not name/raw flag");
Check(P.Due(10,11)&&P.Due(10,10)&&!P.Due(10,12)&&!P.Due(10,0)&&!P.Due(long.MaxValue,long.MaxValue),"next exact native due tick only");
Check(P.Stationary(Vector3.Zero,Vector3.Zero)&&!P.Stationary(Vector3.Zero,new(2,0,0))&&!P.Stationary(new(float.NaN,0,0),Vector3.Zero),"finite stationary geometry");
var world=new object();var seller=new object(); var grid=new Inventory(3,3);var bag=new Inventory(3,3);var bag2=new Inventory(3,3);
A.Binding Bind(int actor,Inventory actorBag,object home,Inventory stock,string gridKey)=>
    new("town","home",gridKey,9,actor,17,new CharacterId(actor,0),[new CharacterId(actor,0)],world,home,new(),seller,actorBag,new Dictionary<string,Inventory>{{gridKey,stock}});
var x=Bind(1,bag,b,grid,"grid");var y=Bind(2,bag2,b,grid,"grid");
Check(!P.GridAliases([x,y]),"same exact shop's shared grid for two buyer candidates allowed, purse conflict handled by audit");
Check(P.GridAliases([x,y with{Home=other}]),"cross-home shared inventory alias denied");
Check(P.GridAliases([x,Bind(2,bag2,b,new Inventory(3,3),"grid")]),"one native fixture key different grids denied");
Check(P.GridAliases([x,Bind(2,bag,b,grid,"grid")]),"two actor bags alias denied");
Check(P.GridAliases([x,Bind(2,grid,b,new Inventory(3,3),"other")]),"other shopper bag aliases actual store denied");
Check(P.GridAliases([x,x]),"duplicate exact actor cut denied");
Check(P.GridAliases(Enumerable.Range(1,65).Select(i=>Bind(i,new Inventory(3,3),b,grid,"grid"))),"candidate cap denies unbounded set");
// Reconcile actual SDK detached native sale for both classes; exact callback/terminal time,
// full immutable rows and next timer; no live actor/seller fabricated in loaded game.
(A.Receipt? Receipt,A Issuer) Reconcile(bool kept,bool conflict=false,bool cloneTerminal=false)
{
    var cut=Bind(1,new Inventory(3,3),b,new Inventory(3,3),"grid");
    var item=new ItemInstance{Record="native-item",Name="test",Type=FcsRecordType.Item,Quantity=3,Width=1,Height=1,StackLimit=10,Section="main",Charges=1,MaxCharges=1};
    cut.Grids["grid"].Items.Add(item);
    var a=A.Capture(60,4,cut,Vector3.Zero,61,100,1000,750)!;
    var issuer=new A();if(!issuer.Begin(60,[a]))throw new Exception("candidate");
    item.Quantity--;if(kept)cut.Bag.Items.Add(item.WithQuantity(1));
    var cb=new TradeSale(61,TradeSaleKind.Shopping,item.Record,1,25,new TradeParty(cut.Actor,1,9),new TradeParty(CharacterId.None,17,9),"grid",kept,false);
    issuer.Callback(cb);
    if(conflict)issuer.Callback(cb with{Kind=TradeSaleKind.WindowBuy});
    var mid=A.Capture(61,4,cut,Vector3.Zero,61,75,1025,750)!;
    if(cloneTerminal)cut.Bag.Items[0]=cut.Bag.Items[0].Copy();
    var end=A.Capture(61,4,cut,Vector3.Zero,90,75,1025,750)!;
    return(issuer.Close(61,[(mid,end)]).SingleOrDefault(),issuer);
}
var paid=Reconcile(false);
Check(paid.Receipt is {Intake:A.Route.EligibleConsumedOnly,Cats:25}&&paid.Issuer.Take(paid.Receipt!,61,world)&&!paid.Issuer.Take(paid.Receipt!,61,world),"native exact consumed cut and one-use ticket");
paid=Reconcile(true);
Check(paid.Receipt is {Intake:A.Route.AlreadyCountedNativeDelivered}&&!paid.Issuer.Take(paid.Receipt!,61,new object())&&paid.Issuer.Take(paid.Receipt!,61,world),"native retained distinct, wrong world ticket denied");
Check(Reconcile(false,conflict:true).Receipt is null,"all callback kinds same-purse conflict");
Check(Reconcile(true,cloneTerminal:true).Receipt is null,"retained object clone at terminal refused");
var packet=Environment.GetEnvironmentVariable("LEB052_PAID_FLOW_EMPTY_MOD");
if(packet is not null)
{
    // Only the exact new private package folder, no overwriting any existing file.
    if(!Path.IsPathFullyQualified(packet)||!packet.StartsWith(@"D:\Kenshi-LEB-Test\NativePaidFlow052-Package-",StringComparison.Ordinal)||
        Path.GetFileName(packet)!="LEBNativePaidFlow052QA.mod"||File.Exists(packet))throw new Exception("package scope");
    var fcs=new FcsFile{FileType=FcsFileType.V16,Version=1,Author="LEB QA",Description="Generic native paid Shopping observer, no FCS records",NextId=1};
    FcsWriter.WriteFile(fcs,packet);var reopened=FcsReader.ReadFile(packet);
    Check(reopened.Records.Count==0&&reopened.Dependencies.Count==0&&reopened.References.Count==0,"actual SDK emitted empty FCS file only");
}
Console.WriteLine($"PASS {passes} native SDK detached collector/identity/reconciliation checks, no live world.");
