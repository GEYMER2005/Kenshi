using System;
using System.Linq;
using Meitou.Simulation;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only bridge between the native warehouse quote and the exact durable
/// row accepted by FencedBusinessTransactions. It neither owns an inventory
/// nor starts a job. Register the native UI and isolated pilot explicitly.
internal static class PreparedNativeQuoteBinding
{
    internal sealed record Bound(WarehouseConsentBridge.Quote Prompt,
        BusinessCustodyEnvelope.Row Pending,WarehouseOnlyQuote.Offer Frozen);

    internal static Bound? Prepare(World world,BusinessCustodyEnvelope.Scope scope,
        ManagedBusinessStock.Authority rights,WarehouseOnlyQuote.Offer physical,Guid rowToken,
        long rowRevision,ulong porter,long logicalNow,long pickupDeadline)
    {
       if(rowToken==Guid.Empty||rowRevision<0||logicalNow<0||pickupDeadline<=logicalNow||
          pickupDeadline-logicalNow>100_000||physical.Id==Guid.Empty||physical.Units is <=0 or >4096||
          physical.Unit is <=0 or >1_000_000||physical.Unit*physical.Units!=physical.Total||
          rights.WarehouseSites.Count!=1||scope.Buyer==0||physical.BuyerStable!=scope.Buyer||
          physical.SellerStable==0||porter==0||porter==scope.Buyer||porter==physical.SellerStable||
          !physical.BaseNativePricingOnly||
          scope.VerifiedBusinesses.Where(b=>b.Business==physical.Business&&b.Counter==physical.CounterKey&&
             b.Owner==rights.OwnerRecord&&b.Seller==physical.SellerStable&&b.Depot==rights.WarehouseSites[0]).Take(2).Count()!=1||
          !WarehouseOnlyQuote.StillAuthorized(world,rights,physical,physical.WindowEpoch,true))return null;

       // Tag only a private copy. That gives the prompt the same exact lot
       // identity later checked by the native reservation, including charge.
       if(physical.Variant.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace) is {Length:>0})return null;
       if(PlainGoodsIdentity.CopyExact(physical.Variant) is not {} detached)return null;
       var frozen=physical with {Variant=detached};
       if(ClaimedVariant(frozen) is not {Length:>0 and <=4096} identity)return null;
       var window=new WarehouseConsentBridge.Session(scope.Lineage,frozen.Business,frozen.CounterKey,
          frozen.BuyerStable,frozen.SellerStable,0,frozen.WindowEpoch);
       var prompt=new WarehouseConsentBridge.Quote(window,rowToken,rowRevision,frozen.Id,identity,
          frozen.Units,frozen.Unit,frozen.Deadline);
       var offer=new CarriedCheckoutEnvelope.Offer(frozen.Id,scope.Lineage,frozen.Business,frozen.CounterKey,
          rights.OwnerRecord,frozen.SellerStable,frozen.BuyerStable,
          FormattableString.Invariant($"native-base:{frozen.WindowEpoch}:{rowRevision}:{frozen.Deadline}"),
          frozen.Variant.Record,identity,frozen.Units,frozen.Unit);
       // Consent is absent until the actual native modal replies. Never
       // persist Pending as-is or use it to withdraw physical stock.
       var candidate=new BusinessCustodyEnvelope.Row(offer,porter,rights.WarehouseSites[0],Guid.Empty,
          logicalNow,pickupDeadline,BusinessCustodyEnvelope.Stage.Accepted,null);
       return new(prompt,candidate,frozen);
    }

    static string? ClaimedVariant(WarehouseOnlyQuote.Offer frozen)
    {
       var tagged=frozen.Variant.Copy();
       tagged.SetTag(PreparedNativeCarriedSettlement.CustodyNamespace,frozen.Id.ToString("N"));
       return PreparedNativeCarriedSettlement.Variant(tagged);
    }

    internal static BusinessCustodyEnvelope.Row? VerifyReply(World world,BusinessCustodyEnvelope.Scope scope,
        ManagedBusinessStock.Authority rights,Bound binding,WarehouseConsentBridge.Acknowledgement accepted,
        long currentWindowEpoch,long currentStockRevision,long logicalNow)
    {
       if(accepted.Issued.Request!=binding.Prompt||currentStockRevision!=binding.Prompt.RowRevision||
          currentWindowEpoch!=binding.Prompt.Window.WindowEpoch||logicalNow<binding.Pending.AcceptedAt||
          logicalNow>=binding.Pending.PickupDeadline||rights.OwnerRecord!=binding.Pending.Offer.Owner||
          rights.WarehouseSites.Count!=1||rights.WarehouseSites[0]!=binding.Pending.OriginalDepot||
          binding.Frozen.Variant.Record!=binding.Pending.Offer.Record||
          ClaimedVariant(binding.Frozen)!=binding.Prompt.Variant||
          !WarehouseOnlyQuote.StillAuthorized(world,rights,binding.Frozen,currentWindowEpoch,true))return null;
       var row=binding.Pending with {Consent=accepted.Issued.Nonce,AcceptedAt=logicalNow};
       return ExactBusinessConsent.Matches(scope,row,accepted,world.Tick,logicalNow)?row:null;
    }
}
