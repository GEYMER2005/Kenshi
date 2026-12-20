using System;
using System.IO;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Market;

// Standalone opt-in QA witness; not a production porter or warehouse policy.
internal sealed class StockkeeperMovementFixture(Action<string> log, string save, string holdOwner) : ITickSystem
{
    const string Depot = "2-zone18.35-INGAME", Water = "1914-gamedata.base";
    const ulong PorterStable = 3681820066925510660;
    const float DepotReach = 26, HandoffReach = 26, PointReach = 14;
    int phase, native = -1, pursuitOrders;
    readonly System.Collections.Generic.Dictionary<int,OrderEntry> ownMoves=new();
    long phaseTick;
    ulong keeperStable;
    long wallet, vendorMoney;
    Vector3 keeperStart, depotApproach, waypointA, waypointB, firstPursuit;
    string? last;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_KEEPER_FIXTURE")) is not {} p ||
            !string.Equals(Path.GetFileName(p),"Bridge-QA-KeeperWalk",StringComparison.Ordinal) ||
            !p.Contains("bridge036-keeper-fixture-src",StringComparison.OrdinalIgnoreCase))return;
        c.AddSystem("qa-stockkeeper-movement",_=>new StockkeeperMovementFixture(c.Log,p,c.Id),SystemAnchor.End);
    }

    void Note(string reason){if(reason!=last){last=reason;log("QA_KEEPER_WAIT "+reason);}}
    void Fail(string reason){phase=99;log("QA_KEEPER_END pass=False "+reason);}
    void Step(int next,long tick){phase=next;phaseTick=tick;last=null;}
    static long Count(Inventory grid)=>NativeFreightRoute.Units(grid,Water);
    static bool Near(Vector3 a,Vector3 b,float reach)=>Vector3.DistanceSquared(a,b)<=reach*reach;

    public void SlowWorld(World w)
    {
        if(phase==99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(phaseTick==0)phaseTick=w.Tick;
        if(w.Tick-phaseTick>18000){Fail($"timeout phase={phase} last={last}");return;}
        if(w.Buildings.Find(Depot) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:247} building ||
            w.Machines.Find(Depot) is not {Storage:{} warehouse}){Note("waiting for exact native restored depot");return;}
        if(w.Squads.All.SingleOrDefault(x=>x.Shop?.Building=="18.35:17-rebirth-INGAME"&&x.Faction==23) is not {} vendor)
        {Note("waiting for native Ribs shop squad");return;}
        var depot=building.Position;
        var porter=w.LastingIds.Find(new LastingId(PorterStable));
        if(!Resolve(w,porter,out int pi,out var pb)){Note("waiting for exact saved native porter");return;}
        var porterPosition=w.Characters.Next[pi].Position;
        if(phase==0)
        {
            if(Count(warehouse)!=1||Count(pb)!=0){Note("waiting for physical seed warehouse=1 porter=0");return;}
            if(!Hold(w,porter,pi)){Note("waiting for exclusive saved porter claim");return;}
            if(!TryPoints(w,depot,porterPosition,out keeperStart,out depotApproach,out waypointA,out waypointB))
            {Note("no native walkable depot and two detached points");return;}
            if(w.SystemOf<PopulationSystem>() is not {} population)return;
            native=population.SpawnPlatoon(w,23,"51321-rebirth.mod",247,new Vector2(keeperStart.X,keeperStart.Z),8,22,money:0,maxMembers:1);
            if(native<0){Fail("native stockkeeper spawn refused");return;}
            wallet=w.Player.Money; vendorMoney=vendor.Money;
            log(FormattableString.Invariant($"QA_KEEPER_POINTS start={keeperStart} depot={depot} approach={depotApproach} meetA={waypointA} meetB={waypointB}"));
            Step(1,w.Tick);return;
        }
        if(w.Player.Money!=wallet||vendor.Money!=vendorMoney){Fail("wallet changed before completion");return;}
        if(keeperStable==0)
        {
            if(w.Platoons.Find(native) is not {State:PlatoonState.Loaded} group || w.Squads.Find(group.SquadId) is not {} team ||
                !Resolve(w,team.Leader,out int n,out _)||!Hold(w,team.Leader,n)){Note("waiting for exclusive living stockkeeper");return;}
            keeperStable=w.LastingIds.GetOrGive(team.Leader).Value;
            if(keeperStable==0||keeperStable==PorterStable||team.Leader==porter){Fail("roles not distinct");return;}
        }
        // Every decision re-resolves both stable IDs; never saves or follows an old actor slot.
        var keeper=w.LastingIds.Find(new LastingId(keeperStable));
        if(!Resolve(w,keeper,out int ki,out var kb)||!Hold(w,keeper,ki)||!Hold(w,porter,pi))
        {Note("an exact claimant unavailable");return;}
        var keeperPosition=w.Characters.Next[ki].Position;
        if(phase==1)
        {
            if(Count(warehouse)!=1||Count(kb)!=0||Count(pb)!=0){Fail("source changed before stockkeeper collection");return;}
            if(!Near(keeperPosition,depot,DepotReach))
            {
                collectedFromOutside=true;
                if(Walk(w,ki,depotApproach))Note("stockkeeper walks to exact depot");
                return;
            }
            // Require real observed motion from a prior out-of-range position, not spawn next to the depot.
            if(!collectedFromOutside){Fail("keeper reached depot without an observed outside position");return;}
            var lot=warehouse.Items.SingleOrDefault(x=>x.Record==Water&&x.Quantity==1&&x.Contents is null);
            if(lot is null||!InventoryTransfer.TryMove(warehouse,lot,kb,1)||
                Count(warehouse)!=0||Count(kb)!=1||Count(pb)!=0){Fail("native warehouse-to-keeper move refused");return;}
            log(FormattableString.Invariant($"QA_KEEPER_COLLECT keeper={keeperStable} distance={Vector3.Distance(keeperPosition,depot):F1} warehouse=0 keeperWater=1 porterWater=0"));
            Step(2,w.Tick);return;
        }
        if(Count(warehouse)!=0||Count(kb)!=1||Count(pb)!=0){Fail("unexpected physical inventory before handoff");return;}
        if(phase==2)
        {
            if(!Near(keeperPosition,waypointA,PointReach)){Walk(w,ki,waypointA);Note("keeper walks to first separate meeting point");return;}
            if(Near(keeperPosition,depot,DepotReach*2)){Fail("first meeting adjacent to depot");return;}
            if(Near(keeperPosition,porterPosition,HandoffReach+5))
            {
                if(Walk(w,pi,depotApproach))Note("porter moves to staging point before pursuit, no storage access");
                return;
            }
            if(!Walk(w,pi,keeperPosition)){Note("waiting for actual porter first pursuit order");return;}
            firstPursuit=keeperPosition;
            pursuitOrders=1;
            log(FormattableString.Invariant($"QA_KEEPER_TARGET ordinal=1 keeper={keeperStable} pos={keeperPosition}"));
            Step(3,w.Tick);return;
        }
        if(phase==3)
        {
            if(!Near(keeperPosition,waypointB,PointReach))
            {Walk(w,ki,waypointB,retarget:true);
             if((w.Tick-phaseTick)%900==0)log(FormattableString.Invariant($"QA_KEEPER_RETARGET_PROGRESS pos={keeperPosition} desired={waypointB} queue={w.Characters.Cold(ki)?.OrderQueue.Count}"));
             Note("keeper moves while porter pursues old position");return;}
            if(Near(keeperPosition,depot,DepotReach*2)||Near(keeperPosition,firstPursuit,32))
            {Fail("new keeper target not demonstrably detached/changed");return;}
            if(!Walk(w,pi,keeperPosition,retarget:true)){Note("waiting to retarget queued porter to live keeper");return;}
            if(w.Characters.Cold(ki) is not {} nativeKeeper){Fail("exact stockkeeper disappeared");return;}
            nativeKeeper.Orders|=CharacterOrders.Hold; nativeKeeper.HoldPoint=keeperPosition;
            log("QA_KEEPER_HOLD native warehouse-duty hold applied to fixture actor only");
            ++pursuitOrders;
            log(FormattableString.Invariant($"QA_KEEPER_TARGET ordinal=2 keeper={keeperStable} pos={keeperPosition} delta={Vector3.Distance(firstPursuit,keeperPosition):F1}"));
            Step(4,w.Tick);return;
        }
        if(phase==4)
        {
            if(!Near(keeperPosition,waypointB,27)||!Near(keeperPosition,depot,120))
            {Walk(w,ki,waypointB,retarget:true);Note("keeper returns inside assigned warehouse meeting area");return;}
            if(!Near(keeperPosition,porterPosition,HandoffReach)){Walk(w,pi,keeperPosition,retarget:true);Note("porter follows keeper current live position");return;}
            if(Near(porterPosition,depot,DepotReach)||Near(keeperPosition,depot,DepotReach)||pursuitOrders!=2)
            {Fail("handoff near depot or without retarget evidence");return;}
            var lot=kb.Items.SingleOrDefault(x=>x.Record==Water&&x.Quantity==1&&x.Contents is null);
            if(lot is null||!InventoryTransfer.TryMove(kb,lot,pb,1)||
                Count(warehouse)!=0||Count(kb)!=0||Count(pb)!=1){Fail("native keeper-to-porter move refused");return;}
            phase=99;
            log(FormattableString.Invariant($"QA_KEEPER_END pass=True keeper={keeperStable} porter={PorterStable} warehouse=0 keeperWater=0 porterWater=1 pursuitOrders={pursuitOrders} targetDelta={Vector3.Distance(firstPursuit,keeperPosition):F1} handoffDistance={Vector3.Distance(keeperPosition,porterPosition):F1} keeperToDepot={Vector3.Distance(keeperPosition,depot):F1} playerMoney={wallet} vendorMoney={vendorMoney}"));
        }
    }

    bool collectedFromOutside;
    static bool Resolve(World w,CharacterId actor,out int slot,out Inventory bag)
    {
        bag=null!;
        if(!w.Characters.TryResolveNext(actor,out slot)||!w.Characters.IsAlive(actor)||
           w.Characters.Cold(slot) is not {IsPlayer:false,Faction:23,InCombat:false,Fleeing:false,InSomething:HeldState.None,Inventory:{} inv} c ||
           c.Medical is {Incapacitated:true}||!c.Carrying.IsNone||!c.CarriedBy.IsNone)return false;
        bag=inv;return true;
    }
    bool Hold(World w,CharacterId actor,int slot)
    {
        if(w.Characters.Cold(slot) is not {} cold || w.Squads.Find(cold.SquadId) is not {} squad || squad.Leader!=actor ||
            w.Platoons.Find(squad.PlatoonId) is not {ModSpawned:true,State:PlatoonState.Loaded,Pinned:false} team) return false;
        return team.HoldOwner==holdOwner || team.HoldOwner is null && PopulationSystem.HoldPlatoon(w,team.Id,holdOwner,true);
    }
    bool Walk(World w,int slot,Vector3 target,bool retarget=false)
    {
        if(w.SystemOf<MovementSystem>() is not {} movement||w.Characters.Cold(slot) is not {} character)return false;
        var q=character.OrderQueue;
        bool replace=q.Count==1 && q.Front is {IsMove:true} active && ownMoves.TryGetValue(slot,out var prior)&&
            ReferenceEquals(active,prior)&&!Near(active.Point,target,2);
        if(q.Count!=0&&(!retarget||!replace))return false;
        var order=new OrderEntry(TaskType.MoveCusOrdered,movement){Point=target,TaskPoint=target};
        if(!PlayerOrders.CanRun(w,slot,order).CanRun || !PlayerOrders.Give(w,slot,order,queued:!replace,show:false).CanRun)return false;
        ownMoves[slot]=order;
        return true;
    }
    static bool TryPoints(World w,Vector3 depot,Vector3 porter,out Vector3 start,out Vector3 approach,out Vector3 a,out Vector3 b)
    {
        start=approach=a=b=default;
        bool Ground(Vector2 at,out Vector3 point,float radius=35)
        {
            point=default;
            if(!WalkableSpots.Nearest(w.Walkability,at,out var hit,radius)||WalkableSpots.GroundLevel(w.Walkability,hit) is not {} height)return false;
            point=new(hit.X,height,hit.Y);
            return MathF.Abs(point.Y-depot.Y)<22;
        }
        var center=new Vector2(depot.X,depot.Z);
        if(!Ground(center,out approach,22)||!Near(approach,depot,DepotReach-3))return false;
        Vector2[] directions=[new(1,0),new(-1,0),new(0,1),new(0,-1),new(.71f,.71f),new(-.71f,.71f),new(.71f,-.71f),new(-.71f,-.71f)];
        foreach(var direction in directions)
        {
            if(!Ground(center+direction*68,out start)||Near(start,depot,DepotReach+20)||!Near(start,depot,110)||
               !Ground(center+direction*130,out a)||Near(a,depot,DepotReach*2+10)||Near(a,porter,38))continue;
            if(Ground(center+direction*68,out b,14)&&!Near(a,b,47)&&!Near(b,depot,DepotReach*2+6))return true;
        }
        return false;
    }
}




