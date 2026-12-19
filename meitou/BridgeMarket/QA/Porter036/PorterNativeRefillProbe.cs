using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Isolated gameplay probe: two seeded containers are declared test inputs, not production behavior.
internal sealed class PorterRefillProof(Action<string> log,string save,string chest) : ITickSystem
{
    const string Item="209-gamedata.base", Shop="18.35:17-rebirth-INGAME";
    const int Faction=23, Town=247;
    const float Reach=52;
    string? counter,store;
    int squadId=-1;
    ulong porterId;
    bool packed,done;
    long money,merchant,initial,lastPosition,deliveredTick;
    string? last;
    ScopedShopPorter? worker;
    ShopPorterStatus? status;

    internal static void Register(ModContext c)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_REFILL_FIXTURE") is not {Length:>0} p ||
           !Path.IsPathFullyQualified(p) || !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
           Environment.GetEnvironmentVariable("BRIDGE_QA_PORTER_CHEST") is not {Length:>0} fcs)return;
        c.AddSystem("porter-refill-proof",_=>new PorterRefillProof(c.Log,p,fcs),SystemAnchor.End);
    }

    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Item).Sum(i=>(long)i.Quantity);
    static ItemInstance Seed(int n)=>new(){Record=Item,Quantity=n,Width=2,Height=1,StackLimit=1,Section="main"};
    void Say(string why)
    {
        if(last==why)return;
        last=why;log("QA_PORTER_LIVE_GATE "+why);
    }
    void Fail(string why){done=true;log("QA_REFILL_END pass=False "+why);}

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase) ||
           w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<ConstructionSystem>() is not {} build ||
           w.SystemOf<ProductionSystem>() is not {} prod)return;
        var seller=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Shop);
        if(seller is not {Faction:Faction} || !w.Characters.TryResolveNext(seller.Leader,out int merchantSlot))return;
        if(w.Players.Seats[0].Selection.Distinct().ToArray() is not [var player] ||
           !w.Characters.TryResolveNext(player,out int playerSlot) ||
           w.Characters.Cold(playerSlot) is not {IsPlayer:true,Inventory:{} bag}){Say("select exactly one QA buyer");return;}
        var sellerPosition=w.Characters.Next[merchantSlot].Position;
        if(Vector3.Distance(w.Characters.Next[playerSlot].Position,sellerPosition)>Reach){Say($"buyer far from Ribs x={sellerPosition.X} z={sellerPosition.Z}");return;}
        if(counter is null || store is null)
        {
            Vector3 buyerPosition=w.Characters.Next[playerSlot].Position;
            var center=new Vector2(buyerPosition.X,buyerPosition.Z);
            var positions=new System.Collections.Generic.List<Vector3>();
            foreach(float distance in new[]{12f,24f,42f,65f,95f,130f,155f})
                for(int direction=0;direction<16;direction++)
                {
                    float angle=direction*MathF.Tau/16;
                    var point=center+new Vector2(MathF.Cos(angle),MathF.Sin(angle))*distance;
                    if(WalkableSpots.Nearest(w.Walkability,point,out var at,25) &&
                       WalkableSpots.GroundLevel(w.Walkability,at) is {} y)
                    {
                        var result=new Vector3(at.X,y,at.Y);
                        if(!positions.Any(x=>Vector3.DistanceSquared(x,result)<4))positions.Add(result);
                    }
                }
            var pairs=(from first in positions where Vector3.Distance(first,buyerPosition)<Reach-5 &&
                      Vector3.Distance(first,sellerPosition)<Reach-5
                       from second in positions let distance=Vector3.Distance(first,second)
                       where distance>2*Reach+5 && distance<Reach+86 && MathF.Abs(first.Y-second.Y)<20
                       orderby distance, Vector3.DistanceSquared(first,buyerPosition)
                       select (first,second)).Take(1).ToArray();
            if(pairs is not [(var ca,var cb)]){Say($"no walkable QA container pair candidates={positions.Count}");return;}
            var aa=new Vector2(ca.X,ca.Z);
            log($"QA_PORTER_POS picked {ca} and {cb} distance={Vector3.Distance(ca,cb)}");
            var prior=w.Buildings.All.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            build.Inputs(w,[new DebugPlacePlayerBuildings([
                 new PlannedBuilding(chest,ca,Quaternion.Identity){TownOwned=true},
                 new PlannedBuilding(chest,cb,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
            var sites=w.Buildings.All.Where(x=>!prior.Contains(x.Id) && x.TownBuilt && x.Complete &&
                 x.Owner==Faction && x.TownSiteIndex==Town && x.Record==chest).OrderBy(x=>Vector3.DistanceSquared(x.Position,ca)).ToArray();
            if(sites is not [var shelfSite,var depotSite]){Fail("not exactly two native town-owned storage candidates");return;}
            counter=shelfSite.Id;store=depotSite.Id;
            if(prod.Ensure(w,shelfSite) is not {Storage:{} sh} sm || !sm.Data.IsStorage || !sm.Data.Accepts(Item,FcsRecordType.Item) ||
               prod.Ensure(w,depotSite) is not {Storage:{} ds} dm || !dm.Data.IsStorage || !dm.Data.Accepts(Item,FcsRecordType.Item) ||
               ReferenceEquals(sh,ds) || Count(sh)!=0 || Count(ds)!=0){Fail("physical bandage fixture rejected");return;}
            squadId=pop.SpawnPlatoon(w,Faction,"51321-rebirth.mod",Town,aa,6,16,money:0,maxMembers:1);
            if(squadId<0){Fail("native porter spawn refused");return;}
            log($"QA_PORTER_FIXTURE counter={counter} warehouse={store} empty={Count(sh)}+{Count(ds)} native={squadId}");
            return;
        }
        if(w.Machines.Find(counter) is not {Storage:{} shelf} ||
           w.Machines.Find(store) is not {Storage:{} warehouse} ||
           w.Platoons.Find(squadId) is not {State:PlatoonState.Loaded} p ||
           w.Squads.Find(p.SquadId) is not {} squad || !w.Characters.TryResolveNext(squad.Leader,out int slot) ||
           w.Characters.Cold(slot) is not {Inventory:{} cargo})return;
        if(worker is null)
        {
            if(!PopulationSystem.HoldPlatoon(w,p.Id,"living-economy-bridge",true)){Fail("cannot claim dedicated QA porter; existing owner untouched");return;}
            porterId=w.LastingIds.GetOrGive(squad.Leader).Value;
            status=new();
            worker=new(new ShopPorterSettings(save,counter,store,Item,porterId,3,1,3,Reach),
                new ShopPorterLedger(Item,porterId,3,1),status,log);
            worker.Ready(w,true);
            money=w.Player.Money;merchant=seller.Money;initial=Count(bag);
            long starting=Count(cargo);
            if(starting>1 || Count(shelf)!=0 || Count(warehouse)!=0){
                Fail("unsafe native refill fixture inputs");return;}
            foreach(var lot in cargo.Items.Where(x=>x.Record==Item).ToArray())
                if(!InventoryTransfer.TryMove(cargo,lot,shelf,lot.Quantity)){Fail("starter kit transfer failed");return;}
            if(starting==0 && !shelf.Add(Seed(1))){Fail("counter seed failed");return;}
            for(int n=0;n<2;n++)if(!warehouse.Add(Seed(1))){Fail("warehouse seed failed");return;}
            if(Count(shelf)!=1 || Count(warehouse)!=2 || Count(cargo)!=0){Fail("test inventory totals differ");return;}
            log($"QA_REFILL_READY shelf={Count(shelf)} warehouse={Count(warehouse)} cleanCarrier={Count(cargo)}");
        }
        worker.SlowWorld(w);
        if(!packed && Count(cargo)==2 && Count(warehouse)==0)
        {
            packed=true;
            bool ok=Count(shelf)==1 && Count(bag)==initial && w.Player.Money==money && seller.Money==merchant;
            log($"QA_REFILL_IN_TRANSIT pass={ok} porter={porterId} cargo={Count(cargo)} shelf={Count(shelf)}");
            if(!ok){Fail("shelf refilled before arrival");return;}
        }
        if(packed && Count(shelf)==3 && deliveredTick==0)deliveredTick=w.Tick;
        if(w.Tick-lastPosition>=1500)
        {
            lastPosition=w.Tick;
            log($"QA_REFILL_TRACE tick={w.Tick} npc={w.Characters.Next[slot].Position} cargo={Count(cargo)} stock={Count(warehouse)} shelf={Count(shelf)}");
        }
        if(deliveredTick>0 && w.Tick-deliveredTick>=600)
        {
            bool ok=Count(shelf)==3 && Count(warehouse)==0 && Count(cargo)==0 && Count(bag)==initial &&
                 w.Player.Money==money && seller.Money==merchant;
            done=true;log($"QA_REFILL_END pass={ok} identity={porterId} counter={Count(shelf)} warehouse={Count(warehouse)} cargo={Count(cargo)} playerDebit={money-w.Player.Money} sellerCredit={seller.Money-merchant}");
        }
    }
}
