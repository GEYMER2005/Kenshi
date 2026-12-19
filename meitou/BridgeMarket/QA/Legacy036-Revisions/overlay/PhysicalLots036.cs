using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// 0.36 only: closed-window purchases resolve real fixture grids, never the transient window.
internal static class PhysicalLots036
{
    static readonly PropertyInfo? ShopView=typeof(Shop).GetProperty("View",BindingFlags.Instance|BindingFlags.NonPublic);
    static readonly PropertyInfo? ViewLive=ShopView?.PropertyType.GetProperty("Live");

    internal static IReadOnlyList<(Inventory Grid,ItemInstance Lot)> Of(World world,TradeSystem trade,Shop shop,
        bool homeInteriorShown,string item,int atLeast)
    {
        if(world.Settings.Server is not null || world.Players.Seats.Count!=1 || world.Players.Seats[0].Held is not null ||
           string.IsNullOrEmpty(shop.Building) || homeInteriorShown || trade.PublishTrade() is not null ||
           shop.Stock.Items.Count!=0 || ViewLive?.GetValue(ShopView?.GetValue(shop)) is not false)
            return [];
        var grids=shop.Containers.Select(i=>world.Fixtures.Find(i)?.Contents).ToArray();
        if(grids.Length==0 || grids.Any(g=>g is null || ReferenceEquals(g,shop.Stock)) ||
           grids.Distinct(ReferenceEqualityComparer.Instance).Count()!=grids.Length)return [];
        return grids.SelectMany(g=>g!.Items.Where(i=>i.Record==item && i.Quantity>=atLeast && i.Contents is null)
           .Select(i=>(g!,i))).ToArray();
    }
}
