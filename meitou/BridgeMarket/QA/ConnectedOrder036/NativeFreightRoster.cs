using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Data.Save;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only finds existing movable roaming leaders. No spawning, hiring, claiming
/// a native squad, drop geometry changes, or bypass of campaign duties.
internal static class NativeFreightRoster
{
    internal sealed record Carrier(int PlatoonId,CharacterId Leader,ulong StableLeader,string NativeOwner,
        Vector3 Position,int Members,bool HasMatchingCargo);
    internal sealed record MapLead(int PlatoonId,Vector2 Position,string State,int StoredMembers);
    internal sealed record Verdict(IReadOnlyList<Carrier> Eligible,int Nearby,int NotNativeRoaming,int NotFree,int NotResolved,string Note);

    internal static IReadOnlyList<MapLead> MapScout(World w,string authorizedOwner,Vector2 near,float radius)
    {
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||string.IsNullOrWhiteSpace(authorizedOwner)||
           !float.IsFinite(radius)||radius<=0||radius>64000||!float.IsFinite(near.X)||!float.IsFinite(near.Y)||
           w.SystemOf<PopulationSystem>()?.Data is not {} p)return [];
        return w.Platoons.All.Where(g=>p.FactionId(g.Faction)==authorizedOwner&&g.State!=PlatoonState.Loaded&&
              !g.Pinned&&!g.Held&&g.Campaign is null&&Vector2.DistanceSquared(g.Position,near)<=radius*radius)
            .OrderBy(g=>Vector2.DistanceSquared(g.Position,near)).Take(128)
            .Select(g=>new MapLead(g.Id,g.Position,g.State.ToString(),g.Stored?.Members.Count??0)).ToArray();
    }

    internal static Verdict Read(World w,string authorizedOwner,Vector3 pickup,float radius,ItemInstance sample)
    {
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||string.IsNullOrWhiteSpace(authorizedOwner)||
           !float.IsFinite(radius)||radius<=0||radius>25000||
           !float.IsFinite(pickup.X)||!float.IsFinite(pickup.Y)||!float.IsFinite(pickup.Z)||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} zones||
           !PlainGoodsIdentity.Eligible(sample))return new([],0,0,0,0,"unknown authorized source, scope or physical item");
        List<Carrier> result=[];
        int nearby=0,notNative=0,notFree=0,notResolved=0;
        var seen=new HashSet<int>();
        foreach(var squad in w.Squads.All)
        {
            if(p.FactionId(squad.Faction)!=authorizedOwner||squad.Leader.IsNone||!w.Characters.TryResolveNext(squad.Leader,out int leader))continue;
            var at=w.Characters.Next[leader].Position;
            if(Vector3.DistanceSquared(at,pickup)>radius*radius)continue;
            nearby++;
            if(squad.PlatoonId<0||w.Platoons.Find(squad.PlatoonId) is not {State:PlatoonState.Loaded} platoon||
               platoon.SquadId!=squad.Id||platoon.Faction!=squad.Faction||!seen.Add(platoon.Id))
            {notNative++;continue;}
            if(platoon.Campaign is not null||platoon.Pinned||platoon.Held||squad.Shop is not null||
               squad.Ai?.Contract is not null||!zones.Contains(WorldLayout.ZoneOf(at.X,at.Z)))
            {notFree++;continue;}
            if(w.Characters.Cold(leader) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                  Medical:{Dead:false,Incapacitated:false},Inventory:{} bag} c||
               !w.Characters.IsAlive(squad.Leader)||c.Faction!=squad.Faction||c.LastingId.Value==0||
               c.OrderQueue.Count!=0||c.Running?.Source.ToString() is "Job" or "Order"||!squad.Members.Contains(squad.Leader)||
               !c.Carrying.IsNone||!c.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,leader))
            {notResolved++;continue;}
            if(!bag.HasRoomFor(sample.WithQuantity(1))){notFree++;continue;}
            bool owns=bag.All().Any(i=>PlainGoodsIdentity.CanCompare(i,sample)&&i.Mark==StolenMark.None);
            result.Add(new(platoon.Id,squad.Leader,c.LastingId.Value,authorizedOwner,at,squad.Members.Count,owns));
        }
        return new(result.OrderBy(x=>Vector3.DistanceSquared(x.Position,pickup)).ThenBy(x=>x.StableLeader).ToArray(),
             nearby,notNative,notFree,notResolved,"qualification only; native payment, route control and receiver authorization not implied");
    }
}