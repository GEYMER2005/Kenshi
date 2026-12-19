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
internal sealed class CarrierTransitProof(Action<string> log,string path,ulong persistent,string Water,long wallet) : ITickSystem
{
    const string Owner="living-economy-bridge", DepotRecord="5351-furniture_otto.mod";
    string? depot=Environment.GetEnvironmentVariable("BRIDGE_QA_EXISTING_DEPOT");
    bool arrivedLogged,done,checkpointRestored;
    long lastReport;
    long arrivalTick, lastWalk;
    float least=float.MaxValue;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_SAVE")) is not {} p ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_EXPECT"),out ulong who) ||
          Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_ITEM") is not {Length:>0} item ||
          !long.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_WALLET"),out long purse)) return;
        c.AddSystem("carrier-transit",_=>new CarrierTransitProof(c.Log,p,who,item,purse),SystemAnchor.End);
    }

    long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity);

    public void SlowWorld(World w)
    {
        if(done || w.Tick<30 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<ConstructionSystem>() is not {} build ||
            w.SystemOf<ProductionSystem>() is not {} prod)return;
        var town=pop.Data.Sites.FirstOrDefault(x=>x.Town.ShownName()=="Admag");
        if(town is null || pop.Data.FactionOfSite(town.Index)!=23){Fail("Admag ownership differs");return;}
        var p=w.Platoons.FindByTag(Owner,"bought-three");
        if(p is {State:PlatoonState.Unloaded,Faction:23,Held:false} && p.HoldOwner!=Owner)
        {
            var route = new NativeFreightRoute(new FreightApproach(town.Position.X,town.Position.Y,town.Position.Z,23),"bought-three");
            var resumed=route.Unloaded(w,new LastingId(persistent),Water);
            if(w.Tick-lastReport>=1500){log($"QA_ROUTE_RESUME tick={w.Tick} result={resumed}");lastReport=w.Tick;}
        }
        if(p is null || p.Faction!=23 || p.HoldOwner!=Owner){if(w.Tick-lastReport>=1500){lastReport=w.Tick;log($"QA_BOUGHT_ROAD_MISSING tick={w.Tick} present={p is not null} hold={p?.HoldOwner}");}return;}
        if(!checkpointRestored && Environment.GetEnvironmentVariable("BRIDGE_QA_PARTIAL_PHASE")=="first" &&
            p is {State:PlatoonState.Unloaded,Saved:{} saved,HoldOwner:Owner})
        {
            var api=w.LastingIds.GetType().GetMethod("ForSaved",
                 System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic,null,
                 new[]{typeof(global::Meitou.Data.Save.SaveCharacter)},null);
            if(api?.ReturnType!=typeof(LastingId)){Fail("saved identity method unavailable");return;}
            var rows=saved.Members.Where(x=>!x.Gone && !x.Dead && x.Source.IsLeader &&
                api.Invoke(w.LastingIds,new object[]{x.Source}) is LastingId id && id.Value==persistent).Take(2).ToArray();
            if(rows is not [{ } savedLeader] || savedLeader.Source.Inventory is not {} inv || savedLeader.Source.Platoon.File is not {} file ||
               global::Meitou.Data.Save.SaveInventory.Read(file,inv).Where(x=>x.BaseId==Water).Sum(x=>x.Quantity)!=3 ||
               p.Money!=wallet){Fail("checkpoint native leader or actual cargo mismatch");return;}
            var raw=savedLeader.Position??savedLeader.Source.Position;
            var anchorPoint=new Vector2(-62800.152f,16353.151f);
            var f=new FreightFormation(persistent,anchorPoint,anchorPoint);
            if(!f.Describes(persistent,new Vector2(raw.X,raw.Z))){Fail("native formation does not match captured original");return;}
            saved.Anchor=f.Anchor;checkpointRestored=true;
            log($"QA_ROUTE_FORMATION_ACCEPT anchor={saved.Anchor} position={p.Position}");
        }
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
        int expected=second?2:3, stored=second?1:0, stage=second?2:1;
        if(second && old==0){if(w.Tick>arrivalTick+1500)Fail("previous depot unit not restored");return;}
        if(before!=expected || old!=stored || price!=wallet || ReferenceEquals(bag,stock) || lots.Length==0){
            Fail("partial-stage native cargo, warehouse or wallet differs");return;}
        int moved=0;
        foreach(var lot in lots) {
            moved+=InventoryTransfer.TryMoveUpTo(bag,lot,stock,stage-moved);
            if(moved>=stage)break;
        }
        bool pass=moved==stage && Count(bag)==expected-stage && Count(stock)==stored+stage && squad.Money==price;
        done=true;
        log($"QA_PARTIAL_END pass={pass} phase={(second?"second":"first")} same={persistent} owner={s.Owner} carrier={before}->{Count(bag)} stock={old}->{Count(stock)} wallet={price}->{squad.Money} distance={range} id={s.Id}");
    }

    void Fail(string why){done=true;log("QA_PARTIAL_END pass=False "+why);}
}
