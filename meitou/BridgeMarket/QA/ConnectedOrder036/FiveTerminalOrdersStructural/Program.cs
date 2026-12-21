using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
using C=LivingEconomyBridge.ConnectedOrder.CarriedCheckoutEnvelope;

var x=new B.Binding("shop-A","counter-A","faction-A","depot-A",21);
var y=new B.Binding("shop-B","counter-B","faction-B","depot-B",31);
var scope=new B.Scope("five-order-structural-only",11,[x,y]);
var current=new B.Snapshot(1,scope.Lineage,scope.Buyer,0,[]);
int cases=0;
void Require(bool ok,string label)
{
    if(!ok)throw new InvalidOperationException(label);
    cases++;
}
Guid Id(int i)=>new(i,0,0,new byte[8]);
B.Row Offer(B.Binding b,int i)=>new(
    new(Id(i),scope.Lineage,b.Business,b.Counter,b.Owner,b.Seller,scope.Buyer,"quote-v1","same-record","same-variant",2,30),
    (ulong)(70+i),b.Depot,Id(100+i),100,300,B.Stage.Accepted,null);
var a=Offer(x,1);var b=Offer(y,2);var c=Offer(x,3);var d=Offer(y,4);var e=Offer(x,5);
B.Row Existing(B.Row r)=>current.Orders.Single(v=>v.Offer.Order==r.Offer.Order);
void Apply(B.Row r)=>current=B.Next(scope,current,current.Revision,r)??throw new InvalidOperationException("unexpected refused structural transition");
void Admit(B.Row r,long nativeWallet)
{
    Require(B.CanAffordAdditional(scope,current,r,nativeWallet),"next independently observed wallet fits structural quote");
    Apply(r);
}
void InTransit(B.Row r,long tick=150)
{
    var origin=new C.NativeOrigin(r.OriginalDepot,"fixture-kind",r.Offer.Owner,201);
    var physical=new C.Snapshot(C.Version,r.Offer,r.Porter,r.Offer.Order.ToString("N"),0,tick,C.Stage.InTransit,null,origin);
    Apply(r with {Phase=B.Stage.InTransit,Physical=physical});
}
void Paid(B.Row row,long buyerBefore,long sellerBefore,long tick)
{
    var r=Existing(row);var p=r.Physical??throw new InvalidOperationException("missing transit");
    long sum=r.Offer.Units*r.Offer.UnitPrice;
    var receipt=new C.NativePayment(r.Offer,r.Porter,tick,buyerBefore,buyerBefore-sum,sellerBefore,sellerBefore+sum);
    var paid=C.Close(p,receipt,tick)??throw new InvalidOperationException("synthetic receipt did not seal");
    Apply(r with {Phase=B.Stage.Paid,Physical=paid});
}
Admit(a,60);
Require(!B.CanAffordAdditional(scope,current,b,60),"one shared wallet cannot escrow both amounts");
Admit(b,120);
Require(B.Next(scope,current,current.Revision,c) is null,"third simultaneous active order denied");
var forged=current with {Orders=[..current.Orders,c]};
Require(B.Encode(scope,forged) is null,"forged three-active snapshot rejected");
InTransit(a);InTransit(b);
var heldA=Existing(a);
Paid(b,120,300,160);
Require(Existing(b).Physical?.Paid?.SellerAfter==360&&Existing(a)==heldA,"B pays its own till first; original A custody untouched");
Paid(a,60,100,170);
Require(Existing(a).Physical?.Paid?.SellerAfter==160&&Existing(a).Physical?.Paid?.BuyerAfter==0,"A uses same conceptual buyer and different till");
Admit(c,120);Apply(c with{Phase=B.Stage.Voided});
Admit(d,120);InTransit(d,180);
var dPending=Existing(d);
var origin=dPending.Physical!.Origin!;
Require(C.CloseReturned(dPending.Physical,new(origin with {Site=x.Depot},d.Porter,185,2)) is null,"reject a return to the other exact depot");
var returned=C.CloseReturned(dPending.Physical,new(origin,d.Porter,190,2))??throw new InvalidOperationException("synthetic return did not seal");
Apply(dPending with {Phase=B.Stage.Returned,Physical=returned});
Admit(e,120);InTransit(e,200);Paid(e,120,160,210);
Require(current.Revision==14&&current.Orders.Length==5,"five distinct terminal rows retained");
Require(current.Orders.Select(r=>r.Phase).SequenceEqual(new[]{B.Stage.Paid,B.Stage.Paid,B.Stage.Voided,B.Stage.Returned,B.Stage.Paid}),"terminal status per exact order");
Require(current.Orders.Select(r=>r.Offer.Seller).Distinct().Count()==2&&current.Orders.All(r=>r.Offer.Buyer==scope.Buyer),"two seller till identities and one buyer");
var serialized=B.Encode(scope,current)??throw new InvalidOperationException("terminal encode failed");
using var buffer=new MemoryStream(serialized,writable:false);
var decoded=B.Decode(scope,buffer.ToArray())??throw new InvalidOperationException("terminal decode failed");
Require(B.Encode(scope,decoded) is {} canon&&canon.SequenceEqual(serialized),"canonical memory-only round trip");
foreach(var r in decoded.Orders)
{
    Require(B.Next(scope,decoded,decoded.Revision,r) is null,"reject terminal replay");
    var replay=r with {Phase=B.Stage.Accepted,Physical=null};
    Require(B.Next(scope,decoded,decoded.Revision,replay) is null&&!B.CanAffordAdditional(scope,decoded,replay,1000),"reject reuse of terminal order");
}
var repeat=Offer(y,6) with {Consent=b.Consent};
Require(B.Next(scope,decoded,decoded.Revision,repeat) is null,"reject terminal consent reuse for a new ID");
Require(B.Next(scope,decoded,decoded.Revision-1,Offer(y,7)) is null,"reject stale global revision");
Console.WriteLine($"M04_FIVE_TERMINAL_STRUCTURAL cases={cases} orders={decoded.Orders.Length} revision={decoded.Revision} synthetic=True game=False paidAuthority=False");
