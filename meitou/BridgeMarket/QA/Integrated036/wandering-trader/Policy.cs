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
