using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

public sealed record LocalSupplierOffer(string Building, int LotUnits, long UnitPrice, float Distance);
public sealed record LocalSupplierChoice(string Building, int Units, long UnitPrice);

public static class LocalSupplierSelection
{
    // Merchants already passed the native eligibility checks. Buy the closest equally cheap lot;
    // a stable building ID breaks any remaining tie, independent of collection order.
    public static LocalSupplierChoice? Pick(IEnumerable<LocalSupplierOffer> offers, int wanted, long budget, long priceCeiling)
    {
        if (wanted <= 0 || budget <= 0 || priceCeiling <= 0)
            return null;
        return offers.Where(o => !string.IsNullOrWhiteSpace(o.Building) && o.LotUnits > 0 &&
                  o.UnitPrice > 0 && o.UnitPrice <= priceCeiling && o.UnitPrice <= budget &&
                  float.IsFinite(o.Distance) && o.Distance >= 0)
            .GroupBy(o => o.Building, StringComparer.Ordinal).Where(g => g.Count() == 1).Select(g => g.First())
            .OrderBy(o => o.UnitPrice).ThenBy(o => o.Distance).ThenBy(o => o.Building, StringComparer.Ordinal)
            .Select(o => new LocalSupplierChoice(o.Building, (int)Math.Min(Math.Min(wanted, o.LotUnits), budget / o.UnitPrice), o.UnitPrice))
            .FirstOrDefault();
    }

    internal static LocalSupplierChoice? Find(World world, CharacterId carrier, string item, int wanted, float radius, long priceCeiling)
    {
        var characters = world.Characters;
        if (!characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false } buyer ||
            world.Squads.Find(buyer.SquadId) is not { } buyingSquad ||
            world.SystemOf<TradeSystem>() is not { } trading)
            return null;
        var market = trading.Market(world);
        Vector3 position = characters.Next[slot].Position;
        List<LocalSupplierOffer> offers = [];
        foreach (var group in world.Squads.All.Where(s => s.Shop?.Building is not null).GroupBy(s => s.Shop!.Building!, StringComparer.Ordinal))
        {
            if (group.Take(2).ToArray() is not [{ Shop: { } shop } seller] || seller.Id == buyingSquad.Id ||
                !characters.TryResolveNext(seller.Leader, out int merchant) || !characters.IsAlive(seller.Leader) ||
                characters.Cold(merchant) is not { IsPlayer: false, InCombat: false } cold || cold.SquadId != seller.Id ||
                world.RegardsEnemy(carrier, seller.Leader) || world.RegardsEnemy(seller.Leader, carrier))
                continue;
            float distance = Vector3.Distance(position, characters.Next[merchant].Position);
            if (!float.IsFinite(distance) || distance > radius)
                continue;
            // Do not guess which stack to settle if there are several lots for the same item.
            var physical=PhysicalLots036.Of(world,trading,shop,seller.HomeInteriorShown,item,1);
            var priced=physical.Select(x=>(x.Lot.Quantity,Price:market.UnitPrice(x.Lot,false,shop.Terms,cold.Faction)))
                .Where(x=>x.Price>0 && x.Price<=priceCeiling && x.Price<=buyingSquad.Money)
                .GroupBy(x=>x.Price).OrderBy(g=>g.Key).FirstOrDefault();
            if(priced is null)continue;
            int units=(int)Math.Min(int.MaxValue,priced.Sum(x=>(long)x.Quantity));
            offers.Add(new LocalSupplierOffer(group.Key,units,priced.Key,distance));
        }
        return Pick(offers, wanted, buyingSquad.Money, priceCeiling);
    }
}
