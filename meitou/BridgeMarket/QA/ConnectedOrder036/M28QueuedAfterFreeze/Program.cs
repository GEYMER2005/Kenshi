using System.Text;
using System.Security.Cryptography;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation;
using J=LivingEconomyBridge.ConnectedOrder.PreparedCustodyJournal;
using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
using C=LivingEconomyBridge.ConnectedOrder.CarriedCheckoutEnvelope;

var path=Path.GetFullPath("isolated-m28-fixture");
var a=new B.Binding("shop-A","counter-A","faction-A","depot-A",21);
var b=new B.Binding("shop-B","counter-B","faction-B","depot-B",31);
var s=new B.Scope("frame",7,[a,b]);
B.Row Start(B.Binding x,ulong actor,int price)=>new(
    new(Guid.NewGuid(),s.Lineage,x.Business,x.Counter,x.Owner,x.Seller,s.Buyer,"native-confirm","plain","variant",2,price),
    actor,x.Depot,Guid.NewGuid(),130,230,B.Stage.Accepted,null);
var ar=Start(a,71,17);var br=Start(b,81,19);
B.Snapshot empty=new(1,s.Lineage,s.Buyer,0,[]);
B.Snapshot Add(B.Snapshot state,B.Row row)=>B.Next(s,state,state.Revision,row)??throw new InvalidOperationException("setup invalid");
C.Snapshot Lot(B.Row r)=>new(C.Version,r.Offer,r.Porter,r.Offer.Order.ToString("N"),0,150,C.Stage.InTransit,null,
    new(r.OriginalDepot,"depot-record",r.Offer.Owner,201));
var aLot=Lot(ar);var bLot=Lot(br);
var ab=Add(Add(Add(Add(empty,ar),br),ar with {Phase=B.Stage.InTransit,Physical=aLot}),br with {Phase=B.Stage.InTransit,Physical=bLot});
B.Row Paid(B.Row row,C.Snapshot lot,long before,long after)=>row with {Phase=B.Stage.Paid,
    Physical=C.Close(lot,new C.NativePayment(row.Offer,row.Porter,156,100,100-row.Offer.UnitPrice*2,before,after),156)};
var paidA=Paid(ar,aLot,1000,1034);
var paidB=Paid(br,bLot,1000,1038);
var nextA=Add(ab,paidA);
var queuedB=Add(ab,paidB);
var guessedB=Add(nextA,paidB);
J.State Packet(B.Snapshot x)=>new(1,s.Lineage,7,x.Revision,Encoding.UTF8.GetString(B.Encode(s,x)!));
J NewJournal()=>new(path,s.Lineage,7,packet=>B.Decode(s,Encoding.UTF8.GetBytes(packet.Payload)) is {} snap&&snap.Revision==packet.Revision);
byte[] Save(J j){using var stream=new MemoryStream();j.Write(stream);return stream.ToArray();}
void Load(J j,byte[] data){using var stream=new MemoryStream(data);j.Read(stream);}
int n=0;
void Check(bool ok,string message){if(!ok)throw new InvalidOperationException(message);n++;Console.WriteLine("M28_QUEUED "+message);}
var j=NewJournal();
var w=new World();w.Start.SaveFolder=path;
Check(j.TryEnrollVirgin(w,Packet(empty),true),"synthetic virgin anchor");
for(int idx=0;idx<4;idx++){
    var snap=idx switch {0=>Add(empty,ar),1=>Add(Add(empty,ar),br),
       2=>Add(Add(Add(empty,ar),br),ar with {Phase=B.Stage.InTransit,Physical=aLot}),_=>ab};
    Check(j.TryApply(w,idx,Packet(snap),()=>J.ApplyResult.Committed),"setup serial revision "+snap.Revision);
}
var prior=Save(j);
var priorB=ab.Orders.Single(o=>o.Offer.Order==br.Offer.Order);
int applyA=0,applyB=0;
J.ApplyResult UnsafeLateB(){applyB++;return J.ApplyResult.Committed;}
w.SaveFields.OnSet=stamp=>!stamp.StartsWith("committed|frame|5|",StringComparison.Ordinal);
Check(!j.TryApply(w,4,Packet(nextA),()=>{
    applyA++;
    Check(!j.TryApply(w,4,Packet(queuedB),UnsafeLateB),"B callback during A is reentrancy-denied");
    return J.ApplyResult.Committed;
}),"A post-callback commit write failure");
Check(applyA==1&&applyB==0&&j.Current==J.Phase.Frozen&&w.SaveFields.Native=="hold|frame|5"&&prior.SequenceEqual(Save(j)),
    "A runs once, old body plus native HOLD quarantined, no B effect");
int atFreeze=w.SaveFields.SetCalls;
Check(!j.TryApply(w,4,Packet(queuedB),UnsafeLateB),"queued B with captured revision 4 refused");
Check(!j.TryApply(w,5,Packet(guessedB),UnsafeLateB),"queued B with fabricated revision 5 refused");
Check(!j.TryApply(w,4,Packet(nextA),()=>{applyA++;return J.ApplyResult.Committed;}),"same A retry refused");
Check(!j.TryBind(w)&&w.SaveFields.SetCalls==atFreeze&&applyA==1&&applyB==0,"no bind writes or repeated callbacks after freeze");
var cold=NewJournal();Load(cold,prior);
Check(!cold.TryBind(w)&&cold.Current==J.Phase.Frozen&&prior.SequenceEqual(Save(cold)),"cold stale body plus native HOLD remains quarantined");
Check(!cold.TryApply(w,4,Packet(queuedB),UnsafeLateB)&&applyB==0&&w.SaveFields.SetCalls==atFreeze,"queued B refused after cold bind");
Check(ab.Orders.Single(o=>o.Offer.Order==br.Offer.Order)==priorB&&nextA.Orders.Single(o=>o.Offer.Order==br.Offer.Order)==priorB,
    "original B custody and quote unchanged; no repair claimed");
var untouched=new World();untouched.Start.SaveFolder=path;
var other=NewJournal();
Check(other.TryEnrollVirgin(untouched,Packet(empty),true),"independent synthetic world still loads");
Check(other.TryApply(untouched,0,Packet(Add(empty,ar)),()=>J.ApplyResult.Committed)&&other.Current==J.Phase.Ready,
    "independent synthetic journal not frozen by first world");
Console.WriteLine($"PASS {n} structural checks; no game, payment, native save or recovery.");
