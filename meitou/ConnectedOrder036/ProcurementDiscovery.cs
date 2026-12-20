using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Resolves potential suppliers for real destination storage, without purchasing,
/// granting depot permissions, reserving stock or stating that a road is navigable.
internal static class ProcurementDiscovery
{
    internal sealed record Need(string Destination,string ExpectedOwner,string Item,int Quantity,long MaxCats);
    internal sealed record Offer(string Counter,string Fixture,string Owner,int Units,long NativeBaseTotal,float Distance,ItemInstance Lot);
    internal sealed record Result(bool DestinationMatched,IReadOnlyList<Offer> Offers,string Reason);
    internal static Result Scan(World w, Need n)
    {
        if(string.IsNullOrWhiteSpace(n.Destination)||string.IsNullOrWhiteSpace(n.ExpectedOwner)||
           string.IsNullOrWhiteSpace(n.Item)||n.Quantity is <=0 or >128||n.MaxCats<0)return new(false,[],"invalid request");
        if(w.SystemOf<PopulationSystem>()?.Data is not {} data||w.SystemOf<TradeSystem>() is not {} trade||
           w.Buildings.Find(n.Destination) is not {Complete:true,Destroyed:false} site||
           data.FactionId(site.Owner)!=n.ExpectedOwner||w.ActiveZones?.Contains(site.Zone)!=true||
           w.Machines.Find(n.Destination) is not {Data.IsStorage:true,Storage:{}} target||
           data.Items.Info(n.Item) is null)return new(false,[],"native destination/owner/item unresolved");
        var market=trade.Market(w);
        var offers=new List<Offer>();
        foreach(var business in w.Squads.All.Where(x=>x.Shop is {Building:{Length:>0}}).GroupBy(x=>x.Shop!.Building,StringComparer.Ordinal))
        {
            var name=business.Key;
            if(string.IsNullOrWhiteSpace(name))continue;
            var actors=business.Where(s=>!s.Leader.IsNone&&w.Characters.TryResolveNext(s.Leader,out var i)&&
                w.Characters.Cold(i) is {IsPlayer:false,Medical:{Dead:false},InCombat:false} operatorState&&
                operatorState.Faction==s.Faction).Take(2).ToArray();
            if(actors.Length!=1||actors[0].Shop is not {} shop||shop.Containers.Count is <=0 or >1024)continue;
            var seller=actors[0];
            var merchantOwner=data.FactionId(seller.Faction);
            if(string.IsNullOrEmpty(merchantOwner))continue;
            var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance) {target.Storage!,shop.Stock};
            var sources=new List<(string Key,Inventory Grid,Vector3 Position)>();
            bool complete=true;
            foreach(string k in shop.Containers)
            {
                if(w.Fixtures.Find(k) is not {Contents:{}} f||!seen.Add(f.Contents!)||
                   w.ActiveZones?.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))!=true)
                {complete=false;break;}
                sources.Add((k,f.Contents!,f.Position));
            }
            if(!complete)continue;
            foreach(var (key,grid,point) in sources)
            {
                float distance=Vector3.Distance(point,site.Position);
                if(!float.IsFinite(distance))continue;
                foreach(var physical in grid.Items.Where(x=>x.Record==n.Item&&PlainGoodsIdentity.Eligible(x)&&x.Mark==StolenMark.None))
                {
                    if(!target.Data.TakesByHand(physical.Record,physical.Type))continue;
                    int units=Math.Min(n.Quantity,physical.Quantity);
                    var quoteLot=physical.WithQuantity(units);
                    long total=market.StackPrice(quoteLot,false,shop.Terms,seller.Faction);
                    if(total<=0||total>n.MaxCats)continue;
                    var loose=target.Storage!.Copy();
                    long Held(Inventory candidate)=>candidate.All().Where(x=>PlainGoodsIdentity.CanCompare(physical,x)).Sum(x=>(long)x.Quantity);
                    long before=Held(loose);
                    if(!loose.Add(quoteLot.Copy())||Held(loose)-before!=units)continue;
                    offers.Add(new(name,key,merchantOwner,units,total,distance,physical.Copy()));
                }
            }
        }
        var best=offers.OrderByDescending(x=>x.Units).ThenBy(x=>x.NativeBaseTotal).ThenBy(x=>x.Distance)
           .ThenBy(x=>x.Counter,StringComparer.Ordinal).ThenBy(x=>x.Fixture,StringComparer.Ordinal).ToArray();
        return new(true,best,"base quotes only; explicit trading and hauling rights still required");
    }
}
