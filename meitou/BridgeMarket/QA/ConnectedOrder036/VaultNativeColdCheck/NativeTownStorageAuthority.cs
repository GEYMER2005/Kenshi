using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only authority for an explicitly designated native city storage object.
/// Does not create machines, take goods, open trade, or turn ordinary cupboards into vaults.
internal static class NativeTownStorageAuthority
{
    internal sealed record Scope(string SaveFolder,string Key,string Record,int TownSite,string Owner);
    internal sealed record Access(string Site,Vector3 Position,int Owner,Inventory Grid);
    internal static Access? Resolve(World world, Scope scope)
    {
        if(world.Settings.Server is not null||world.Players.Seats.Count!=1||
           string.IsNullOrWhiteSpace(scope.SaveFolder)||!Path.IsPathFullyQualified(scope.SaveFolder)||
           !string.Equals(scope.SaveFolder,world.Start.SaveFolder,StringComparison.OrdinalIgnoreCase)||
           string.IsNullOrWhiteSpace(scope.Key)||string.IsNullOrWhiteSpace(scope.Record)||
           string.IsNullOrWhiteSpace(scope.Owner)||scope.TownSite<0||
           world.SystemOf<PopulationSystem>()?.Data is not {} data||
           world.SystemOf<ProductionSystem>() is not {} production||world.ActiveZones is not {} active)
            return null;
        var town=data.Sites.SingleOrDefault(x=>x.Index==scope.TownSite);
        if(town is null)return null;
        int originalOwner=data.FactionOfSite(town.Index);
        if(originalOwner<0)return null;
        var keys=town.Buildings.Where(h=>!world.Fixtures.IsDestroyed(h)).SelectMany(h=>
            h.LayoutBuildings.Select(d=>(Key:d.Id,Record:d.RecordId,Pos:d.Position,Owner:data.LevelOwnerOf(h,originalOwner)))
            .Prepend((Key:h.Key,Record:h.BuildingId,Pos:h.Position,Owner:data.LevelOwnerOf(h,originalOwner))))
            .Where(x=>x.Key==scope.Key).Take(2).ToArray();
        if(keys.Length!=1||keys[0].Record!=scope.Record||
           data.FactionId(keys[0].Owner)!=scope.Owner)return null;
        var live=keys[0];
        if(!active.Contains(WorldLayout.ZoneOf(live.Pos.X,live.Pos.Z)))return null;
        string expected=ProductionSystem.TownWorkPrefix+scope.Key;
        if(production.OwnTownMachineOf(world,scope.Key,live.Owner)!=expected||
           world.Machines.Find(expected) is not {Data.IsStorage:true,ShopStock:false,Storage:{} grid} machine||
           machine.Data.Id!=scope.Record||Vector3.DistanceSquared(machine.Position,live.Pos)>0.25f)
            return null;
        return new(expected,live.Pos,live.Owner,grid);
    }
}
