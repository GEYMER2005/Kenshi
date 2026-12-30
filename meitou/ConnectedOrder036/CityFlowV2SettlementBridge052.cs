#if LEB_PHYSICAL_RECEIPT_AUDIT && LEB_CITY_FLOW_V2
using Meitou.Simulation;
using LivingEconomyBridge.Meitou;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only typed same-world issuing witness is allowed to authorize independently settled physical delivery.
/// Not registered, mounted or wired to a price hook. No generated native trade callback.
internal static class CityFlowV2SettlementBridge052
{
    internal static CityFlowV2.Decision Apply(CityFlowV2 sink,World actual,NativeEconomySettlementReceipt052 issuer,
        NativeEconomySettlementReceipt052.Receipt receipt)
    {
        double seconds=actual.GameHours*3600.0;
        if(!issuer.IsIssuingWorld(actual)||!double.IsFinite(seconds)||seconds<0||seconds>=long.MaxValue||
            receipt.Total<=0||receipt.Units<=0||receipt.UnitPrice<=0||receipt.UnitPrice>long.MaxValue/receipt.Units||
            receipt.Total!=receipt.UnitPrice*receipt.Units)return CityFlowV2.Decision.Refused;
        var now=new CityFlowV2.Clock(actual.Tick,(long)Math.Floor(seconds));
        if(receipt.NativeTick!=now.NativeTick||receipt.LogicalTick!=now.LogicalSeconds)return CityFlowV2.Decision.Refused;
        return sink.Leb(actual,now,new(receipt.Lineage,receipt.Order,receipt.ReceiptId,receipt.JournalRevision,now,
            receipt.Town,receipt.Record,receipt.Units,receipt.Total),()=>issuer.TakeForIndependentEconomy(receipt));
    }
}
#endif
