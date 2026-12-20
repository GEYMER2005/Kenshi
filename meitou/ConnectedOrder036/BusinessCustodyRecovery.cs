using System;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Builds a read-only candidate for one completed native payment when the
/// sidecar still holds its prior in-transit state. Only the exact native
/// completed digest authenticates this candidate, never observed balances.
internal static class BusinessCustodyRecovery
{
    internal sealed record NativePaidWitness(int Schema,string Lineage,ulong Buyer,long BeforeRevision,long AfterRevision,
        Guid Order,ulong ActualCarrier,long LogicalTick,long BuyerBefore,long BuyerAfter,long SellerBefore,long SellerAfter);
    internal static BusinessCustodyEnvelope.Snapshot? PreviewPaid(
        BusinessCustodyEnvelope.Scope authority,BusinessCustodyEnvelope.Snapshot older,NativePaidWitness witness,
        Func<BusinessCustodyEnvelope.Snapshot,bool> matchesIndependentNativeCommittedDigest)
    {
       if(witness is not {Schema:1}||witness.Lineage!=authority.Lineage||witness.Buyer!=authority.Buyer||
          witness.Order==Guid.Empty||witness.BeforeRevision<0||witness.BeforeRevision==long.MaxValue||
          witness.AfterRevision!=witness.BeforeRevision+1||older.Revision!=witness.BeforeRevision||
          BusinessCustodyEnvelope.Encode(authority,older) is null)return null;
       var r=older.Orders.SingleOrDefault(x=>x.Offer.Order==witness.Order);
       if(r is not {Phase:BusinessCustodyEnvelope.Stage.InTransit,Physical:{} carried}||
          carried.Carrier!=witness.ActualCarrier||witness.LogicalTick<carried.Tick)return null;
       var native=new CarriedCheckoutEnvelope.NativePayment(r.Offer,carried.Carrier,witness.LogicalTick,
          witness.BuyerBefore,witness.BuyerAfter,witness.SellerBefore,witness.SellerAfter);
       if(CarriedCheckoutEnvelope.Close(carried,native,witness.LogicalTick) is not {} finished)return null;
       var called=BusinessCustodyEnvelope.Next(authority,older,witness.BeforeRevision,
           r with {Phase=BusinessCustodyEnvelope.Stage.Paid,Physical=finished});
       if(called is null||called.Revision!=witness.AfterRevision)return null;
       try{return matchesIndependentNativeCommittedDigest(called)?called:null;}
       catch(Exception e)when(e is InvalidOperationException or ArgumentException or FormatException){return null;}
    }
}
