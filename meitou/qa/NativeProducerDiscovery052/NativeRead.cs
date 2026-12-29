using System;
using System.Linq;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LebProducerDiscovery052;
public static class NativeRead
{
    // Permit is the caller's exact selection, not authorization. Does not create TownWork or resolve nearest alternatives.
    public static Discovery.Pair? Observe(World w,Discovery.Scope scope,string sourceBuildingKey,string recipientBuildingKey)
    {
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||sourceBuildingKey==recipientBuildingKey||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||
           p.Sites.Where(t=>t.InstanceId==scope.Town).Take(2).ToArray() is not [var t]||
           p.FactionOfSite(t.Index) is not (>=0 and var owner)||p.FactionId(owner)!=scope.Owner||
           t.Buildings.Where(x=>x.Key==sourceBuildingKey).Take(2).ToArray() is not [var source]||
           t.Buildings.Where(x=>x.Key==recipientBuildingKey).Take(2).ToArray() is not [var recipient]||
           source.IsShop||recipient.IsShop||w.Fixtures.IsDestroyed(source)||w.Fixtures.IsDestroyed(recipient)||
           p.LevelOwnerOf(source,owner)!=owner||p.LevelOwnerOf(recipient,owner)!=owner||
           ProductionSystem.TownWorkOf(w,source) is not {} a||ProductionSystem.TownWorkOf(w,recipient) is not {} b||
           a.Site!=scope.Source||b.Site!=scope.Recipient||a.Output is not {} product||a.Storage is not null||b.Storage is not null)
            return null;
        bool Loaded(Machine m)
        {
            if(!float.IsFinite(m.Position.X)||!float.IsFinite(m.Position.Y)||!float.IsFinite(m.Position.Z))return false;
            var z=WorldLayout.ZoneOf(m.Position.X,m.Position.Z);
            return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&
                   w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(m.Position.X,m.Position.Z);
        }
        var allowed=b.FillOrder.ToArray();
        string sku=product.Recipe.Item;
        Discovery.Output output=new(sku,product.Count,product.Recipe.Capacity);
        var slots=b.Inputs.Select((x,i)=>new Discovery.Input(x,i,x.Item,x.Rate,x.Recipe.Capacity,x.Count,x.StrayCount,
            x.Level,x.FillRoom,allowed.Any(s=>ReferenceEquals(s,x)),x.Takes(sku))).ToArray();
        return Discovery.Find(scope,[
            new(a,scope.Town,scope.Owner,a.Site,a.Data.Id,Loaded(a),output,[]),
            new(b,scope.Town,scope.Owner,b.Site,b.Data.Id,Loaded(b),b.Output is {} o?new(o.Recipe.Item,o.Count,o.Recipe.Capacity):null,slots)
        ],w.Tick,w.Machines.Version);
    }
}
