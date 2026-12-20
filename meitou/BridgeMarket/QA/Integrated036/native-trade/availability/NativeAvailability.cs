using System;
using System.Collections.Generic;

namespace LivingEconomyBridge.Trading;

internal enum StockOrigin { PhysicalCounter, PhysicalShopBox, PhysicalWarehouse, RenderedMirror }

// Counts from one authoritative revision. Lot is a unique logical lineage ID, not a row index.
// ConfirmedOwned excludes a customer's contributed share. Reserved is a subset of ConfirmedOwned.
internal readonly record struct OwnedLot(string Lot,string Grid,string Variant,StockOrigin Origin,
    int Physical,int ConfirmedOwned,int Reserved);
internal readonly record struct Availability(long Immediate,long Warehouse,bool Complete);

internal static class NativeAvailability
{
    internal static bool TryCount(string variant,IReadOnlyList<OwnedLot> lots,bool allPhysicalSourcesKnown,out Availability result)
    {
        result=default;
        if(string.IsNullOrWhiteSpace(variant)||lots is null||lots.Count>20000)return false;
        long immediate=0,warehouse=0;
        var seen=new Dictionary<string,OwnedLot>(StringComparer.Ordinal);
        for(int i=0;i<lots.Count;i++)
        {
            var a=lots[i];
            if(a.Origin==StockOrigin.RenderedMirror)continue;
            if(string.IsNullOrWhiteSpace(a.Lot)||string.IsNullOrWhiteSpace(a.Grid)||string.IsNullOrWhiteSpace(a.Variant)||
               a.Physical<=0||a.ConfirmedOwned<0||a.ConfirmedOwned>a.Physical||a.Reserved<0||a.Reserved>a.ConfirmedOwned||
               a.Origin is not (StockOrigin.PhysicalCounter or StockOrigin.PhysicalShopBox or StockOrigin.PhysicalWarehouse))return false;
            if(seen.TryGetValue(a.Lot,out var other))
            {
                if(other!=a)return false; // conflicting copies (two grids, values or variants) cannot be trusted
                continue;
            }
            seen.Add(a.Lot,a);
            if(!StringComparer.Ordinal.Equals(a.Variant,variant))continue;
            var free=(long)a.ConfirmedOwned-a.Reserved;
            if(a.Origin==StockOrigin.PhysicalWarehouse)warehouse+=free;
            else immediate+=free;
        }
        // If a warehouse could not be verified, do not allow any supplemental order against a deceptively complete total.
        result=new(immediate,allPhysicalSourcesKnown?warehouse:0,allPhysicalSourcesKnown);
        return true;
    }
}
