using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Trading;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Qa;

/// Source-only exact endpoint adapter. No mod entry or transaction mount.
/// Returns detached metadata and never exposes a mutable grid/fixture.
internal static class AuthoredDepotResolver052
{
    internal sealed record Snapshot(AuthoredDepotAuthority Authority,int NativeOwner,Vector3 Position,int EntryCount,
        string SidecarKey,string InteriorKey);
    internal sealed record Result(Snapshot? Endpoint,DepotRejection Rejection);

    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static Result Fail(DepotRejection r)=>new(null,r);

    internal static Result Read(World w,AuthoredDepotAuthority a,string business,string lineage)
    {
        if(!a.Bound(business,lineage,w.Start.SaveFolder)||w.Settings.Server is not null||w.Players.Seats.Count!=1||
           w.Players.Seats[0].Held is not null)return Fail(DepotRejection.Authority);

        if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
           p.Sites.Where(t=>t.InstanceId==a.TownInstance).Take(2).ToArray() is not [{ } town]||
           town.Record.Id!=a.TownRecord)return Fail(DepotRejection.Town);
        int owner=p.FactionOfSite(town.Index);
        if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=a.Owner)return Fail(DepotRejection.Town);
        bool Parent(TownBuilding? b)=>b is not null&&(a.ParentAlias(b.Key)||a.ParentAlias(b.RuntimeKey));
        var candidates=p.Sites.SelectMany(t=>t.Buildings.Where(Parent).Select(b=>(Town:t.Index,Building:b)))
            .Take(2).ToArray();
        if(candidates is not [{ } candidate]||candidate.Town!=town.Index)return Fail(DepotRejection.Parent);
        var parent=candidate.Building;
        if(parent.BuildingId!=a.ParentRecord||parent.OwnerFactionId!=a.Owner||
           p.LevelOwnerOf(parent,owner)!=owner||parent.InteriorLayout!=a.InteriorLayout||
           !parent.HasInterior||parent.CanHouse||parent.IsShop||!string.IsNullOrEmpty(parent.ResidentsTemplate)||
           parent.Destroyed||parent.LevelDestroyed||w.Fixtures.IsDestroyed(parent)||
           !Finite(parent.Position)||parent.Position.X!=a.ParentX||parent.Position.Z!=a.ParentZ)
            return Fail(DepotRejection.Parent);
        var zone=WorldLayout.ZoneOf(parent.Position.X,parent.Position.Z);
        if(zone.ToString()!=a.Zone||w.ActiveZones?.Contains(zone)!=true||w.LoadedZones?.Contains(zone)!=true||
           w.RequestedZones?.Contains(zone)!=true)return Fail(DepotRejection.Zone);

        if(parent.LayoutBuildings.Where(x=>a.FixtureAlias(x.Id)).Take(2).ToArray() is not [{ } child]||
           parent.Fixtures.Where(x=>a.FixtureAlias(x.Id)).Take(2).ToArray() is not [{ } declared]||
           child.RecordId!=a.FixtureRecord||declared.RecordId!=a.FixtureRecord||
           declared.HoldsShopStock||declared.SellsToShoppers||
           declared.StorageWidth!=a.Width||declared.StorageHeight!=a.Height)
            return Fail(DepotRejection.Declaration);
        var found=w.Fixtures.OfBuilding(a.Parent).Concat(w.Fixtures.OfBuilding(a.ParentKey))
           .Concat(new[]{w.Fixtures.Find(a.FixtureKey),w.Fixtures.Find(a.BareFixtureKey)}.OfType<Fixture>())
           .Where(x=>a.FixtureAlias(x.Id)).Distinct(ReferenceEqualityComparer.Instance).Take(2).ToArray();
        if(found is not [Fixture fixture]||fixture.Contents is not {} grid||
           fixture.RecordId!=a.FixtureRecord||fixture.Owner!=owner||fixture.Lock?.EffectivelyLocked==true||
           fixture.Floor is not {} floor||!a.ParentAlias(floor.Building)||
           ContainerSave.KeyOf(fixture,parent.Key)!=a.ContainerKey)
            return Fail(DepotRejection.LiveFixture);
        // Reject platform or inferred interiors. Floor and navigation must agree
        // on this exact parent rather than merely both being non-null.
        if(!Finite(child.Position)||!Finite(declared.Position)||!Finite(fixture.Position))return Fail(DepotRejection.Geometry);
        var interior=w.Walkability.InteriorNear(fixture.Position,1f);
        if(!a.ParentAlias(interior)||interior is null||
           w.Walkability.AwaitsMesh(fixture.Position.X,fixture.Position.Z)||
           WorldLayout.ZoneOf(fixture.Position.X,fixture.Position.Z)!=zone||
           Vector3.DistanceSquared(fixture.Position,child.Position)>1f||
           Vector3.DistanceSquared(fixture.Position,declared.Position)>1f)
            return Fail(DepotRejection.Geometry);

        bool ShopAlias(Shop? shop)=>shop is not null&&(a.ParentAlias(shop.Building)||ReferenceEquals(shop.Stock,grid)||
            shop.Containers.Any(id=>a.FixtureAlias(id)||ReferenceEquals(w.Fixtures.Find(id)?.Contents,grid)));
        if(w.Squads.All.Any(s=>Parent(s.HomeBuilding)||a.ParentAlias(s.AssignedHome))||
           w.Platoons.All.Any(g=>g.Stored is {} s&&Parent(s.HomeBuilding)))return Fail(DepotRejection.HomeAlias);
        if(w.Squads.All.Any(s=>ShopAlias(s.Shop))||w.Platoons.All.Any(g=>ShopAlias(g.Stored?.Shop)))
            return Fail(DepotRejection.ShopAlias);
        if(w.Fixtures.All.Any(f=>!ReferenceEquals(fixture,f)&&ReferenceEquals(f.Contents,grid)))
            return Fail(DepotRejection.OtherFixture);
        if(w.Machines.All.Any(m=>a.ParentAlias(m.Site)||a.FixtureAlias(m.Site)||
           m.Site=="townwork:"+a.ParentKey||m.Site=="townwork:"+a.FixtureKey||ReferenceEquals(m.Storage,grid)))
            return Fail(DepotRejection.MachineAlias);
        return new(new(a,owner,fixture.Position,grid.Items.Count,a.ContainerKey,interior),DepotRejection.None);
    }
}
