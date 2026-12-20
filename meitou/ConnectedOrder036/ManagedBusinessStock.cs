using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only authoritative physical estimate for one already authorized
/// business. A recognized native row and a native receipt are separate.
internal static class ManagedBusinessStock
{
    internal sealed record Authority(string Business,string CounterKey,string OwnerRecord,
                                     IReadOnlyList<string> WarehouseSites,IReadOnlyList<string> EscrowSites);
    internal sealed record Answer(bool Attested,OfferCatalog.Result? Stock,string Reason);
    internal static Answer Read(World w,Authority rights)
    {
        static Answer Fail(string reason)=>new(false,null,reason);
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||
           string.IsNullOrWhiteSpace(rights.Business)||string.IsNullOrWhiteSpace(rights.CounterKey)||
           string.IsNullOrWhiteSpace(rights.OwnerRecord)||rights.WarehouseSites.Count is <1 or >64||
           rights.EscrowSites.Count>64||
           rights.WarehouseSites.Concat(rights.EscrowSites).Any(string.IsNullOrWhiteSpace)||
           rights.WarehouseSites.Concat(rights.EscrowSites).Distinct(StringComparer.Ordinal).Count()!=rights.WarehouseSites.Count+rights.EscrowSites.Count||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)
            return Fail("no exact single-seat business authority or known active zone");
        var squads=w.Squads.All.Where(x=>x.Shop?.Building==rights.CounterKey).Take(2).ToArray();
        if(squads.Length!=1||squads[0].Shop is not {} shop||p.FactionId(squads[0].Faction)!=rights.OwnerRecord||
           shop.Containers.Count is <1 or >1024)return Fail("native seller, owner or fixtures unknown");
        var head=squads[0];
        if(!w.Characters.TryResolveNext(head.Leader,out int leader)||
           w.Characters.Cold(leader) is not {IsPlayer:false,Medical:{Dead:false},IsImprisoned:false} seller||
           seller.Faction!=head.Faction||!w.Characters.IsAlive(head.Leader)||
           !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[leader].Position.X,w.Characters.Next[leader].Position.Z)))
            return Fail("seller is not the active legal owner");
        var stocks=new List<OfferCatalog.Source>();
        var objects=new HashSet<Inventory>(ReferenceEqualityComparer.Instance) { shop.Stock };
        var fixtureKeys=shop.Containers.ToHashSet(StringComparer.Ordinal);
        if(fixtureKeys.Count!=shop.Containers.Count)return Fail("duplicated native fixture key");
        foreach(string key in shop.Containers)
        {
            if(w.Fixtures.Find(key) is not {Contents:{} g} f||!objects.Add(g)||
               (f.Owner>=0&&p.FactionId(f.Owner)!=rights.OwnerRecord)||
               !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z)))return Fail("physical counter not independently attested");
            stocks.Add(new(rights.Business,"fixture:"+key,OfferCatalog.Kind.Shelf,true,true,g.Items.ToArray()));
        }
        foreach(string key in rights.WarehouseSites.Concat(rights.EscrowSites))
        {
            bool escrow=rights.EscrowSites.Contains(key,StringComparer.Ordinal);
            if(fixtureKeys.Contains(key)||w.Buildings.Find(key) is not {Complete:true,Destroyed:false} site||
               p.FactionId(site.Owner)!=rights.OwnerRecord||!active.Contains(site.Zone)||
               w.Machines.Find(key) is not {Data.IsStorage:true,Storage:{} g,ShopStock:false}||!objects.Add(g))
               return Fail("warehouse outside active authority or aliased");
            // Do not infer access rights to another faction's stock or present an
            // unknown count as zero. Escrow cannot become merchandise here.
            stocks.Add(new(rights.Business,"site:"+key,escrow?OfferCatalog.Kind.Reserved:OfferCatalog.Kind.Depot,
                true,true,escrow?[]:g.Items.ToArray()));
        }
        if(stocks.Where(x=>x.Kind!=OfferCatalog.Kind.Reserved).SelectMany(x=>x.Items)
                  .Any(x=>string.IsNullOrWhiteSpace(x.Record)||p.Items.Info(x.Record) is null))
            return Fail("effective game item definition unresolved");
        // Read original rows synchronously so unsupported native metadata
        // cannot disappear before validation. Only detached, attested offer
        // patterns escape this invocation; never return a live inventory row.
        var result=OfferCatalog.Read(rights.Business,stocks);
        return new(result.Available,result,result.Reason);
    }
}
