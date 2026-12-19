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

// Two real counters, one owner-matched depot, two normal player buyers. Seeded stock is only test input.
internal sealed class MultiShopProof(Action<string> log,string save) : ITickSystem
{
    const string Item="209-gamedata.base", Chest="5351-furniture_otto.mod", KeyA="18.35:17-rebirth-INGAME", KeyB="18.35:15-rebirth-INGAME";
    const int Faction=23, Town=247;
    const float Reach=72;
    bool done,layoutReported;
    int aPlatoon=-1,bPlatoon=-1,phase;
    long wallet,merchantA,merchantB,gotA,gotB,last;
    string? counterA,counterB,depotId;
    ScopedShopPorter? a,b;
    ShopPorterStatus sA=new(),sB=new();
    PorterOrderCommand? originalA,originalB;

    internal static void Register(ModContext c)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_MULTI_SAVE") is not {Length:>0} p ||
           !Path.IsPathFullyQualified(p) || !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal))return;
        c.AddSystem("multi-shop-reserve-proof",_=>new MultiShopProof(c.Log,p),SystemAnchor.End);
    }

    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Item).Sum(i=>(long)i.Quantity);
    static ItemInstance One()=>new(){Record=Item,Quantity=1,Width=2,Height=1,StackLimit=1,Section="main"};
    static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
    void Fail(string reason){done=true;log("QA_MULTI_END pass=False "+reason);}

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase) ||
           w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<ConstructionSystem>() is not {} build ||
           w.SystemOf<ProductionSystem>() is not {} production)return;
        var buyerA=new CharacterId(0,0); var buyerB=new CharacterId(1,0);
        if(!w.Characters.TryResolveNext(buyerA,out int playerA) || !w.Characters.TryResolveNext(buyerB,out int playerB) ||
           w.Characters.Cold(playerA) is not {IsPlayer:true,Inventory:{} bagA} ||
           w.Characters.Cold(playerB) is not {IsPlayer:true,Inventory:{} bagB} || ReferenceEquals(bagA,bagB))return;
        var sellerA=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==KeyA);
        var sellerB=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==KeyB);
        if(sellerA is not {Faction:Faction} || sellerB is not {Faction:Faction} || sellerA.Id==sellerB.Id ||
           !w.Characters.TryResolveNext(sellerA.Leader,out int merchantSlotA) ||
           !w.Characters.TryResolveNext(sellerB.Leader,out int merchantSlotB))return;
        var posA=w.Characters.Next[merchantSlotA].Position;var posB=w.Characters.Next[merchantSlotB].Position;
        if(counterA is null || counterB is null || depotId is null)
        {
            var points=new System.Collections.Generic.List<Vector3>();
            var middle=(Flat(posA)+Flat(posB))/2;
            foreach(var center in new[]{Flat(posA),Flat(posB),middle})
             foreach(float d in new[]{10f,20f,35f,50f,65f,85f,115f,150f,205f})
              for(int i=0;i<16;i++){
               float ang=MathF.Tau*i/16;
               var p=center+new Vector2(MathF.Cos(ang),MathF.Sin(ang))*d;
               if(WalkableSpots.Nearest(w.Walkability,p,out var s,27)&&WalkableSpots.GroundLevel(w.Walkability,s) is {} y){
                var v=new Vector3(s.X,y,s.Y);if(!points.Any(k=>Vector3.DistanceSquared(k,v)<9))points.Add(v);}
              }
            var atA=points.Where(v=>Vector3.Distance(v,posA)<55).OrderBy(v=>Vector3.DistanceSquared(v,posA)).Take(12).ToArray();
            var atB=points.Where(v=>Vector3.Distance(v,posB)<55).OrderBy(v=>Vector3.DistanceSquared(v,posB)).Take(12).ToArray();
            var pairs=(from aa in atA from bb in atB where Vector3.Distance(aa,bb)>32
                       orderby Vector3.DistanceSquared(aa,posA)+Vector3.DistanceSquared(bb,posB)
                       select (aa,bb)).Take(1).ToArray();
            if(pairs is not [(var pa,var pb)]){
                if(!layoutReported){layoutReported=true;log($"QA_MULTI_LAYOUT points={points.Count} nearA={atA.Length} nearB={atB.Length}");}
                if(w.Tick>6200)Fail("no safe counter pair after navigation settled");
                return;
            }
            var depotCandidates=points.Where(v=>Vector3.Distance(v,pa)>95 && Vector3.Distance(v,pb)>95 &&
                Vector3.Distance(v,pa)<550 && Vector3.Distance(v,pb)<550)
               .OrderBy(v=>Math.Max(Vector3.DistanceSquared(v,pa),Vector3.DistanceSquared(v,pb))).Take(1).ToArray();
            if(depotCandidates is not [var pd]){Fail("no midpoint depot for both native shops");return;}
            log($"QA_MULTI_LAYOUT picked merchantGap={Vector3.Distance(posA,posB)} depotA={Vector3.Distance(pd,pa)} depotB={Vector3.Distance(pd,pb)}");
            var prior=w.Buildings.All.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            build.Inputs(w,[new DebugPlacePlayerBuildings([
                 new PlannedBuilding(Chest,pa,Quaternion.Identity){TownOwned=true},
                 new PlannedBuilding(Chest,pb,Quaternion.Identity){TownOwned=true},
                 new PlannedBuilding(Chest,pd,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
            var sites=w.Buildings.All.Where(x=>!prior.Contains(x.Id)&&x.Complete&&x.TownBuilt&&x.Owner==Faction&&
                x.TownSiteIndex==Town&&x.Record==Chest).ToArray();
            if(sites.Length!=3){Fail("three owned physical bins were not created");return;}
            var ca=sites.MinBy(s=>Vector3.DistanceSquared(s.Position,pa))!;
            var cb=sites.MinBy(s=>Vector3.DistanceSquared(s.Position,pb))!;
            var dd=sites.MinBy(s=>Vector3.DistanceSquared(s.Position,pd))!;
            if(new[]{ca.Id,cb.Id,dd.Id}.Distinct().Count()!=3){Fail("physical bins did not resolve uniquely");return;}
            if(new[]{ca,cb,dd}.Any(site=>production.Ensure(w,site) is not {Storage:{}} m || !m.Data.IsStorage ||
                !m.Data.Accepts(Item,FcsRecordType.Item))){Fail("native bandage input rejected");return;}
            counterA=ca.Id;counterB=cb.Id;depotId=dd.Id;
            aPlatoon=pop.SpawnPlatoon(w,Faction,"51321-rebirth.mod",Town,Flat(pa),6,16,money:0,maxMembers:1);
            bPlatoon=pop.SpawnPlatoon(w,Faction,"51321-rebirth.mod",Town,Flat(pb),6,16,money:0,maxMembers:1);
            if(aPlatoon<0||bPlatoon<0||aPlatoon==bPlatoon){Fail("two designated native porters unavailable");return;}
            var targetA=(posA+ca.Position)/2;var targetB=(posB+cb.Position)/2;
            log(FormattableString.Invariant($"QA_MULTI_PROVISION buyers ax={targetA.X} az={targetA.Z} bx={targetB.X} bz={targetB.Z}"));
            return;
        }
        if(w.Machines.Find(counterA) is not {Storage:{} shA} || w.Machines.Find(counterB) is not {Storage:{} shB} ||
           w.Machines.Find(depotId) is not {Storage:{} stock} || ReferenceEquals(shA,shB) || ReferenceEquals(shA,stock) || ReferenceEquals(shB,stock) ||
           w.Platoons.Find(aPlatoon) is not {State:PlatoonState.Loaded} na || w.Platoons.Find(bPlatoon) is not {State:PlatoonState.Loaded} nb ||
           w.Squads.Find(na.SquadId) is not {} sa || w.Squads.Find(nb.SquadId) is not {} sb ||
           !w.Characters.TryResolveNext(sa.Leader,out int slotA) || !w.Characters.TryResolveNext(sb.Leader,out int slotB) ||
           w.Characters.Cold(slotA) is not {Inventory:{} cargoA} || w.Characters.Cold(slotB) is not {Inventory:{} cargoB})return;
        if(a is null || b is null)
        {
            if(Vector3.Distance(w.Characters.Next[playerA].Position,posA)>Reach ||
               Vector3.Distance(w.Characters.Next[playerB].Position,posB)>Reach)return;
            if(Count(shA)!=0 || Count(shB)!=0 || Count(stock)!=0 || Count(cargoA)+Count(cargoB)>5 ||
               !PopulationSystem.HoldPlatoon(w,na.Id,"living-economy-bridge",true) ||
               !PopulationSystem.HoldPlatoon(w,nb.Id,"living-economy-bridge",true)){Fail("QA inputs not clean/dedicated");return;}
            foreach(var cargo in new[]{cargoA,cargoB})
             foreach(var lot in cargo.Items.Where(x=>x.Record==Item).ToArray())
              if(!InventoryTransfer.TryMove(cargo,lot,stock,lot.Quantity)){Fail("starter bandage fixture transfer rejected");return;}
            for(int i=(int)Count(stock);i<5;i++)if(!stock.Add(One())){Fail("shared QA depot could not hold five bandages");return;}
            ulong idA=w.LastingIds.GetOrGive(sa.Leader).Value,idB=w.LastingIds.GetOrGive(sb.Leader).Value;
            ulong vendorA=w.LastingIds.GetOrGive(sellerA.Leader).Value,vendorB=w.LastingIds.GetOrGive(sellerB.Leader).Value;
            a=new(new ShopPorterSettings(save,counterA,depotId,Item,idA,3,0,3,Reach,vendorA,5,WarehouseReserve:2),
                new ShopPorterLedger(Item,idA,3,0,2),sA,log);
            b=new(new ShopPorterSettings(save,counterB,depotId,Item,idB,3,0,3,Reach,vendorB,5,WarehouseReserve:2),
                new ShopPorterLedger(Item,idB,3,0,2),sB,log);
            a.Ready(w,true);b.Ready(w,true);
            wallet=w.Player.Money;merchantA=sellerA.Money;merchantB=sellerB.Money;gotA=Count(bagA);gotB=Count(bagB);
            log($"QA_MULTI_READY stock=5 cityReserve=2 buyers=2 vendors=2 porters=2");
        }
        a.SlowWorld(w);b.SlowWorld(w);
        if(phase==0 && sA.Offer is {Stock:{AtCounter:0,AtWarehouse:3},Revision:var revA}
                     && sB.Offer is {Stock:{AtCounter:0,AtWarehouse:3},Revision:var revB})
        {
            originalA=new(buyerA,2,0,3,revA,counterA){Tick=w.Tick};
            a.Inputs(w,[originalA]);
            b.Inputs(w,[new PorterOrderCommand(buyerB,2,0,3,revB,counterB){Tick=w.Tick}]);
            phase=1;
            log($"QA_MULTI_STALE afterA stock={Count(stock)} debited={wallet-w.Player.Money} attemptedB=2");
        }
        if(phase==1 && sB.Offer is {Stock:{AtCounter:0,AtWarehouse:1},Revision:var nextB})
        {
            originalB=new(buyerB,1,0,1,nextB,counterB){Tick=w.Tick};
            b.Inputs(w,[originalB]);
            phase=2;log($"QA_MULTI_REMAINDER B=1 stock={Count(stock)} reservedTown=2");
        }
        if(phase>=1 && w.Tick-last>=1500)
        {
            last=w.Tick;log($"QA_MULTI_TRACE tick={w.Tick} phase={phase} stock={Count(stock)} porterA={Count(cargoA)} porterB={Count(cargoB)} buyerA={Count(bagA)-gotA} buyerB={Count(bagB)-gotB} debit={wallet-w.Player.Money}");
        }
        if(phase==2 && Count(bagA)==gotA+2 && Count(bagB)==gotB+1)
        {
            a.Inputs(w,[originalA!]);b.Inputs(w,[originalB!]);
            bool ok=Count(bagA)==gotA+2 && Count(bagB)==gotB+1 && Count(stock)==2 &&
                 Count(shA)==0 && Count(shB)==0 && Count(cargoA)==0 && Count(cargoB)==0 &&
                 w.Player.Money==wallet-15 && sellerA.Money==merchantA+10 && sellerB.Money==merchantB+5;
            done=true;log($"QA_MULTI_END pass={ok} purchasedA={Count(bagA)-gotA} purchasedB={Count(bagB)-gotB} reserve={Count(stock)} debit={wallet-w.Player.Money} credits={sellerA.Money-merchantA}+{sellerB.Money-merchantB} replayed=true");
        }
    }
}
