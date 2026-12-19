using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

// All or nothing. The caller has already checked rights, serial execution and current shop reach.
internal static class PhysicalBasket036
{
    internal static LocalPurchaseResult TryBuy(IReadOnlyList<(Inventory Grid,ItemInstance Lot,long Price)> offered,
        Inventory cargo,int units,long quote,bool ceiling,ref long buyer,ref long seller)
    {
        if(units<=0 || quote<=0 || buyer<0 || seller<0 || offered.Count==0 ||
           offered.Any(o=>ReferenceEquals(o.Grid,cargo) || o.Lot.Quantity<=0 || !VanillaPriceScope.Contains(o.Lot.Record)) ||
           offered.Select(o=>o.Lot).Distinct(ReferenceEqualityComparer.Instance).Count()!=offered.Count)
            return LocalPurchaseResult.MissingOrAmbiguousLot;

        var plan=new List<(Inventory Grid,ItemInstance Lot,int Quantity)>();
        int remaining=units;
        long cost=0;
        var dry=cargo.Copy();
        foreach(var offer in offered.Where(o=>o.Price>0 && (ceiling?o.Price<=quote:o.Price==quote)).OrderBy(o=>o.Price))
        {
            int take=Math.Min(remaining,offer.Lot.Quantity);
            if(take>(buyer-cost)/offer.Price)return LocalPurchaseResult.InsufficientFunds;
            long part=take*offer.Price;
            if(part>long.MaxValue-seller-cost)return LocalPurchaseResult.InsufficientFunds;
            var probe=offer.Lot.Copy();probe.Quantity=take;probe.Section="main";
            if(!dry.Add(probe))return LocalPurchaseResult.SettlementRejected;
            plan.Add((offer.Grid,offer.Lot,take));
            cost+=part;
            if((remaining-=take)==0)break;
        }
        if(remaining!=0)return LocalPurchaseResult.QuoteChanged;

        var backups=plan.Select(x=>x.Grid).Append(cargo).Distinct<Inventory>(ReferenceEqualityComparer.Instance)
            .Select(g=>(Live:g,Stored:g.Copy())).ToArray();
        foreach(var row in plan)
        {
            if(InventoryTransfer.TryMove(row.Grid,row.Lot,cargo,row.Quantity))continue;
            foreach(var x in backups){x.Live.Items.Clear();x.Live.Items.AddRange(x.Stored.Items);}
            return LocalPurchaseResult.SettlementRejected;
        }
        buyer-=cost;seller+=cost;
        return LocalPurchaseResult.Delivered;
    }
}
