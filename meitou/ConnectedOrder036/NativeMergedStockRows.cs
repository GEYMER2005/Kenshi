using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Convert one exact physical variant into one detached, informational native
/// row badge. A recycled integer index, item name or partial variant is not proof.
internal static class NativeMergedStockRows
{
    internal sealed record Badge(TradeItemView NativeRow,long Shelf,long Depot);
    static string Text(string? x)=>x??"";
    internal static bool Match(TradeItemView projected,ItemInstance item)
        => projected.Record==item.Record&&projected.Material==item.MaterialId&&
            projected.Quantity==item.Quantity&&projected.Quantity>0&&
            projected.Section==item.Section&&projected.X==item.X&&projected.Y==item.Y&&
            projected.Quality==item.Quality&&projected.Level==item.Level&&projected.Rotated==item.Rotated&&
            projected.Charges==item.Charges&&projected.MaxCharges==item.MaxCharges&&
            Text(projected.Company)==Text(item.CompanyId)&&Text(projected.Colour)==Text(item.ColourId)&&
            Text(projected.ModTag)==Text(item.ModTag)&&Text(projected.Tags)==Text(item.Tags)&&
            !projected.Stolen&&!projected.Buyback&&!projected.Container&&!projected.Unique&&projected.Lock is null&&
            string.IsNullOrEmpty(item.Tags)&&item.Mark==StolenMark.None;
    internal sealed record Family(TradeItemView[] NativeRows,OfferCatalog.Offer Physical);
    static IReadOnlyList<Family> Families(TradeView window,Shop shop,OfferCatalog.Result catalog)
    {
        if(window.Stock.Count>2048||shop.Stock.Items.Count>2048||
           window.Stock.Any(x=>x.Index<0||x.Index>=shop.Stock.Items.Count)||
           window.Stock.Select(x=>x.Index).Distinct().Count()!=window.Stock.Count)return [];
        var groups=window.Stock.ToLookup(x=>(x.Record,x.Material));
        var offers=catalog.Rows.ToLookup(x=>(x.Variant.Record,x.Variant.MaterialId));
        var answer=new List<Family>();
        foreach(var group in offers)
        {
            // Different physical variants in the same row family are not interchangeable.
            if(group.Take(2).ToArray() is not [var offer]||offer.Shelf<=0||offer.Depot<0||
                offer.Shelf>long.MaxValue-offer.Depot||!string.IsNullOrEmpty(offer.Variant.Tags))continue;
            var rows=groups[group.Key].OrderBy(x=>x.Index).ToArray();
            if(rows.Length==0)continue;
            long projected=0;
            foreach(var row in rows)
            {
                var physical=shop.Stock.Items[row.Index];
                if(!Match(row,physical)||!PlainGoodsIdentity.CanCompare(physical,offer.Variant))
                { projected=-1;break; }
                projected+=row.Quantity;
            }
            if(projected!=offer.Shelf)continue;
            answer.Add(new(rows,offer));
        }
        return answer;
    }
    internal static IReadOnlyList<Badge> Read(TradeView w,Shop shop,OfferCatalog.Result catalog)
        =>Array.AsReadOnly(Families(w,shop,catalog).Where(x=>x.Physical.Depot>0).
             Select(x=>new Badge(x.NativeRows[0] with {},x.Physical.Shelf,x.Physical.Depot)).
             OrderBy(x=>x.NativeRow.Index).Take(32).ToArray());

    internal sealed record WitnessRow(TradeItemView NativeRow,string Variant,long Shelf,long Depot);
    internal static IReadOnlyList<WitnessRow> ShelfRows(TradeView w,Shop shop,OfferCatalog.Result catalog)
    {
       var result=new List<WitnessRow>();
       foreach(var group in Families(w,shop,catalog)){
         if(PreparedNativeCarriedSettlement.Variant(group.Physical.Variant) is not {Length:>0 and <=4096} variant)continue;
         foreach(var row in group.NativeRows)result.Add(new(row with {},variant,group.Physical.Shelf,group.Physical.Depot));
       }
       return Array.AsReadOnly(result.OrderBy(x=>x.NativeRow.Index).Take(256).ToArray());
    }
}