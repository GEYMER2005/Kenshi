using System;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;
using EngineShop=global::Meitou.Simulation.Trading.Shop;

namespace LivingEconomyBridge.Market;

// Isolated procurement experiment, not loaded by the shipped project.
internal sealed class OfflineFixtureBuyer(Action<string> log,string path) : ITickSystem
{
    const string ShopKey="18.35:17-rebirth-INGAME";
    const string Item="12617-nodes_otto.mod";
    const int Units=3, Faction=23, Home=247;
    const long MaxUnit=120, StartingMoney=600;
    static readonly PropertyInfo View=typeof(EngineShop).GetProperty("View",BindingFlags.Instance|BindingFlags.NonPublic)
        ?? throw new NotSupportedException("Engine Shop.View required.");
    static readonly PropertyInfo Live=View.PropertyType.GetProperty("Live")??throw new NotSupportedException("Engine ShopView.Live required.");
    int pId=-1;
    bool done;
    string? lastGate;
    long spawnTick,lastWalk;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_OFFLINE_FIXTURE")) is not {} p)return;
        c.AddSystem("offline-fixture-buyer",_=>new OfflineFixtureBuyer(c.Log,p),SystemAnchor.End);
    }
    long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Item).Sum(i=>(long)i.Quantity);

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<PopulationSystem>() is not {} pop || w.SystemOf<TradeSystem>() is not {} trade)return;
        var seller=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==ShopKey);
        var sh=seller?.Shop;
        int merchant=-1;
        string gate=seller is null || sh is null?"seller-not-loaded":
            seller.Faction!=Faction?"seller-faction-"+seller.Faction:
            seller.HomeBuilding?.Key!=ShopKey?"seller-home-"+seller.HomeBuilding?.Key:
            seller.HomeInteriorShown?"home-interior-shown":
            sh.Containers.Count==0?"no-fixtures":
            sh.Stock.Items.Any()?"window-stock-present-"+sh.Stock.Items.Count:
            trade.PublishTrade() is not null?"window-published":
            Live.GetValue(View.GetValue(sh)) is not false?"view-live":
            !w.Characters.TryResolveNext(seller.Leader,out merchant)?"leader-unresolved":
            w.Characters.Cold(merchant) is not {IsPlayer:false,InCombat:false}?"leader-ineligible":
            !w.Characters.IsAlive(seller.Leader)?"leader-not-alive":"ready";
        if(gate!=lastGate){lastGate=gate;log($"QA_BUY_GATE tick={w.Tick} issue={gate}");}
        if(gate!="ready" || sh is null || seller is null)return;
        var grids=sh.Containers.Select(i=>w.Fixtures.Find(i)?.Contents).ToArray();
        if(grids.Any(x=>x is null || ReferenceEquals(x,sh.Stock)) || grids.Distinct().Count()!=grids.Length){
            if(w.Tick>350){log($"QA_BUY_END pass=False physical boxes missing or aliased, count={grids.Length}");done=true;}
            return;
        }
        var counter=w.Characters.Next[merchant].Position;
        if(pId<0)
        {
            pId=pop.SpawnPlatoon(w,Faction,"51321-rebirth.mod",Home,new Vector2(counter.X,counter.Z),8,22,money:StartingMoney,maxMembers:2);
            spawnTick=w.Tick;
            log($"QA_BUY_SPAWN tick={spawnTick} native={pId} vendor={seller.Id} units={grids.Sum(x=>Count(x!))}");
            if(pId<0){done=true;log("QA_BUY_END pass=False spawn refused");}
            return;
        }
        if(w.Platoons.Find(pId) is not {State:PlatoonState.Loaded} p || w.Squads.Find(p.SquadId) is not {} buyer ||
           buyer.Faction!=Faction || !w.Characters.TryResolveNext(buyer.Leader,out int leader) ||
           w.Characters.Cold(leader) is not {IsPlayer:false,InCombat:false,Inventory:{} cargo} npc || !w.Characters.IsAlive(buyer.Leader) ||
           w.RegardsEnemy(buyer.Leader,seller.Leader) || w.RegardsEnemy(seller.Leader,buyer.Leader))return;
        float range=Vector3.Distance(w.Characters.Next[leader].Position,counter);
        if(range>35){
            if(w.Tick>spawnTick+2800){done=true;log($"QA_BUY_END pass=False carrier outside counter range {range}");return;}
            if(w.Tick-lastWalk<120 || w.SystemOf<MovementSystem>() is not {} movement ||
                npc.Fleeing || npc.InSomething!=HeldState.None || npc.Medical is {Incapacitated:true} ||
                !npc.Carrying.IsNone || !npc.CarriedBy.IsNone || npc.OrderQueue.Count!=0)return;
            var order=new OrderEntry(TaskType.MoveCusOrdered,movement){Point=counter,TaskPoint=counter};
            var check=PlayerOrders.CanRun(w,leader,order);
            lastWalk=w.Tick;
            var verdict=check.CanRun?PlayerOrders.Give(w,leader,order,queued:true,show:false).Verdict:check.Verdict;
            log($"QA_BUY_WALK tick={w.Tick} range={range} verdict={verdict}");return;
        }
        if(Count(cargo)!=0 || buyer.Money<60 || !PopulationSystem.HoldPlatoon(w,p.Id,"living-economy-bridge",true))
        {
            done=true;log("QA_OFFLINE_FIXTURE_END pass=False invalid starting carrier or hold refused");return;
        }
        var stable=w.LastingIds.GetOrGive(buyer.Leader);
        var physical=grids.Sum(x=>Count(x!));
        done=true;
        log($"QA_OFFLINE_FIXTURE_READY pass={physical>=2} stable={stable.Value} native={p.Id} merchant={seller.Id} goods={physical} npccargo={Count(cargo)} wallet={buyer.Money} seller={seller.Money} range={range}");
    }
}
