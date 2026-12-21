using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Exact private-store licences. Shared municipal inventory needs an explicit common
/// stock/reservation authority; it must not be offered twice via private-store licences.
internal static class CatalogScopeSet {
 internal static bool Valid(IReadOnlyCollection<ManagedBusinessStock.Authority> scopes){
   if(scopes.Count is <1 or >32)return false;
   var counters=new HashSet<string>(StringComparer.Ordinal);
   var businesses=new HashSet<string>(StringComparer.Ordinal);
   foreach(var row in scopes)
     if(!counters.Add(row.CounterKey)||!businesses.Add(row.Business))return false;
   var physical=new HashSet<string>(StringComparer.Ordinal);
   foreach(var row in scopes)
     foreach(var site in row.WarehouseSites.Concat(row.EscrowSites))
       if(counters.Contains(site)||!physical.Add(site))return false;
   return true;
 }

 internal static bool NoKnownLiveAlias(World world,Shop current,ManagedBusinessStock.Authority rights,
                                        IEnumerable<ManagedBusinessStock.Authority> licences){
   if(current.Containers.Count>1024)return false;
   var actual=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
   AddCurrent(current.Stock);
   foreach(var key in current.Containers)AddCurrent(world.Fixtures.Find(key)?.Contents);
   foreach(var key in rights.WarehouseSites.Concat(rights.EscrowSites))AddCurrent(world.Machines.Find(key)?.Storage);
   var activeScopes=licences.Where(x=>x.CounterKey!=rights.CounterKey).ToArray();
   if(activeScopes.Length==0)return true;
   foreach(var other in activeScopes)
      foreach(var key in other.WarehouseSites.Concat(other.EscrowSites))
         if(Alias(world.Machines.Find(key)?.Storage))return false;
   var otherCounters=activeScopes.Select(x=>x.CounterKey).ToHashSet(StringComparer.Ordinal);
   foreach(var squad in world.Squads.All){
      var shop=squad.Shop;
      if(shop?.Building is not {} counter||!otherCounters.Contains(counter))continue;
      if(shop.Containers.Count>1024||Alias(shop.Stock)||shop.Containers.Any(key=>Alias(world.Fixtures.Find(key)?.Contents)))return false;
   }
   return true;
   void AddCurrent(Inventory? grid){if(grid is not null)actual.Add(grid);}
   bool Alias(Inventory? grid)=>grid is not null&&actual.Contains(grid);
 }
}
