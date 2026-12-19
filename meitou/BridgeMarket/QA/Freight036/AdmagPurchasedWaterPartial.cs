using System;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Market;

// Standalone last-mile QA from the original native route checkpoint. No actor is repositioned here.
internal sealed class CarrierTransitProof(Action<string> log,string path,ulong persistent) : ITickSystem
{
    const string Owner="bridge-carrier-qa", Water="1914-gamedata.base", DepotRecord="1950-gamedata.base";
    string? depot=Environment.GetEnvironmentVariable("BRIDGE_QA_EXISTING_DEPOT");
    bool arrivedLogged,done;
    long lastReport;
    long arrivalTick, lastWalk;
    float least=float.MaxValue;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_SAVE")) is not {} p ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_EXPECT"),out ulong who)) return;
        c.AddSystem("carrier-transit",_=>new CarrierTransitProof(c.Log,p,who),SystemAnchor.End);
    }

    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity);

    public void SlowWorld(World w)
    {
        if(done || w.Tick<30 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<ConstructionSystem>() is not {} build ||
            w.SystemOf<ProductionSystem>() is not {} prod)return;
        var town=pop.Data.Sites.FirstOrDefault(x=>x.Town.ShownName()=="Admag");
        if(town is null || pop.Data.FactionOfSite(town.Index)!=23){Fail("Admag ownership differs");return;}
        var p=w.Platoons.FindByTag(Owner,"bought-two");
        if(p is null || p.Faction!=23 || p.HoldOwner!=Owner){if(w.Tick-lastReport>=1500){lastReport=w.Tick;log($"QA_BOUGHT_ROAD_MISSING tick={w.Tick} present={p is not null} hold={p?.HoldOwner}");}return;}
        if(!arrivedLogged && w.Tick-lastReport>=1500){lastReport=w.Tick;log($"QA_BOUGHT_ROAD_LIVE tick={w.Tick} pos={p.Position} state={p.State} arrived={p.ModArrived} wallet={p.Money} remaining={Vector2.Distance(p.Position,new Vector2(town.Position.X,town.Position.Z))}");}
        if(!arrivedLogged)
        {
            if(!p.ModArrived && !(p.State==PlatoonState.Loaded &&
                Vector2.Distance(p.Position,new Vector2(town.Position.X,town.Position.Z))<300))return;
            arrivedLogged=true;arrivalTick=w.Tick;
            log($"QA_UNLOAD_ARRIVED tick={w.Tick} native={p.Id} x={p.Position.X} z={p.Position.Y} town={town.Index} owner={p.Faction}");
        }
        if(w.Tick>arrivalTick+9000){Fail($"last-mile bound reached closest={least} state={p.State}");return;}
        var carrier=w.LastingIds.Find(new LastingId(persistent));
        if(p.State!=PlatoonState.Loaded || !w.Characters.TryResolveNext(carrier,out int slot) ||
           w.Characters.Cold(slot) is not {IsPlayer:false,Faction:23,Inventory:{} bag} npc ||
           !w.Characters.IsAlive(carrier) || w.Squads.Find(p.SquadId) is not {} squad || squad.Leader!=carrier)return;
        if(depot is null)
        {
            var planned=new Vector2(town.Position.X+42,town.Position.Z+30);
            if(!WalkableSpots.Nearest(w.Walkability,planned,out var spot,64) ||
                WalkableSpots.GroundLevel(w.Walkability,spot) is not {} ground)return;
            var fixedPosition=new Vector3(spot.X,ground,spot.Y);
            var prior=w.Buildings.All.Select(s=>s.Id).ToHashSet(StringComparer.Ordinal);
            build.Inputs(w,[new DebugPlacePlayerBuildings([new PlannedBuilding(DepotRecord,fixedPosition,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
            var created=w.Buildings.All.SingleOrDefault(x=>!prior.Contains(x.Id) && x.TownBuilt && x.Complete &&
                x.TownSiteIndex==town.Index && x.Owner==23 && x.Record==DepotRecord);
            if(created is null){Fail("fixed QA depot not a completed Admag building");return;}
            depot=created.Id;
            log($"QA_UNLOAD_DEPOT tick={w.Tick} id={depot} pos={fixedPosition} carrier={w.Characters.Next[slot].Position}");
            return;
        }
        if(w.Buildings.Find(depot) is not {Owner:23,Complete:true,TownBuilt:true,TownSiteIndex:244,Record:DepotRecord} s ||
          prod.Ensure(w,s) is not {Storage:{} stock} m || !m.Data.IsStorage || !m.Data.Accepts(Water,FcsRecordType.Item))return;
        var position=w.Characters.Next[slot].Position;
        float range=Vector3.Distance(position,s.Position);
        if(range<least)least=range;
        if(range>35)
        {
            if(w.Tick-lastWalk<120 || w.SystemOf<MovementSystem>() is not {} movement ||
               npc.InCombat || npc.Fleeing || npc.InSomething!=HeldState.None || npc.Medical is {Incapacitated:true} ||
               !npc.Carrying.IsNone || !npc.CarriedBy.IsNone || npc.OrderQueue.Count!=0)return;
            var order=new OrderEntry(TaskType.MoveCusOrdered,movement){Point=s.Position,TaskPoint=s.Position};
            var check=PlayerOrders.CanRun(w,slot,order);
            lastWalk=w.Tick;
            var verdict=check.CanRun?PlayerOrders.Give(w,slot,order,queued:true,show:false).Verdict:check.Verdict;
            log($"QA_UNLOAD_WALK tick={w.Tick} range={range} verdict={verdict} position={position}");
            return;
        }
        var lots=bag.Items.Where(i=>i.Record==Water && i.Quantity>0).ToArray();
        long old=Count(stock), price=squad.Money, before=Count(bag);
        bool second=Environment.GetEnvironmentVariable("BRIDGE_QA_PARTIAL_PHASE")=="second";
        int expected=second?1:2, stored=second?1:0;
        if(second && old==0){if(w.Tick>arrivalTick+1500)Fail("previous depot unit not restored");return;}
        if(before!=expected || old!=stored || price!=156 || ReferenceEquals(bag,stock) || lots.Length==0){
            Fail("partial-stage native cargo, warehouse or wallet differs");return;}
        if(!InventoryTransfer.TryMove(bag,lots[0],stock,1)){Fail("one-unit transfer rejected");return;}
        bool pass=Count(bag)==expected-1 && Count(stock)==stored+1 && squad.Money==price;
        done=true;
        log($"QA_PARTIAL_END pass={pass} phase={(second?"second":"first")} same={persistent} owner={s.Owner} carrier={before}->{Count(bag)} stock={old}->{Count(stock)} wallet={price}->{squad.Money} distance={range} id={s.Id}");
    }

    void Fail(string why){done=true;log("QA_PARTIAL_END pass=False "+why);}
}


