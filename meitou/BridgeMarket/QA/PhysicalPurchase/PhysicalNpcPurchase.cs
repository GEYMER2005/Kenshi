using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using EngineShop=global::Meitou.Simulation.Trading.Shop;

namespace LivingEconomyBridge.Market;

internal readonly record struct PhysicalPurchase(string Result,int Units,long UnitPrice,long PhysicalBefore,long PhysicalAfter);

/// One serial buy from an existing building container, never the temporary trade window.
/// No route, auto-retry, or reservation is created by a purchase.
internal static class PhysicalNpcPurchase
{
    static readonly PropertyInfo? ShopView=typeof(EngineShop).GetProperty("View",BindingFlags.Instance|BindingFlags.NonPublic);
    static readonly PropertyInfo? ViewLive=ShopView?.PropertyType.GetProperty("Live");

    internal static PhysicalPurchase TryBuy(World world,CharacterId carrier,string building,string record,
        int units,long priceCeiling,float counterRange,int reserveForCity)
    {
        PhysicalPurchase Refuse(string why,long stock=0)=>new(why,0,0,stock,stock);
        if(units<=0 || units>1000 || priceCeiling<=0 || reserveForCity<0 ||
           string.IsNullOrWhiteSpace(building) || string.IsNullOrWhiteSpace(record) ||
           !float.IsFinite(counterRange) || counterRange<=0 ||
           world.Settings.Server is not null || world.Players.Seats.Count!=1 || world.Players.Seats[0].Held is not null)
            return Refuse("invalid-or-unavailable-scope");
        if(!world.Characters.TryResolveNext(carrier,out int cs) ||
           world.Characters.Cold(cs) is not {IsPlayer:false,InCombat:false,Inventory:{} cargo} customer ||
           !world.Characters.IsAlive(carrier) || world.Squads.Find(customer.SquadId) is not {} buyer)
            return Refuse("carrier-unavailable");
        var vendor=world.Squads.All.Where(x=>x.Shop?.Building==building).Take(2).ToArray();
        if(vendor is not [{ Shop:{} shop } seller] || seller.Id==buyer.Id || seller.HomeBuilding?.Key!=building ||
           !world.Characters.TryResolveNext(seller.Leader,out int ss) || !world.Characters.IsAlive(seller.Leader) ||
           world.Characters.Cold(ss) is not {IsPlayer:false,InCombat:false} merchant ||
           world.RegardsEnemy(carrier,seller.Leader) || world.RegardsEnemy(seller.Leader,carrier))
            return Refuse("vendor-unavailable-or-hostile");
        float distance=Vector3.Distance(world.Characters.Next[cs].Position,world.Characters.Next[ss].Position);
        if(!float.IsFinite(distance) || distance>counterRange)return Refuse("counter-out-of-range");
        if(world.SystemOf<TradeSystem>() is not {} trade || seller.HomeInteriorShown || trade.PublishTrade() is not null ||
           shop.Stock.Items.Any() || ViewLive?.GetValue(ShopView?.GetValue(shop)) is not false)
            return Refuse("trade-view-or-legacy-stock-active");

        var boxes=shop.Containers.Select(i=>world.Fixtures.Find(i)?.Contents).ToArray();
        if(boxes.Length==0 || boxes.Any(x=>x is null || ReferenceEquals(x,shop.Stock) || ReferenceEquals(x,cargo)) ||
           boxes.Distinct(ReferenceEqualityComparer.Instance).Count()!=boxes.Length)
            return Refuse("physical-storage-unresolved");

        long Available()=>boxes.Sum(g=>g!.Items.Where(i=>i.Record==record).Sum(i=>(long)i.Quantity));
        long before=Available();
        if(before-(long)reserveForCity<units)return Refuse("city-reserve-or-shortfall",before);
        var selected=boxes.SelectMany(grid=>grid!.Items.Where(i=>i.Record==record && i.Quantity>=units && i.Contents is null)
           .Select(i=>(Grid:grid,Item:i,Price:trade.Market(world).UnitPrice(i,false,shop.Terms,merchant.Faction))))
           .Where(x=>x.Price>0 && x.Price<=priceCeiling)
           .OrderBy(x=>x.Price).FirstOrDefault();
        if(selected.Grid is null)return Refuse("no-single-physical-lot-within-price-ceiling",before);
        long b=buyer.Money,s=seller.Money;
        if(!PurchaseArithmetic.TryPrice(units,selected.Price,b,s,out long cost))
            return Refuse("funds-or-overflow",before);
        if(!LivingEconomyBridge.Meitou.InventoryTransfer.TryMove(selected.Grid,selected.Item,cargo,units))
            return Refuse("cargo-capacity",before);
        buyer.Money=b-cost;
        seller.Money=s+cost;
        return new("delivered",units,selected.Price,before,Available());
    }
}

internal static class PurchaseArithmetic
{
    internal static bool TryPrice(int units,long unitPrice,long buyer,long seller,out long total)
    {
        total=0;
        if(units<=0 || unitPrice<=0 || buyer<0 || seller<0 || units>buyer/unitPrice)return false;
        long cost=units*unitPrice;
        if(seller>long.MaxValue-cost)return false;
        total=cost;
        return true;
    }
}
