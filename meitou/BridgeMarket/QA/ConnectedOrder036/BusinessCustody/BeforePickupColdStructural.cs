using System;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using B=LivingEconomyBridge.ConnectedOrder.BusinessCustodyEnvelope;
using C=LivingEconomyBridge.ConnectedOrder.CarriedCheckoutEnvelope;
using F=LivingEconomyBridge.ConnectedOrder.CustodySaveFence;

var scope=new B.Scope("pre-pickup-pilot",50,[new("A","counterA","town","depotA",60), new("B","counterB","town","depotB",61)]);
var genesis=new B.Snapshot(1,scope.Lineage,scope.Buyer,0,[]);
var id=Guid.Parse("f64b3cfa-72d5-4db4-bf5a-8d28f12c9aa0");
var a=new B.Row(new(id,scope.Lineage,"A","counterA","town",60,50,"exact-native-price","record","variant",2,123),
  80,"depotA",Guid.Parse("1d6e046e-60c3-49f6-90aa-9bdf5f975d3e"),81,120,B.Stage.Accepted,null);
var b=new B.Row(a.Offer with {Order=Guid.Parse("6c209fcc-e16d-4691-a7e9-b8155ea8b339"),Business="B",Counter="counterB",Seller=61},
   81,"depotB",Guid.Parse("411822bc-0fee-4a1f-bafa-d826da18e203"),90,130,B.Stage.Accepted,null);
int n=0;
void Check(bool ok,string key){if(!ok)throw new InvalidOperationException(key);n++;Console.WriteLine("PRE_PICKUP_COLD_CASE "+key);}
var pre=B.Next(scope,genesis,0,a)!;
var bytes=B.Encode(scope,pre)!;
var stamp=F.Commit(scope.Lineage,pre.Revision,bytes)!;
var read=B.Decode(scope,bytes)??throw new InvalidOperationException("canonical Accepted would not decode");
Check(read.Revision==1&&read.Orders.SequenceEqual([a])&&read.Orders[0].Physical is null,"accepted order and consent survive a detached decode before custody");
Check(F.Match(stamp,scope.Lineage,read.Revision,bytes)==F.Check.Exact,"stable accepted payload matches its own structural fence");
Check(B.Next(scope,read,1,a) is null&&!B.CanAffordAdditional(scope,read,a,246),"reclick cannot establish another acceptance");
Check(!B.CanAffordAdditional(scope,read,b,491)&&B.CanAffordAdditional(scope,read,b,492),"accepted unpaid order still reserves its share of a common purse");
var pending=new C.Snapshot(C.Version,a.Offer,a.Porter,id.ToString("N"),0,90,C.Stage.InTransit,null,
    new("depotA","native_storage","town",1));
var load=a with {Phase=B.Stage.InTransit,Physical=pending};
Check(B.Next(scope,read,1,load with {Consent=Guid.NewGuid()}) is null,"no new approval on the same saved order");
Check(B.Next(scope,read,1,load with {Physical=pending with {Tick=a.PickupDeadline}}) is null,"expired custody fails closed");
Check(B.Next(scope,read,1,load with {Physical=pending with {Origin=pending.Origin! with {Site="depotB"}}}) is null,"another depot cannot supply this same order");
var physical=B.Next(scope,read,1,load)!;
Check(physical.Revision==2&&physical.Orders.Single()==load&&B.Next(scope,physical,2,load) is null,"exact order enters custody once");
var payment=new C.NativePayment(a.Offer,a.Porter,94,1000,754,0,246);
var paid=load with {Phase=B.Stage.Paid,Physical=pending with {Status=C.Stage.Paid,Paid=payment,Tick=94,Revision=1}};
Check(B.Next(scope,read,1,paid) is null,"no paid shortcut from acceptance before physical custody");
var stalePaid=paid with {Physical=paid.Physical! with {Paid=payment with {Tick=pending.Tick-1}}};
Check(B.Next(scope,physical,2,stalePaid) is null,"stale receipt must not pay a physical order before it entered custody");
var sameTickPaid=paid with {Physical=paid.Physical! with {Paid=payment with {Tick=pending.Tick}}};
Check(B.Next(scope,physical,2,sameTickPaid) is not null,"native receipt can settle in the same tick as physical pickup");
var predatesAcceptance=paid with {Physical=paid.Physical! with {Paid=payment with {Tick=a.AcceptedAt-1}}};
Check(B.Encode(scope,new B.Snapshot(1,scope.Lineage,scope.Buyer,3,[predatesAcceptance])) is null,
      "archived paid row with a receipt predating acceptance must not encode");
var finished=B.Next(scope,physical,2,paid)!;
var reopened=B.Decode(scope,B.Encode(scope,finished)!)!;
Check(reopened.Orders.Single().Phase==B.Stage.Paid&&B.Next(scope,reopened,3,paid) is null,"terminal receipt rejects a second settlement");
Check(F.Match(stamp,scope.Lineage,0,B.Encode(scope,genesis)!)==F.Check.InFlightOrMismatch,"old sidecar must not match current acceptance");
Check(F.Match(F.InFlight(scope.Lineage,1),scope.Lineage,1,bytes)==F.Check.InFlightOrMismatch,"unfinished acceptance marker refuses recovery");
Check(F.Match(stamp,scope.Lineage,1,[])==F.Check.InFlightOrMismatch,"missing journal is not virgin when a saved fence exists");
Console.WriteLine($"PRE_PICKUP_COLD_END cases={n} pass=True nativeGame=False");

