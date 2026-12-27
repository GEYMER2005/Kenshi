using System;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
using C=LivingEconomyBridge.ConnectedOrder.CarriedCheckoutEnvelope;

var s=new B.Scope("pilot",41,[new("A","counterA","ownerA","depotA",51),new("B","counterB","ownerB","depotB",61)]);
var start=new B.Snapshot(1,s.Lineage,s.Buyer,0,[]);
int passed=0;
void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);passed++;Console.WriteLine("BUSINESS_LEDGER_CASE "+name);}
B.Row Order(B.Binding b,ulong carrier,long price,int salt)=>new(
    new(Guid.Parse($"12345678-9abc-4def-8012-34567890000{salt}"),s.Lineage,b.Business,b.Counter,b.Owner,b.Seller,s.Buyer,
         "native-window:three-after", "item-real","exact-variant",2,price),
    carrier,b.Depot,Guid.NewGuid(),123,223,B.Stage.Accepted,null);
var a=Order(s.VerifiedBusinesses[0],71,17,1);
var b=Order(s.VerifiedBusinesses[1],81,19,2);
var c=Order(s.VerifiedBusinesses[1],91,20,3);
Check(B.Encode(s,start) is {} first&&B.Decode(s,first) is {Revision:0,Orders.Length:0},"empty canonical save");
var p1=B.Next(s,start,0,a)!;
var p2=B.Next(s,p1,1,b)!;
Check(p2.Orders.Length==2&&p2.Revision==2,"two active receipts");
Check(B.Next(s,p1,1,b with {Porter=a.Porter}) is null,"no same live porter");
Check(B.Next(s,p1,1,b with {Consent=a.Consent}) is null,"no nonce reuse");
Check(B.Next(s,p2,2,c) is null,"bounded simultaneous");
Check(B.Next(s,p2,2,b with{Offer=b.Offer with {UnitPrice=1}}) is null,"immutable accepted price");
C.Snapshot Physical(B.Row o)=>new(C.Version,o.Offer,o.Porter,o.Offer.Order.ToString("N"),0,150,C.Stage.InTransit,null,
    new(o.OriginalDepot,"depot-record",o.Offer.Owner,201));
var walking=Physical(a);
Check(B.Next(s,p2,2,a with{Phase=B.Stage.InTransit,Physical=walking with{Origin=walking.Origin! with{Site="another"}}}) is null,
    "physical origin remains exact");
var p3=B.Next(s,p2,2,a with{Phase=B.Stage.InTransit,Physical=walking})!;
Check(p3.Revision==3,"bind carrier receipt");
var paid=new C.NativePayment(a.Offer,a.Porter,156,100,66,1000,1034);
var final=C.Close(walking,paid,156)!;
var complete=A();
B.Snapshot A()=>B.Next(s,p3,3,a with{Phase=B.Stage.Paid,Physical=final})!;
Check(complete.Orders.Length==2&&complete.Revision==4&&Array.Exists(complete.Orders,x=>x.Offer.Order==b.Offer.Order&&x.Phase==B.Stage.Accepted),"independent A closure leaves B intact");
Check(B.Next(s,complete,3,b with{Phase=B.Stage.Voided}) is null,"global stale revision denied");
Check(B.Next(s,complete,4,a with{Phase=B.Stage.Paid,Physical=final}) is null,"stable terminal tombstone prevents replay");
Check(B.Next(s,complete,4,c) is not null,"new approved order with free carrier");
Check(B.Decode(s with{Buyer=99},B.Encode(s,complete)!) is null,"wrong anchor cannot read journal");
var cancellation=C.CloseReturned(walking,new(walking.Origin!,walking.Carrier,160,2))!;
var returned=B.Next(s,p3,3,a with{Phase=B.Stage.Returned,Physical=cancellation})!;
Check(returned is {Revision:4,Orders.Length:2}&&returned.Orders.Any(x=>x.Offer.Order==b.Offer.Order&&x.Phase==B.Stage.Accepted),
    "unpaid return leaves the other business and its order intact");
Check(B.Next(s,returned,4,a with{Phase=B.Stage.Paid,Physical=final}) is null,"returned order can never become paid");
Check(B.Decode(s,B.Encode(s,returned)!)?.Orders.Any(x=>x.Phase==B.Stage.Returned&&x.Physical?.Returned?.ExactOrigin.Site=="depotA")==true,
    "cold returned receipt records the exact native depot");
Check(B.Next(s,p3,3,a with{Phase=B.Stage.Returned,Physical=cancellation with{Origin=walking.Origin! with{Site="wrong"}}}) is null,
    "refuse a returned receipt for another depot");
Console.WriteLine($"BUSINESS_LEDGER_END pass=True cases={passed} structuralOnly=True");
