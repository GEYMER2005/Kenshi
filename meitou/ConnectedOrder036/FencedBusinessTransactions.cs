using System;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.ConnectedOrder;

/// Serial transactions for explicitly enrolled pilot businesses. UI and scheduling
/// are external; an unsupported or unbound scope never generates stock or orders.
internal sealed class FencedBusinessTransactions : IModSaveData
{
    readonly BusinessCustodyEnvelope.Scope scope;
    readonly string save;
    readonly PreparedCustodyJournal journal;
    readonly PreparedNativeCarriedSettlement settlement=new();
    readonly PreparedNativeCargoReturn returns=new();
    internal FencedBusinessTransactions(string exactSave,BusinessCustodyEnvelope.Scope authorized)
    {
       save=exactSave;
       scope=authorized with {VerifiedBusinesses=authorized.VerifiedBusinesses.ToArray()};
       journal=new(exactSave,scope.Lineage,scope.Buyer,Valid);
    }
    static bool Serial(World world)=>world.Characters.Phase==TablePhase.SlowWorld&&world.Settings.Server is null&&!world.PerPlayerVendorCats;
    bool Valid(PreparedCustodyJournal.State x)=>Reveal(x) is { } snapshot&&snapshot.Revision==x.Revision;
    BusinessCustodyEnvelope.Snapshot? Reveal(PreparedCustodyJournal.State shadow)
    {
       if(shadow.Payload is not {Length:>0 and <=96_000})return null;
       try{
           var body=Convert.FromBase64String(shadow.Payload);
           return Convert.ToBase64String(body)==shadow.Payload?BusinessCustodyEnvelope.Decode(scope,body):null;
       }catch(FormatException){return null;}
    }
    PreparedCustodyJournal.State? Seal(BusinessCustodyEnvelope.Snapshot draft)
    {
       var body=BusinessCustodyEnvelope.Encode(scope,draft);
       return body is {Length:<=70_000}?new(1,draft.Lineage,draft.Buyer,draft.Revision,Convert.ToBase64String(body)):null;
    }
    internal BusinessCustodyEnvelope.Snapshot? ReadBound(World world)=>journal.BoundSnapshot(world) is {} s?Reveal(s):null;
    internal PreparedCustodyJournal.Phase Phase=>journal.Current;
    internal bool EnrollVirgin(World world,bool independentlyAuditedEmptySave)
        =>Serial(world)&&independentlyAuditedEmptySave&&Seal(new(1,scope.Lineage,scope.Buyer,0,[])) is {} start&&journal.TryEnrollVirgin(world,start,true);
    PreparedNativeCarriedSettlement.Authority Rights(BusinessCustodyEnvelope.Row r)=>
        new(save,scope.Lineage,r.Offer.Business,r.Offer.Counter,r.Offer.Owner,[r.OriginalDepot]);
    internal bool Accept(World world,BusinessCustodyEnvelope.Row queued,WarehouseConsentBridge.Acknowledgement confirmed,
            long logicalNow,bool independentlyVerifiedCurrentNativeQuote)
    {
       if(!Serial(world)||!independentlyVerifiedCurrentNativeQuote||
          !ExactBusinessConsent.Matches(scope,queued,confirmed,world.Tick,logicalNow)||ReadBound(world) is not {} current||
          !BusinessCustodyEnvelope.CanAffordAdditional(scope,current,queued,world.Player.Money)||
          BusinessCustodyEnvelope.Next(scope,current,current.Revision,queued) is not {} next||Seal(next) is not {} staged)return false;
       // Acceptance consumes a UI authorization but is not a native stock or wallet mutation.
       return journal.TryApply(world,current.Revision,staged,()=>PreparedCustodyJournal.ApplyResult.Committed);
    }
    internal PreparedNativeCarriedReservation.Outcome PickUp(World world,PreparedNativeCarriedReservation reservation,Guid id,
            global::Meitou.Simulation.Items.ItemInstance unmarkedActualVariant,long logicalNow)
    {
       const PreparedNativeCarriedReservation.Outcome Refused=PreparedNativeCarriedReservation.Outcome.Invalid;
       if(!Serial(world)||ReadBound(world) is not {} current||
          current.Orders.SingleOrDefault(x=>x.Offer.Order==id) is not {Phase:BusinessCustodyEnvelope.Stage.Accepted} row)return Refused;
       var terms=new PreparedNativeCarriedReservation.Terms(Rights(row),row.OriginalDepot,row.Offer,
           unmarkedActualVariant.Copy(),row.Porter,row.AcceptedAt,row.PickupDeadline);
       var planned=reservation.Preview(terms,logicalNow,true);
       if(planned is not {Outcome:PreparedNativeCarriedReservation.Outcome.Prepared,Physical:{} expected})return planned.Outcome;
       var candidate=row with {Phase=BusinessCustodyEnvelope.Stage.InTransit,Physical=expected};
       if(BusinessCustodyEnvelope.Next(scope,current,current.Revision,candidate) is not {} next||Seal(next) is not {} after)return Refused;
       return journal.TryApply(world,current.Revision,after,()=>{
          var actual=reservation.TryLoad(terms,logicalNow,true);
          return actual is {Outcome:PreparedNativeCarriedReservation.Outcome.Reserved}&&actual.Physical==expected?
             PreparedCustodyJournal.ApplyResult.Committed:PreparedCustodyJournal.ApplyResult.Reconcile;
       })?PreparedNativeCarriedReservation.Outcome.Reserved:Refused;
    }
    internal NativeDeliverySettlement.Outcome Settle(World world,Guid id,long logicalNow,bool witnessedExpectedPhysicalSource)
    {
       if(!Serial(world)||!witnessedExpectedPhysicalSource||ReadBound(world) is not {} current||
          current.Orders.SingleOrDefault(x=>x.Offer.Order==id) is not {Phase:BusinessCustodyEnvelope.Stage.InTransit,Physical:{} pending} row||
          CarriedCheckoutEnvelope.Encode(pending) is not {} pendingBytes)return NativeDeliverySettlement.Outcome.Refused;
       var a=Rights(row);
       var planned=settlement.Preview(world,a,row.Offer,pendingBytes,logicalNow,true);
       if(planned is not {Outcome:NativeDeliverySettlement.Outcome.Prepared,Final:{} expected})return planned.Outcome;
       var candidate=row with {Phase=BusinessCustodyEnvelope.Stage.Paid,Physical=expected};
       if(BusinessCustodyEnvelope.Next(scope,current,current.Revision,candidate) is not {} next||Seal(next) is not {} after)
           return NativeDeliverySettlement.Outcome.Refused;
       return journal.TryApply(world,current.Revision,after,()=>{
          var actual=settlement.TryDeliver(world,a,row.Offer,pendingBytes,logicalNow,true);
          return actual is {Outcome:NativeDeliverySettlement.Outcome.Paid,MustReconcile:false}&&actual.Final==expected?
             PreparedCustodyJournal.ApplyResult.Committed:PreparedCustodyJournal.ApplyResult.Reconcile;
       })?NativeDeliverySettlement.Outcome.Paid:NativeDeliverySettlement.Outcome.Refused;
    }
    internal PreparedNativeCargoReturn.Outcome ReturnCarried(World world,Guid id,long logicalNow,
        bool independentlyValidCancellationAndSamePhysicalClaim)
    {
       const PreparedNativeCargoReturn.Outcome Refused=PreparedNativeCargoReturn.Outcome.Refused;
       if(!Serial(world)||!independentlyValidCancellationAndSamePhysicalClaim||ReadBound(world) is not {} current||
          current.Orders.SingleOrDefault(x=>x.Offer.Order==id) is not
              {Phase:BusinessCustodyEnvelope.Stage.InTransit,Physical:{} pending} row||
          CarriedCheckoutEnvelope.Encode(pending) is not {} bytes)return Refused;
       var a=Rights(row);
       var planned=returns.Preview(world,a,row.OriginalDepot,row.Offer,bytes,logicalNow,true);
       if(planned is not {Status:PreparedNativeCargoReturn.Outcome.Prepared,Final:{} expected,Result:{} expectedReceipt})
          return planned.Status;
       var candidate=row with {Phase=BusinessCustodyEnvelope.Stage.Returned,Physical=expected};
       if(BusinessCustodyEnvelope.Next(scope,current,current.Revision,candidate) is not {} next||Seal(next) is not {} after)
          return Refused;
       long wallet=world.Player.Money;
       return journal.TryApply(world,current.Revision,after,()=>{
          var actual=returns.TryReturn(world,a,row.OriginalDepot,row.Offer,bytes,logicalNow,true);
          return actual is {Status:PreparedNativeCargoReturn.Outcome.Returned}&&actual.Final==expected&&
                 actual.Result==expectedReceipt&&world.Player.Money==wallet
             ?PreparedCustodyJournal.ApplyResult.Committed:PreparedCustodyJournal.ApplyResult.Reconcile;
       })?PreparedNativeCargoReturn.Outcome.Returned:PreparedNativeCargoReturn.Outcome.Reconcile;
    }

    internal bool VoidUnpicked(World world,Guid id,bool independentlyValidExpiryOrCancellation)
    {
       if(!Serial(world)||!independentlyValidExpiryOrCancellation||ReadBound(world) is not {} current||
          current.Orders.SingleOrDefault(x=>x.Offer.Order==id) is not {Phase:BusinessCustodyEnvelope.Stage.Accepted} row||
          NativeCustodyScan.OtherLive(world,PreparedNativeCarriedSettlement.CustodyNamespace,id.ToString("N"))||
          BusinessCustodyEnvelope.Next(scope,current,current.Revision,row with{Phase=BusinessCustodyEnvelope.Stage.Voided}) is not {} next||
          Seal(next) is not {} after)return false;
       return journal.TryApply(world,current.Revision,after,()=>PreparedCustodyJournal.ApplyResult.Committed);
    }
    public void Read(Stream from)=>journal.Read(from);
    public void Write(Stream to)=>journal.Write(to);
}
