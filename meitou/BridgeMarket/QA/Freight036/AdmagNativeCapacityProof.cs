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
    const string Owner="bridge-carrier-qa", Water="1914-gamedata.base", DepotRecord="5351-furniture_otto.mod", Filler="49476-Dialogue.mod";
    string? depot,escrow;
    int fillerTotal;
    long baselineWater;
    long firstAt;
    bool firstDone;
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
            var held=new Vector2(town.Position.X+83,town.Position.Z+55);
            if(!WalkableSpots.Nearest(w.Walkability,planned,out var spot,38) ||
                !WalkableSpots.Nearest(w.Walkability,held,out var extra,38) ||
                Vector2.Distance(spot,extra)<25 ||
                WalkableSpots.GroundLevel(w.Walkability,spot) is not {} ground ||
                WalkableSpots.GroundLevel(w.Walkability,extra) is not {} extraGround)return;
            var fixedPosition=new Vector3(spot.X,ground,spot.Y);
            var keptPosition=new Vector3(extra.X,extraGround,extra.Y);
            var prior=w.Buildings.All.Select(s=>s.Id).ToHashSet(StringComparer.Ordinal);
            build.Inputs(w,[new DebugPlacePlayerBuildings([
                 new PlannedBuilding(DepotRecord,fixedPosition,Quaternion.Identity){TownOwned=true},
                 new PlannedBuilding(DepotRecord,keptPosition,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
            var created=w.Buildings.All.Where(x=>!prior.Contains(x.Id) && x.TownBuilt && x.Complete &&
                x.TownSiteIndex==town.Index && x.Owner==23 && x.Record==DepotRecord)
                .OrderBy(x=>Vector3.DistanceSquared(x.Position,fixedPosition)).ToArray();
            if(created is not [var destination,var heldItems]){Fail("two exact Admag QA bins not created");return;}
            depot=destination.Id;escrow=heldItems.Id;
            log($"QA_CAPACITY_DEPOT tick={w.Tick} id={depot} escrow={escrow} owner={destination.Owner}");
            return;
        }
        if(escrow is null || w.Buildings.Find(depot) is not {Owner:23,Complete:true,TownBuilt:true,TownSiteIndex:244,Record:DepotRecord} s ||
          w.Buildings.Find(escrow) is not {Owner:23,Complete:true,TownBuilt:true,TownSiteIndex:244,Record:DepotRecord} e ||
          prod.Ensure(w,s) is not {Storage:{} stock} m || !m.Data.IsStorage || !m.Data.Accepts(Water,FcsRecordType.Item) ||
          prod.Ensure(w,e) is not {Storage:{} reserve} n || !n.Data.IsStorage || !n.Data.Accepts(Filler,FcsRecordType.Item) ||
          ReferenceEquals(stock,reserve) || ReferenceEquals(stock,bag))return;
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
        var cargoLot=bag.Items.FirstOrDefault(i=>i.Record==Water && i.Quantity>0);
        if(cargoLot is null || squad.Money!=156){Fail("water cargo or wallet differs");return;}
        bool Fits(int units)
        {
            var shadow=stock.Copy();
            for(int i=0;i<units;i++){
                var test=cargoLot.Copy();test.Quantity=1;test.Section="main";
                if(!shadow.Add(test))return false;
            }
            return true;
        }
        bool MoveFill()
        {
            var lot=stock.Items.LastOrDefault(x=>x.Record==Filler);
            return lot is not null && InventoryTransfer.TryMove(stock,lot,reserve,lot.Quantity);
        }
        long FillCount(Inventory inv)=>inv.Items.Where(x=>x.Record==Filler).Sum(x=>(long)x.Quantity);
        if(!firstDone)
        {
            if(Count(bag)!=2 || Count(stock)!=0 || Count(reserve)!=0 || FillCount(stock)!=0 || FillCount(reserve)!=0)
            {Fail("test started with non-empty destination");return;}
            int itemW=cargoLot.Width,itemH=cargoLot.Height;
            if(itemW<=0||itemH<=0||itemW>stock.Width||itemH>stock.Height||
               (itemW*2>stock.Width && itemH*2>stock.Height) ||
               stock.Width*stock.Height>500){Fail($"unexpected physical grid {stock.Width}x{stock.Height} for cargo {itemW}x{itemH}");return;}
            log($"QA_CAPACITY_GRID native={stock.Width}x{stock.Height} water={itemW}x{itemH} stack={stock.LimitOf(cargoLot)}");
            // Declared QA-only initial load: actual native 1x1 letters at exact coordinates.
            // Every cell outside the first water rectangle is occupied; no water is created by the mechanic.
            for(int y=0;y<stock.Height;y++)
                for(int x=0;x<stock.Width;x++)
                {
                    if(x<itemW && y<itemH)continue;
                    if(!stock.IsFree("main",x,y,1,1)){Fail("QA letter layout overlaps an existing item");return;}
                    stock.Items.Add(new ItemInstance {Record=Filler,Quantity=1,Width=1,Height=1,StackLimit=1,
                        Section="main",X=x,Y=y});
                    fillerTotal++;
                }
            // Explicit QA baseline only. If a freshly opened space admits both lots, occupy
            // as many native water positions as needed to leave capacity for exactly one.
            if(Fits(2))
            {
                int nativeLimit=stock.LimitOf(cargoLot);
                if(nativeLimit<2||nativeLimit>1_000_000){Fail("unexpected native stack limit");return;}
                var baseline=cargoLot.Copy();baseline.Quantity=nativeLimit-1;baseline.Section="main";
                if(!stock.Add(baseline)){Fail("native near-full baseline stack did not fit");return;}
                baselineWater=nativeLimit-1;
            }
            if(!Fits(1) || Count(stock)!=baselineWater){Fail("native baseline did not produce precise capacity");return;}
            if(!InventoryTransfer.TryMove(bag,cargoLot,stock,1)){Fail("one native water did not fit");return;}
            var left=bag.Items.SingleOrDefault(x=>x.Record==Water);
            if(left is null || Fits(1) || InventoryTransfer.TryMove(bag,left,stock,1) || Count(bag)!=1 || Count(stock)!=baselineWater+1 ||
               FillCount(stock)+FillCount(reserve)!=fillerTotal || squad.Money!=156)
            {Fail("full capacity did not preserve the pending lot");return;}
            firstAt=w.Tick;firstDone=true;
            log($"QA_CAPACITY_PARTIAL pass=True same={persistent} carrier=2->1 stock={baselineWater}->{Count(stock)} wallet=156->156 fixtureBaseline={baselineWater} filler={fillerTotal} nativeSize={cargoLot.Width}x{cargoLot.Height}");
            return;
        }
        if(w.Tick-firstAt<360)return;
        if(Count(bag)!=1 || Count(stock)!=baselineWater+1 || Fits(1)){Fail("pending stock changed without new room");return;}
        while(!Fits(1)){
            if(!MoveFill()){Fail("could not free room by physical escrow transfer");return;}
        }
        if(!InventoryTransfer.TryMove(bag,cargoLot,stock,1)){Fail("remaining water failed to fit after freeing actual room");return;}
        bool pass=Count(bag)==0 && Count(stock)==baselineWater+2 && Count(reserve)==0 &&
            FillCount(stock)+FillCount(reserve)==fillerTotal && squad.Money==156;
        done=true;log($"QA_CAPACITY_END pass={pass} same={persistent} carrier=1->0 stock={baselineWater+1}->{Count(stock)} fixtureBaseline={baselineWater} escrowWater={Count(reserve)} fillerTotal={FillCount(stock)+FillCount(reserve)} wallet=156->{squad.Money}");
    }

    void Fail(string why){done=true;log("QA_CAPACITY_END pass=False "+why);}
}


