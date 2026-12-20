using System;
using System.Collections.Generic;

namespace LivingEconomyBridge.Trading;

internal readonly record struct WanderingOffer(Guid Visit,string Template,ulong Vendor,string Variant,long UnitPrice,
    int PhysicalUnits,bool NativeSpawned,bool LeadAlive,bool MobileShop,bool TradeAllowed,bool StockVerified,bool IsOurPaidFreight);
internal readonly record struct WarehousePurchaseNeed(string Warehouse,string Variant,long Revision,int Deficit,int Fits,
    long Funds,long MaxUnitPrice,bool StockkeeperVerifiedNow);
internal readonly record struct WanderingPurchaseIntent(Guid Visit,ulong Vendor,string Warehouse,string Variant,long WarehouseRevision,
    int Units,long UnitPrice,long MaximumPayment);

// Merely identifies eligible native offers. It never births, restocks, reroutes, reserves, pays or moves a caravan.
internal static class WanderingPurchasePolicy
{
    static readonly HashSet<string> ConfirmedTemplates=new(StringComparer.Ordinal)
    {
        "53572-Faction Caravans.mod","53573-Faction Caravans.mod","1535108-Faction Caravans.mod",
        "53576-Faction Caravans.mod","53577-Faction Caravans.mod","55169-Wandering Squads_Traders.mod"
    };
    internal static bool TryPlan(WanderingOffer offer,WarehousePurchaseNeed need,out WanderingPurchaseIntent intent)
    {
        intent=default;
        if(offer.Visit==Guid.Empty||offer.Vendor==0||string.IsNullOrWhiteSpace(offer.Template)||
           !ConfirmedTemplates.Contains(offer.Template)||!offer.NativeSpawned||!offer.LeadAlive||!offer.MobileShop||
           !offer.TradeAllowed||!offer.StockVerified||offer.IsOurPaidFreight||offer.PhysicalUnits<=0||
           offer.UnitPrice<=0||offer.UnitPrice>need.MaxUnitPrice||string.IsNullOrWhiteSpace(offer.Variant)||
           string.IsNullOrWhiteSpace(need.Warehouse)||need.Revision<0||!need.StockkeeperVerifiedNow||
           need.Deficit<=0||need.Fits<=0||need.Funds<offer.UnitPrice||
           !StringComparer.Ordinal.Equals(need.Variant,offer.Variant))return false;
        int n=(int)Math.Min(Math.Min(need.Fits,Math.Min(need.Deficit,offer.PhysicalUnits)),need.Funds/offer.UnitPrice);
        if(n<=0)return false;
        intent=new(offer.Visit,offer.Vendor,need.Warehouse,need.Variant,need.Revision,n,offer.UnitPrice,n*offer.UnitPrice);
        return true;
    }
}
internal sealed class WarehouseVisitLease
{
    readonly string warehouse;
    readonly object gate=new();
    WanderingPurchaseIntent? pending;
    long minRevision;
    internal WarehouseVisitLease(string warehouse,long initialRevision)
    {
        if(string.IsNullOrWhiteSpace(warehouse)||initialRevision<0)throw new ArgumentException("Verify warehouse and revision");
        this.warehouse=warehouse;minRevision=initialRevision;
    }
    internal bool TryBegin(WanderingOffer offer,WarehousePurchaseNeed need,out WanderingPurchaseIntent intent)
    {
        intent=default;
        lock(gate)
        {
            if(pending is not null||need.Revision!=minRevision||!StringComparer.Ordinal.Equals(need.Warehouse,warehouse)||
               !WanderingPurchasePolicy.TryPlan(offer,need,out intent))return false;
            pending=intent;return true;
        }
    }
    internal bool CanStillAccept(WanderingPurchaseIntent expected,WanderingOffer fresh,WarehousePurchaseNeed freshNeed)
    {
        lock(gate)
            return pending==expected && freshNeed.Revision==minRevision &&
                WanderingPurchasePolicy.TryPlan(fresh,freshNeed,out var candidate) &&
                candidate.Visit==expected.Visit && candidate.Vendor==expected.Vendor && candidate.Variant==expected.Variant &&
                candidate.Warehouse==expected.Warehouse && candidate.WarehouseRevision==expected.WarehouseRevision &&
                candidate.UnitPrice==expected.UnitPrice && candidate.Units>=expected.Units;
    }
    // The adapter must serially prove the actual transfer/payment and persist this event with the inventory and purse commits.
    internal bool TryFinishObserved(WanderingPurchaseIntent expected,int accepted,long newWarehouseRevision)
    {
        lock(gate)
        {
            if(pending!=expected||accepted<=0||accepted>expected.Units||newWarehouseRevision<=minRevision)return false;
            pending=null; minRevision=newWarehouseRevision; return true;
        }
    }
    internal bool CancelBeforeHandoff(WanderingPurchaseIntent expected)
    {
        lock(gate){if(pending!=expected)return false;pending=null;return true;}
    }
}
