
using System;
using System.Collections.Immutable;
using P=LivingEconomyBridge.ConnectedOrder.ScopedProcurementPlan;
using Bill=LivingEconomyBridge.ConnectedOrder.ProcurementBillPlan;
static void T(string x,bool ok){if(!ok)throw new Exception(x);Console.WriteLine("PASS "+x);}
var d=new P.Destination("lineage","named-save","site-5","owner","storage-live","sku","exact-variant");
var m=new P.Mount(d,new object(),new object()); var s=P.Start(m)!;
var o=new P.Observation(d,1,100,m,new(10,2),[],true);
P.Book Put(P.Book st,P.Observation sample)=>P.CompareAndSwap(st,P.Publish(st,st.Revision,sample)!)!;
var opened=Put(s,o);
Bill.NativeBid Bid(string lot,int units=4,string variant="exact-variant",long valid=200,long cats=30,string firm="seller")
  =>new(Guid.NewGuid(),firm,lot,"sku",variant,units,cats,90,valid,true,true);
P.Result Ask(P.Book b,int target=12,long time=100,long pay=100,Bill.NativeBid[]? bids=null,Guid? claim=null)=>
    P.Ask(b,b.Revision,time,target,pay,bids??[Bid("source-lot")],claim??Guid.NewGuid());
P.Book Accept(P.Book b,P.Result p)=>P.CompareAndSwap(b,p.Proposal!)!;
var a=Ask(opened);
T("known on hand is stock, held for others excluded, no source changes",a is {Status:P.Outcome.PlannedOnly,ActualOnHand:10,IncomingSeparate:0,PlannedUnits:4});
T("wrong plan revision refused",P.Ask(opened,0,100,12,100,[Bid("a")],Guid.NewGuid()).Status==P.Outcome.Invalid);
T("only exact mounted instance can publish",P.Publish(s,0,o with{Mounted=m with{NativeInventory=new object()}})==null);
T("different world instance cannot publish",P.Publish(s,0,o with{Mounted=m with{NativeWorld=new object()}})==null);
T("older observation serial or tick refused",P.Publish(opened,opened.Revision,o with{Serial=2,Tick=99})==null&&P.Publish(opened,opened.Revision,o with{Serial=1,Tick=101})==null);
T("same exact sample cannot be published twice",P.Publish(opened,opened.Revision,o)==null);
T("paused old physical sample isn't reusable",Ask(opened,time:101).Status==P.Outcome.StaleOrUnknownStock);
foreach(var foreign in new[]{d with{Lineage="foreign"},d with{NamedSave="other-slot"},d with{NativeSite="site-6"},d with{Owner="other-faction"},d with{StorageKey="decoy"},d with{Record="different-sku"},d with{ExactVariant="same-SKU-wrong-variant"}})
    T("wrong destination dimension "+foreign,P.Publish(s,0,o with{Destination=foreign})==null);
var unmounted=Put(opened,o with{Serial=2,Tick=101,Mounted=null,Live=null});
T("unmounted stale known last10 not live stock or zero",unmounted.LastLive?.Live?.OnHand==10&&Ask(unmounted,time:101) is {Status:P.Outcome.StaleOrUnknownStock,ActualOnHand:null});
T("contradictory physical and unmounted snapshot refused",P.Publish(s,0,o with{Mounted=null})==null);
T("invalid held field refused",P.Publish(s,0,o with{Live=new(1,2)})==null);
var z=Put(s,o with{Live=new(0,0)});
T("physical zero differs from unknown",Ask(z,target:4) is {Status:P.Outcome.PlannedOnly,ActualOnHand:0});

var i=new P.InboundLot(Guid.NewGuid(),"physical-cargo",42,d,4,true,true);
var allCovered=Put(s,o with{ActiveIncoming=[i]});
T("fully covered deficit does not dispatch or show incoming as physical",Ask(allCovered) is {Status:P.Outcome.CoveredByActiveIncoming,ActualOnHand:10,IncomingSeparate:4,Proposal:null});
var partial=Put(s,o with{ActiveIncoming=[i with{Remaining=1}]});
T("partial incoming reduces only further planning target",Ask(partial,bids:[Bid("new-physical",3)]) is {Status:P.Outcome.PlannedOnly,ActualOnHand:10,IncomingSeparate:1,PlannedUnits:3});
T("incoming lot cannot also be offered as a fresh source",Ask(partial,bids:[Bid(i.PhysicalLot,3)]).Status==P.Outcome.QuoteCannotFill);
T("unknown incoming registry blocks even if physical stock known",Ask(Put(s,o with{IncomingRegisterComplete=false})).Status==P.Outcome.UnknownIncoming);
T("duplicate incoming physical lot denied rather than double coverage",Ask(Put(s,o with{ActiveIncoming=[i,i with{Order=Guid.NewGuid()}]})).Status==P.Outcome.UnknownIncoming);
T("foreign incoming warehouse cannot be credited",Ask(Put(s,o with{ActiveIncoming=[i with{Destination=d with{NativeSite="other"}}]})).Status==P.Outcome.UnknownIncoming);
T("future cargo reference requires native physical witness",Ask(Put(s,o with{ActiveIncoming=[i with{PhysicalCargoWitnessed=false}]})).Status==P.Outcome.UnknownIncoming);
T("stored cargo without exact known archive held",Ask(Put(s,o with{ActiveIncoming=[i with{LiveOrExactOwnedArchive=false}]})).Status==P.Outcome.UnknownIncoming);
T("cold neighboring alias quoted twice across sellers refused",Ask(opened,bids:[Bid("duplicate",2),Bid("duplicate",2,firm:"other")]).Status==P.Outcome.QuoteCannotFill);
T("wrong variant from same record refused",Ask(opened,bids:[Bid("wrong",variant:"another")]).Status==P.Outcome.QuoteCannotFill);
T("stale native quote refused",Ask(opened,bids:[Bid("old",valid:100)]).Status==P.Outcome.QuoteCannotFill);
T("pure affordability does not spend and reports budget insufficiency",Ask(opened,pay:10).Status==P.Outcome.QuoteOverBudget);
var b=Accept(opened,a);
T("two distinct competing proposals cannot both claim the same observation",Ask(opened).Proposal is {} a2&&P.CompareAndSwap(b,a2)==null);
T("only one optimistic proposal against same book reference can install",P.CompareAndSwap(b,a.Proposal!)==null);
T("similar value copy cannot act as exact revision object",P.CompareAndSwap(opened with {},a.Proposal!)==null);
T("current pending claim suppresses another plan",Ask(b).Status==P.Outcome.ActivePlan);
T("fresh physical observation still honors unresolved prior planned claim",Ask(Put(b,o with{Serial=2,Tick=101}),time:101).Status==P.Outcome.ActivePlan);

var c=b.Planned!;
var ev=new P.CloseEvidence(Guid.NewGuid(),c.Id,d,101,2,P.End.MateriallyDeposited,
    [new("source-lot",4,42,true,true)],true);
T("deposit cannot terminate on earlier mount/sample",P.Close(b,b.Revision,ev)==null);
var later=Put(b,o with{Serial=2,Tick=101,Live=new(14,2)});
T("exact destination, prior planned lot and newer physically sampled receipt close",P.Close(later,later.Revision,ev) is {} proposal&&
    P.CompareAndSwap(later,proposal)?.Planned is null);
T("unauthenticated receipt doesn't release plan",P.Close(later,later.Revision,ev with{ExactAuthoritativeEvent=false})==null);
T("balance in another destination never closes",P.Close(later,later.Revision,ev with{Destination=d with{Owner="other"}})==null);
T("native unresolved carrier cannot count as close",P.Close(later,later.Revision,ev with{Lots=[new("source-lot",4,0,true,true)]})==null);
T("already selected receipt cannot be installed against old state",P.Close(later,0,ev)==null);
T("same SKU wrong physical lot can't settle",P.Close(later,later.Revision,ev with{Lots=[new("other-lot",4,42,true,true)]})==null);
T("partially lost lot not treated as full lot closure",P.Close(later,later.Revision,ev with{Lots=[new("source-lot",3,42,true,true)]})==null);

var loss=ev with{End=P.End.ConfirmedLoss,ObservationSerial=1};
T("mere absence or no native receipts is not positive loss",P.Close(b,b.Revision,loss with{Lots=[new("source-lot",4,42,true,false)]})==null);
var goodsStillMoving=Put(b,o with{Serial=2,Tick=102,ActiveIncoming=[i with{Order=c.Id}]});
T("loss evidence cannot contradict witnessed incoming cargo of same claim",P.Close(goodsStillMoving,goodsStillMoving.Revision,loss with{ObservationSerial=2,Tick=102})==null);
T("old loss evidence cannot close after later observation tick",P.Close(later,later.Revision,loss with{ObservationSerial=2,Tick=100})==null);
var released=P.CompareAndSwap(b,P.Close(b,b.Revision,loss)!)!;
T("explicit full loss closes without reusing stale physical view",released.Planned is null&&Ask(released).Status==P.Outcome.ReusedObservation);
T("same claimed GUID can't open different receipt after loss",Ask(Put(released,o with{Serial=2,Tick=102}),time:102,claim:c.Id).Status==P.Outcome.Invalid);
T("new live and unique claim plan can follow independently established loss",Ask(Put(released,o with{Serial=2,Tick=102}),time:102).Status==P.Outcome.PlannedOnly);
Console.WriteLine("M08_PROCUREMENT_STRUCTURAL only pure model and incoming separate; no bindings, currency, actors, source writes or dispatch");
