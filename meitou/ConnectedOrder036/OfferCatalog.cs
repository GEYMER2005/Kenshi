using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation.Items;
namespace LivingEconomyBridge.ConnectedOrder;

/// Counts visible offers without editing native Trader stock. A native shelf row
/// still needs an independently bound current token; this code never creates one.
internal static class OfferCatalog
{
    internal enum Kind { Shelf, Depot, Reserved }
    internal sealed record Source(string Business,string PhysicalKey,Kind Kind,bool Attested,bool Complete,IReadOnlyList<ItemInstance> Items);
    internal sealed record Offer(ItemInstance Variant,long Shelf,long Depot)
    {
        internal long Available=>Shelf+Depot;
        internal bool WarehouseOnly=>Shelf==0&&Depot>0;
    }
    internal sealed record Result(bool Available,IReadOnlyList<Offer> Rows,int Omitted,string Reason);
    sealed class Counted(ItemInstance pattern)
    {
        internal ItemInstance Pattern=>pattern;
        internal long Shelf,Depot;
    }

    internal static Result Read(string business,IReadOnlyList<Source> all)
    {
        if(string.IsNullOrWhiteSpace(business))return new(false,[],0,"business unknown");
        var scoped=all.Where(s=>string.Equals(s.Business,business,StringComparison.Ordinal)).ToArray();
        if(scoped.Length==0)return new(false,[],0,"no verified physical stores");
        if(scoped.Any(x=>string.IsNullOrWhiteSpace(x.PhysicalKey)||!Enum.IsDefined(x.Kind))||
            scoped.Select(x=>x.PhysicalKey).Distinct(StringComparer.Ordinal).Count()!=scoped.Length)
            return new(false,[],0,"physically aliased or unknown store");
        var visible=scoped.Where(s=>s.Kind!=Kind.Reserved).ToArray();
        if(visible.Length==0||visible.Any(x=>!x.Attested||!x.Complete))
            return new(false,[],0,"unknown physical or legal availability; use native view");
        var candidates=new Dictionary<string,List<Counted>>(StringComparer.Ordinal);int omitted=0;
        foreach(var source in visible)
        foreach(var lot in source.Items)
        {
            if(!PlainGoodsIdentity.Eligible(lot)||lot.Mark!=StolenMark.None){omitted++;continue;}
            if(!candidates.TryGetValue(lot.Record,out var list))candidates.Add(lot.Record,list=[]);
            var row=list.FirstOrDefault(x=>PlainGoodsIdentity.CanCompare(x.Pattern,lot));
            if(row is null){
                if(PlainGoodsIdentity.CopyExact(lot) is not {} detached){omitted++;continue;}
                row=new(detached);list.Add(row);
            }
            if(source.Kind==Kind.Shelf)row.Shelf+=lot.Quantity;else row.Depot+=lot.Quantity;
        }
        var rows=candidates.OrderBy(p=>p.Key,StringComparer.Ordinal).SelectMany(p=>p.Value)
          .Select(x=>new Offer(x.Pattern,x.Shelf,x.Depot)).ToArray();
        return new(true,rows,omitted,"physical quantities only; native authority/price and trigger are separate");
    }
}
