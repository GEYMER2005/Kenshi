using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only qualification for a two-business native acceptance pilot.
/// Does not limit the eventual economy to two businesses or forbid a separately
/// engineered lawful shared warehouse. This pilot needs independent stores to
/// prove exact persistence, so aliases are intentionally refused.
internal static class TwoBusinessPilotIsolation
{
    // Purse identities are the actual owners of the authoritative mutable wallet
    // field (not value boxes). Inventory references are the original native
    // objects, not snapshots/copies. Resolve these in the same live tick.
    internal sealed record ObservedStock(string NativeKey,object InventoryReference);
    internal sealed record ObservedCounter(string Business,string Counter,string Owner,string Depot,
        ulong Seller,ulong Porter,object NativeSellerPurse,object NativeShopProjection,
        IReadOnlyList<ObservedStock> Shelf,ObservedStock Warehouse,bool SourceAttested);
    internal enum Gate { Ready, InvalidScope, UnknownNativeSource, SharedRole, SharedNativeSite, SharedNativeObject }
    internal static Gate Check(BusinessCustodyEnvelope.Scope scope,object? buyerPurse,
                               IReadOnlyList<ObservedCounter> observed)
    {
       if(scope.VerifiedBusinesses is not {Count:2}||observed is not {Count:2}||
          scope.Buyer==0||!Key(scope.Lineage))return Gate.InvalidScope;
       if(buyerPurse is null||observed.Any(x=>x is null||!x.SourceAttested||x.NativeSellerPurse is null||
          x.NativeShopProjection is null||x.Warehouse?.InventoryReference is null||
          x.Shelf is not {Count:>0 and <=1024}||x.Shelf.Any(a=>a?.InventoryReference is null)))
           return Gate.UnknownNativeSource;
       if(observed.Select(x=>x.Business).Distinct(StringComparer.Ordinal).Count()!=2||
          observed.Any(x=>!Key(x.Business)||!Key(x.Counter)||!Key(x.Owner)||!Key(x.Depot)||x.Warehouse.NativeKey!=x.Depot||
           !scope.VerifiedBusinesses.Any(b=>b is not null&&x.Business==b.Business&&x.Counter==b.Counter&&
              x.Owner==b.Owner&&x.Depot==b.Depot&&x.Seller==b.Seller)))return Gate.InvalidScope;
       var roles=new HashSet<ulong>{scope.Buyer};
       var sites=new HashSet<string>(StringComparer.Ordinal);
       var inventories=new HashSet<object>(ReferenceEqualityComparer.Instance){buyerPurse};
       foreach(var x in observed){
          if(x.Seller==0||x.Porter==0||!roles.Add(x.Seller)||!roles.Add(x.Porter))return Gate.SharedRole;
          if(!sites.Add(x.Counter)||!sites.Add(x.Depot))return Gate.SharedNativeSite;
          if(!inventories.Add(x.NativeSellerPurse)||!inventories.Add(x.NativeShopProjection)||
             !inventories.Add(x.Warehouse.InventoryReference))return Gate.SharedNativeObject;
          foreach(var stock in x.Shelf){
             if(!Key(stock.NativeKey)||!sites.Add(stock.NativeKey))return Gate.SharedNativeSite;
             if(!inventories.Add(stock.InventoryReference))return Gate.SharedNativeObject;
          }
       }
       return Gate.Ready;
    }
    static bool Key(string? x)=>x is {Length:>0 and <=512}&&x==x.Trim()&&!x.Any(char.IsControl);
}
