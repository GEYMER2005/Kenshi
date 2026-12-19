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
    const string ShopKey="18.35:17-rebirth-INGAME", Item="1914-gamedata.base";
    const int Units=3, Faction=23, Home=247;
    const long MaxUnit=30, StartingMoney=200;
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
    static long CountOf(Inventory grid,string record)=>grid.Items.Where(i=>i.Record==record).Sum(i=>(long)i.Quantity)+
        (grid.Backpack?.Contents?.Items.Where(i=>i.Record==record).Sum(i=>(long)i.Quantity)??0);
    static long Count(Inventory grid)=>CountOf(grid,Item);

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
        var offers=grids.SelectMany(g=>g!.Items.Where(i=>i.Record==Item && i.Quantity>0 && i.Contents is null)
           .Select(i=>(Grid:g!,Lot:i,Price:trade.Market(w).UnitPrice(i,false,sh.Terms,seller.Faction)))).ToArray();
        long vendor0=grids.Sum(g=>Count(g!)), carry0=Count(cargo), money0=buyer.Money, seller0=seller.Money;
        if(carry0!=0 || buyer.Money!=StartingMoney || seller0<0 ||
           offers.Select(o=>o.Lot).Distinct(ReferenceEqualityComparer.Instance).Count()!=offers.Length){
            done=true;log("QA_BUY_END pass=False invalid stock/cargo/purses");return;
        }
        var eligible=offers.Where(o=>o.Price>0 && o.Price<=MaxUnit).OrderBy(o=>o.Price).ToArray();
        bool Fits(Inventory dry,int need)
        {
            foreach(var offer in eligible)
            {
                int take=Math.Min(need,offer.Lot.Quantity);
                var sample=offer.Lot.Copy();sample.Section="main";sample.Quantity=take;
                if(!dry.Add(sample))return false;
                if((need-=take)==0)return true;
            }
            return false;
        }
        int requested=Units;
        if(!Fits(cargo.Copy(),requested))
        {
            var receiver=Enumerable.Range(0,w.Characters.HighWater).Where(n=>w.Characters.Next[n].Alive)
                .Select(n=>w.Characters.Cold(n)).SingleOrDefault(x=>x is {IsPlayer:true})?.Inventory;
            if(receiver is not null)
            {
                for(int i=0;i<cargo.Items.Count;i++)
                {
                    var gear=cargo.Items[i];
                    if(gear.Record==Item || gear.Section!="main" || gear.Contents is not null || gear.Quantity<=0)continue;
                    var trial=cargo.Copy();trial.Items.RemoveAt(i);
                    if(!Fits(trial,requested))continue;
                    long sourceBefore=CountOf(cargo,gear.Record);
                    long escrowBefore=CountOf(receiver,gear.Record);
                    int amount=gear.Quantity;
                    if(!InventoryTransfer.TryMove(cargo,gear,receiver,amount))continue;
                    long sourceAfter=CountOf(cargo,gear.Record);
                    long escrowAfter=CountOf(receiver,gear.Record);
                    // The player's container may use its backpack. This is setup only; no water or money was moved.
                    log($"QA_BUY_ESCROW setupOnly=true record={gear.Record} moved={amount} carrier={sourceBefore}->{sourceAfter} player={escrowBefore}->{escrowAfter}");
                    break;
                }
            }
            if(!Fits(cargo.Copy(),requested) && Fits(cargo.Copy(),requested-1))requested--;
        }
        var plan=new List<(Inventory Grid,ItemInstance Lot,int Quantity,long Price)>();
        int remaining=requested;
        long total=0;
        var dry=cargo.Copy();
        foreach(var offer in eligible)
        {
            int take=Math.Min(remaining,offer.Lot.Quantity);
            long cost=take*offer.Price;
            if(money0-total<cost || seller0>long.MaxValue-total-cost)break;
            var duplicate=offer.Lot.Copy();
            duplicate.Section="main";duplicate.Quantity=take;
            if(!dry.Add(duplicate))break;
            total+=cost;
            plan.Add((offer.Grid,offer.Lot,take,offer.Price));
            if((remaining-=take)==0)break;
        }
        if(remaining!=0){
            done=true;log($"QA_BUY_END pass=False physical offer insufficient remaining={remaining} vendor={vendor0} prices={string.Join(",",offers.Select(o=>$"{o.Lot.Quantity}@{o.Price}"))}");return;
        }
        var saved=plan.Select(x=>x.Grid).Append(cargo).Distinct().Select(grid=>(Live:grid,Backup:grid.Copy())).ToArray();
        foreach(var row in plan)
        {
            if(InventoryTransfer.TryMove(row.Grid,row.Lot,cargo,row.Quantity))continue;
            foreach(var x in saved){x.Live.Items.Clear();x.Live.Items.AddRange(x.Backup.Items);}
            done=true;log("QA_BUY_END pass=False settlement diverged from dry run; rolled back");return;
        }
        buyer.Money=money0-total;
        seller.Money=seller0+total;
        long vendor1=grids.Sum(g=>Count(g!)), carry1=Count(cargo);
        bool pass=vendor0-vendor1==requested && carry1-carry0==requested && money0-buyer.Money==total && seller.Money-seller0==total && !sh.Stock.Items.Any();
        var stable=w.LastingIds.GetOrGive(buyer.Leader);
        log($"QA_BUY_END pass={pass} purchased={requested} requested={Units} stock={vendor0}->{vendor1} cargo={carry0}->{carry1} buyer={money0}->{buyer.Money} seller={seller0}->{seller.Money} prices={string.Join(",",plan.Select(x=>$"{x.Quantity}@{x.Price}"))} total={total} native={pId} stable={stable.Value} range={range} window={sh.Stock.Items.Count}");
        done=true;
    }
}
