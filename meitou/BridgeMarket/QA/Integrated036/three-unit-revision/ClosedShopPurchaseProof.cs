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
internal sealed class ClosedShopPurchaseProof(Action<string> log,string path) : ITickSystem
{
    const string ShopKey="18.35:17-rebirth-INGAME";
    string? Item;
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
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_PURCHASE_SAVE")) is not {} p)return;
        c.AddSystem("closed-shop-purchase-qa",_=>new ClosedShopPurchaseProof(c.Log,p),SystemAnchor.End);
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
        var candidates=grids.SelectMany(g=>g!.Items.Where(i=>i.Quantity>0 && i.Contents is null && i.StackLimit==1 && i.MaxCharges<=1))
            .GroupBy(i=>i.Record).Where(g=>g.Sum(i=>i.Quantity)>=3).OrderBy(g=>g.First().Width*g.First().Height)
            .Select(g=>g.Key).Distinct().Take(40).ToArray();
        long money0=buyer.Money,seller0=seller.Money;
        if(money0<70){done=true;log($"QA_BUY_END pass=False insufficient test buyer purse {money0}");return;}
        string results="";
        int paid=0;
        long vendor0=0,carry0=0;
        foreach(string candidate in candidates){
            Item=candidate;vendor0=grids.Sum(g=>Count(g!));carry0=Count(cargo);
            if(carry0!=0)continue;
            var result=LocalProcurement.Buy(w,buyer.Leader,ShopKey,candidate,Units,MaxUnit,35,out paid,out int delivery,null,null,true);
            results+=$"{candidate}:{result},";
            if(result==LocalPurchaseResult.Delivered)break;
            if(Count(cargo)!=0 || buyer.Money!=money0 || seller.Money!=seller0){done=true;log("QA_BUY_END pass=False rejected offer changed cargo or purse");return;}
        }
        long vendor1=grids.Sum(g=>Count(g!)), carry1=Count(cargo);
        long total=money0-buyer.Money;
        bool pass=paid==Units && vendor0-vendor1==Units && carry1-carry0==Units && total>0 && seller.Money-seller0==total && !sh.Stock.Items.Any();
        log($"QA_BUY_ATTEMPTS results={results} grid={cargo.Width}x{cargo.Height}");
        var stable=w.LastingIds.GetOrGive(buyer.Leader);
        log($"QA_BUY_END pass={pass} stock={vendor0}->{vendor1} cargo={carry0}->{carry1} buyer={money0}->{buyer.Money} seller={seller0}->{seller.Money} item={Item} total={total} native={pId} stable={stable.Value} range={range} window={sh.Stock.Items.Count}");
        done=true;
    }
}
