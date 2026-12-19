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
internal sealed class PorterGameplayProbe(Action<string> log,string save,string chest,ShopPorterStatus uiStatus) : ITickSystem
{
    const string Item="209-gamedata.base", Shop="18.35:17-rebirth-INGAME";
    const int Faction=23, Town=247;
    const float Reach=52;
    string? counter,store;
    int squadId=-1;
    ulong porterId;
    bool ordered,packed,done;
    long money,merchant,initial,lastPosition;
    string? last;
    ScopedShopPorter? worker;
    ShopPorterStatus status=uiStatus;
    PorterOrderCommand? original;

    internal static void Register(ModContext c)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_PORTER_FIXTURE") is not {Length:>0} p ||
           !Path.IsPathFullyQualified(p) || !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
           Environment.GetEnvironmentVariable("BRIDGE_QA_PORTER_CHEST") is not {Length:>0} fcs)return;
        var status=new ShopPorterStatus();
        var panel=new ShopPorterSettings(p,"1-zone18.35-INGAME","2-zone18.35-INGAME",Item,1,3,0,3,Reach,2,5);
        ScopedShopPorterUi.Register(c,panel,status,"order",null);
        c.AddSystem("porter-gameplay-proof",_=>new PorterGameplayProbe(c.Log,p,fcs,status),SystemAnchor.End);
    }

    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Item).Sum(i=>(long)i.Quantity);
    static ItemInstance Seed(int n)=>new(){Record=Item,Quantity=n,Width=2,Height=1,StackLimit=1,Section="main"};
    void Say(string why)
    {
        if(last==why)return;
        last=why;log("QA_PORTER_LIVE_GATE "+why);
    }
    void Fail(string why){done=true;log("QA_PORTER_LIVE_END pass=False "+why);}

    public void Inputs(World w,System.Collections.Generic.IReadOnlyList<SimCommand> commands)
    {
        if(worker is null || done)return;
        var cmd=commands.OfType<PorterOrderCommand>().FirstOrDefault();
        if(cmd is null)return;
        if(!ordered && (cmd.Quantity!=5 || cmd.AtCounter!=3 || cmd.AtWarehouse!=2)){log("QA_PORTER_UI unexpected quantity or offer");return;}
        worker.Inputs(w,commands);
        if(ordered || !w.Characters.TryResolveNext(cmd.Buyer,out int playerSlot) ||
           w.Characters.Cold(playerSlot) is not {IsPlayer:true,Inventory:{} bag} ||
           counter is null || store is null || w.Machines.Find(counter) is not {Storage:{} shelf} ||
           w.Machines.Find(store) is not {Storage:{} depot})return;
        var seller=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Shop);
        if(seller is null)return;
        original=cmd;ordered=true;
        bool ok=Count(shelf)==0 && Count(bag)==initial+3 && Count(depot)==2 &&
                 w.Player.Money==money-15 && seller.Money==merchant+15;
        log($"QA_PORTER_UI_NOW pass={ok} purchased={Count(bag)-initial} debit={money-w.Player.Money} credit={seller.Money-merchant}");
        if(!ok)Fail("actual UI command did not produce first physical handoff");
    }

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
            var sellerId=w.LastingIds.GetOrGive(seller.Leader).Value;
            porterId=w.LastingIds.GetOrGive(squad.Leader).Value;
            if(counter!="1-zone18.35-INGAME" || store!="2-zone18.35-INGAME"){Fail("unexpected UI fixture ids");return;}
            worker=new(new ShopPorterSettings(save,counter,store,Item,porterId,3,0,3,Reach,sellerId,5),
                new ShopPorterLedger(Item,porterId,3,0),status,log);
            worker.Ready(w,true);
            money=w.Player.Money;merchant=seller.Money;initial=Count(bag);
            var capacity=bag.Copy();
            bool buyerFits=true;
            for(int i=0;i<5;i++)buyerFits &= capacity.Add(Seed(1));
            long starting=Count(cargo);
            log($"QA_PORTER_CAPACITY buyerWallet={money} buyerFits={buyerFits} carrierStarter={starting} buyerStarter={initial}");
            if(money<25 || !buyerFits || starting>3){Fail("buyer funds/capacity or unsupported porter starter count");return;}
            if(Count(shelf)!=0 || Count(warehouse)!=0){Fail("test storage was populated by another source");return;}
            // QA setup only: the newly spawned porter contributes starting medkits to the seeded counter,
            // so no personal kit remains in the designated carrier's working inventory during the test.
            foreach(var lot in cargo.Items.Where(x=>x.Record==Item).ToArray())
                if(!InventoryTransfer.TryMove(cargo,lot,shelf,lot.Quantity)){Fail("starter kit could not be moved to test stock");return;}
            for(int i=(int)starting;i<3;i++)if(!shelf.Add(Seed(1))){Fail("counter seed failed");return;}
            for(int i=0;i<2;i++)if(!warehouse.Add(Seed(1))){Fail("warehouse seed failed");return;}
            if(Count(shelf)!=3 || Count(warehouse)!=2 || Count(cargo)!=0){Fail("test inventory totals differ");return;}
            log($"QA_PORTER_SEEDED shelf={Count(shelf)} warehouse={Count(warehouse)} cleanCarrier={Count(cargo)}");
        }
        worker.SlowWorld(w);
        if(!ordered && status?.Offer is {Stock:{AtCounter:3,AtWarehouse:2},Revision:var rev}) Say($"offer-ready 3+2 quote={rev}");
        if(ordered && !packed && Count(cargo)==2 && Count(warehouse)==0)
        {
            packed=true;
            bool ok=Count(bag)==initial+3 && w.Player.Money==money-15;
            log($"QA_PORTER_PACKED pass={ok} porter={porterId} cargo={Count(cargo)} debit={money-w.Player.Money} position={w.Characters.Next[slot].Position}");
            if(!ok){Fail("charged in transit");return;}
        }
        if(ordered && w.Tick-lastPosition>=1500)
        {
            lastPosition=w.Tick;
            log($"QA_PORTER_ROUTE tick={w.Tick} npc={w.Characters.Next[slot].Position} cargo={Count(cargo)} stock={Count(warehouse)} playerDelta={Count(bag)-initial} debit={money-w.Player.Money}");
        }
        if(packed && Count(bag)==initial+5)
        {
            worker.Inputs(w,[original!]);
            bool ok=Count(bag)==initial+5 && Count(warehouse)==0 && Count(shelf)==0 && Count(cargo)==0 &&
                 w.Player.Money==money-25 && seller.Money==merchant+25;
            done=true;log($"QA_PORTER_LIVE_END pass={ok} identity={porterId} physicalTotal=5 counter={Count(shelf)} warehouse={Count(warehouse)} cargo={Count(cargo)} debit={money-w.Player.Money} credit={seller.Money-merchant} replayed=true");
        }
    }
}
