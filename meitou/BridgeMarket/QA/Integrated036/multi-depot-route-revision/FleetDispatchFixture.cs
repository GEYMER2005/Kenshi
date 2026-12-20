using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Market;
internal sealed class FleetDispatchFixture(Action<string> log,string save):ITickSystem
{
    const string A="1-zone12.35-INGAME",B="2-zone12.35-INGAME",Item="12617-nodes_otto.mod",Owner="living-economy-bridge";
    int a=-1,b=-1;
    bool done;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_FLEET_FIXTURE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal))return;
        c.AddSystem("fleet-dispatch-fixture",_=>new FleetDispatchFixture(c.Log,p),SystemAnchor.End);
    }

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase) ||
           w.SystemOf<PopulationSystem>() is not {} pop ||
           w.Buildings.Find(A) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:244} first ||
           w.Buildings.Find(B) is not {Complete:true,Owner:23,TownBuilt:true,TownSiteIndex:244} second ||
           w.Machines.Find(A) is not {Storage:{} xa} || w.Machines.Find(B) is not {Storage:{} xb})return;
        if(a<0)
        {
            a=pop.SpawnPlatoon(w,23,"51321-rebirth.mod",244,new Vector2(first.Position.X,first.Position.Z),8,22,money:200,maxMembers:2);
            if(a<0){done=true;log("QA_FLEET_FIXTURE_END pass=False first spawner");}
            return;
        }
        if(b<0)
        {
            b=pop.SpawnPlatoon(w,23,"51321-rebirth.mod",244,new Vector2(second.Position.X,second.Position.Z),8,22,money:200,maxMembers:2);
            if(b<0 || b==a){done=true;log("QA_FLEET_FIXTURE_END pass=False second spawner");}
            return;
        }
        if(w.Platoons.Find(a) is not {State:PlatoonState.Loaded} ap || w.Platoons.Find(b) is not {State:PlatoonState.Loaded} bp ||
           w.Squads.Find(ap.SquadId) is not {} sa || w.Squads.Find(bp.SquadId) is not {} sb ||
           sa.Faction!=23 || sb.Faction!=23 || sa.Leader==sb.Leader ||
           !w.Characters.TryResolveNext(sa.Leader,out int ia) || !w.Characters.TryResolveNext(sb.Leader,out int ib) ||
           w.Characters.Cold(ia) is not {IsPlayer:false,InCombat:false,Inventory:{} bagA} ||
           w.Characters.Cold(ib) is not {IsPlayer:false,InCombat:false,Inventory:{} bagB})return;
        long Count(global::Meitou.Simulation.Items.Inventory g)=>NativeFreightRoute.Units(g,Item);
        var lotA=xa.Items.FirstOrDefault(x=>x.Record==Item&&x.Quantity>0);
        var lotB=xb.Items.FirstOrDefault(x=>x.Record==Item&&x.Quantity>0);
        if(Count(xa)!=2 || Count(xb)!=1 || Count(bagA)!=0 || Count(bagB)!=0 ||
           lotA is null || lotB is null ||
           !PopulationSystem.HoldPlatoon(w,ap.Id,Owner,true) || !PopulationSystem.HoldPlatoon(w,bp.Id,Owner,true))
        {done=true;log("QA_FLEET_FIXTURE_END pass=False unexpected starting inventory or hold");return;}
        var stableA=w.LastingIds.GetOrGive(sa.Leader);
        var stableB=w.LastingIds.GetOrGive(sb.Leader);
        var moneyA=sa.Money;var moneyB=sb.Money;
        bool movedA=InventoryTransfer.TryMove(xa,lotA,bagA,1),movedB=InventoryTransfer.TryMove(xb,lotB,bagB,1);
        bool pass=movedA&&movedB&&Count(xa)==1&&Count(xb)==0&&Count(bagA)==1&&Count(bagB)==1&&
            sa.Money==moneyA&&sb.Money==moneyB&&!stableA.IsNone&&!stableB.IsNone&&stableA!=stableB;
        done=true;
        log(FormattableString.Invariant($"QA_FLEET_FIXTURE_END pass={pass} actorA={stableA.Value} actorB={stableB.Value} depotA={first.Id} depotB={second.Id} moneyA={moneyA} moneyB={moneyB} aX={first.Position.X} aY={first.Position.Y} aZ={first.Position.Z} bX={second.Position.X} bY={second.Position.Y} bZ={second.Position.Z} warehouse=1,0 carrier=1,1 total={Count(xa)+Count(xb)+Count(bagA)+Count(bagB)}"));
    }
}
