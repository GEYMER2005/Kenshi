using System;
using System.IO;using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single-order pilot host. The logical quote enters only through a separately
/// attested configured seat/confirmation; this is not a scalable order registry.
internal sealed class FencedNativeCheckout : IModSaveData
{
    readonly PreparedNativeCarriedSettlement.Authority authority;
    readonly CarriedCheckoutEnvelope.Offer original;
    readonly PreparedNativeCarriedSettlement settlement=new();
    readonly PreparedNativeCargoReturn returns=new();
    readonly PreparedCustodyJournal journal;
    readonly string empty;
    internal FencedNativeCheckout(PreparedNativeCarriedSettlement.Authority a,CarriedCheckoutEnvelope.Offer approved)
    {
       authority=a with {Warehouses=a.Warehouses?.ToArray()};original=approved;empty="verified-empty:"+approved.Order.ToString("N");
       journal=new(a.ExactSaveFolder,a.Lineage,approved.Buyer,Valid);
    }
    static string? Payload(CarriedCheckoutEnvelope.Snapshot value)
       =>CarriedCheckoutEnvelope.Encode(value) is {} bytes?Convert.ToBase64String(bytes):null;
    CarriedCheckoutEnvelope.Snapshot? Decode(PreparedCustodyJournal.State stored)
    {
       if(stored.Payload.Length>17_000)return null;
       try{
          byte[] bytes=Convert.FromBase64String(stored.Payload);
          var body=CarriedCheckoutEnvelope.Decode(bytes,original);
          return body is not null&&Payload(body)==stored.Payload?body:null;
       }catch(FormatException){return null;}
    }
    bool Valid(PreparedCustodyJournal.State state)
    {
       if(state.Revision==0)return state.Payload==empty;
       if(Decode(state) is not {} body||body.Origin is not {} depot||authority.Warehouses is not {} keys||
          !System.Linq.Enumerable.Contains(keys,depot.Site,StringComparer.Ordinal))return false;
       return state.Revision==1&&body.Status==CarriedCheckoutEnvelope.Stage.InTransit&&body.Revision==0||
              state.Revision==2&&(body.Status is CarriedCheckoutEnvelope.Stage.Paid or CarriedCheckoutEnvelope.Stage.Returned)&&body.Revision==1;
    }
    bool SameScope(PreparedNativeCarriedSettlement.Authority candidate) =>
       candidate.ExactSaveFolder==authority.ExactSaveFolder&&candidate.Lineage==authority.Lineage&&candidate.Business==authority.Business&&
       candidate.Counter==authority.Counter&&candidate.Owner==authority.Owner&&candidate.Warehouses is {} keys&&authority.Warehouses is {} known&&
       keys.Count==known.Count&&keys.Order(StringComparer.Ordinal).SequenceEqual(known.Order(StringComparer.Ordinal),StringComparer.Ordinal);
    static bool SerialSolo(World world)=>world.Characters.Phase==TablePhase.SlowWorld&&world.Settings.Server is null&&!world.PerPlayerVendorCats;
    PreparedCustodyJournal.State State(long revision,string payload)=>new(1,authority.Lineage,original.Buyer,revision,payload);
    internal PreparedCustodyJournal.Phase Phase=>journal.Current;
    internal bool Enroll(World world,bool independentlyProvenFreshQaSlot)
        =>independentlyProvenFreshQaSlot&&SerialSolo(world)&&!NativeCustodyScan.OtherLive(world,PreparedNativeCarriedSettlement.CustodyNamespace,original.Order.ToString("N"))&&
          journal.TryEnrollVirgin(world,State(0,empty),true);
    internal CarriedCheckoutEnvelope.Snapshot? Inspect(World world)=>journal.BoundSnapshot(world) is {Revision:>0} value?Decode(value):null;
    internal PreparedNativeCarriedReservation.Result PickUp(World world,PreparedNativeCarriedReservation reservation,
         PreparedNativeCarriedReservation.Terms terms,long tick,bool exactlyAuthorized)
    {
       if(!exactlyAuthorized||!SerialSolo(world)||terms.TaggedOffer!=original||!SameScope(terms.Business)||
          journal.BoundSnapshot(world) is not {Revision:0})return new(PreparedNativeCarriedReservation.Outcome.Invalid,null);
       terms=terms with {Business=authority,QuotedUnmarkedVariant=terms.QuotedUnmarkedVariant.Copy()};
       var plan=reservation.Preview(terms,tick,true);
       if(plan.Physical is not {} predicted||plan.Outcome!=PreparedNativeCarriedReservation.Outcome.Prepared||Payload(predicted) is not {} payload)return plan;
       PreparedNativeCarriedReservation.Result native=new(PreparedNativeCarriedReservation.Outcome.Invalid,null);
       bool done=journal.TryApply(world,0,State(1,payload),()=>{
          native=reservation.TryLoad(terms,tick,true);
          return native is {Outcome:PreparedNativeCarriedReservation.Outcome.Reserved}&&native.Physical==predicted?
             PreparedCustodyJournal.ApplyResult.Committed:PreparedCustodyJournal.ApplyResult.Reconcile;
       });
       return done?native:new(PreparedNativeCarriedReservation.Outcome.Invalid,null);
    }
    internal PreparedNativeCarriedSettlement.Resolution Settle(World world,long logicalTick,bool independentlyVerifiedCustody)
    {
       if(!independentlyVerifiedCustody||!SerialSolo(world)||Inspect(world) is not {Status:CarriedCheckoutEnvelope.Stage.InTransit} carried||
          CarriedCheckoutEnvelope.Encode(carried) is not {} prior)
          return new(NativeDeliverySettlement.Outcome.Refused,null);
       var plan=settlement.Preview(world,authority,original,prior,logicalTick,true);
       if(plan is not {Outcome:NativeDeliverySettlement.Outcome.Prepared,Final:{} predicted}||Payload(predicted) is not {} payload)return plan;
       PreparedNativeCarriedSettlement.Resolution native=new(NativeDeliverySettlement.Outcome.Refused,null);
       bool done=journal.TryApply(world,1,State(2,payload),()=>{
          native=settlement.TryDeliver(world,authority,original,prior,logicalTick,true);
          return native is {Outcome:NativeDeliverySettlement.Outcome.Paid,MustReconcile:false}&&native.Final==predicted?
            PreparedCustodyJournal.ApplyResult.Committed:PreparedCustodyJournal.ApplyResult.Reconcile;
       });
       return done?native:new(NativeDeliverySettlement.Outcome.Refused,null,null,MustReconcile:true);
    }
    internal PreparedNativeCargoReturn.Answer Return(World world,long logicalTick,bool independentlyAuthorizedUnpaidReturn)
    {
       PreparedNativeCargoReturn.Answer Refused()=>new(PreparedNativeCargoReturn.Outcome.Refused);
       if(!independentlyAuthorizedUnpaidReturn||!SerialSolo(world)||
          Inspect(world) is not {Status:CarriedCheckoutEnvelope.Stage.InTransit,Origin:{} origin} carried||
          CarriedCheckoutEnvelope.Encode(carried) is not {} prior)return Refused();
       var plan=returns.Preview(world,authority,origin.Site,original,prior,logicalTick,true);
       if(plan is not {Status:PreparedNativeCargoReturn.Outcome.Prepared, Final:{} predicted, Result:{} expected}||
          Payload(predicted) is not {} payload)return plan;
       var native=Refused();
       // The journal establishes HOLD before the real return. Only release the
       // ledger slot after the native receipt exactly matches the prepared one.
       var money=world.Player.Money;
       bool done=journal.TryApply(world,1,State(2,payload),()=>{
          native=returns.TryReturn(world,authority,origin.Site,original,prior,logicalTick,true);
          return native is {Status:PreparedNativeCargoReturn.Outcome.Returned}&&
              native.Final==predicted&&native.Result==expected&&world.Player.Money==money
             ?PreparedCustodyJournal.ApplyResult.Committed:PreparedCustodyJournal.ApplyResult.Reconcile;
       });
       return done?native:new(PreparedNativeCargoReturn.Outcome.Reconcile);
    }
    public void Read(Stream from)=>journal.Read(from);
    public void Write(Stream to)=>journal.Write(to);
}
