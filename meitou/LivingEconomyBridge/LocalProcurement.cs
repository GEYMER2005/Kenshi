using System;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// Resolve and execute during a serial simulation phase, using current shop and squad state.
public static class LocalProcurement
{
    public static bool TryBuy(World world, CharacterId carrier, CharacterId merchant, string shopBuilding,
        string itemRecord, int units, long quotedUnitPrice, float counterRange)
    {
        var characters = world.Characters;
        if (!float.IsFinite(counterRange) || counterRange <= 0 ||
            !characters.TryResolveNext(carrier, out int buyerSlot) ||
            !characters.TryResolveNext(merchant, out int sellerSlot) ||
            !characters.IsAlive(carrier) || !characters.IsAlive(merchant) ||
            characters.Cold(buyerSlot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } buyer ||
            characters.Cold(sellerSlot) is not { IsPlayer: false, InCombat: false } seller ||
            world.Squads.Find(buyer.SquadId) is not { OwnPurse: true } buyerSquad ||
            world.Squads.Find(seller.SquadId) is not { Shop: { } shop } sellerSquad ||
            buyerSquad.Id == sellerSquad.Id ||
            shop.Building != shopBuilding || string.IsNullOrEmpty(shopBuilding) ||
            world.RegardsEnemy(carrier, merchant) || world.RegardsEnemy(merchant, carrier) ||
            Vector3.Distance(characters.Next[buyerSlot].Position, characters.Next[sellerSlot].Position) > counterRange ||
            world.SystemOf<TradeSystem>() is not { } trading)
            return false;

        var matchingLots = shop.Stock.Items.Where(item => item.Record == itemRecord && item.Quantity >= units).Take(2).ToArray();
        if (matchingLots.Length != 1)
            return false;
        var lot = matchingLots[0];
        long price = trading.Market(world).UnitPrice(lot, false, shop.Terms, seller.Faction);
        long buyerFunds = buyerSquad.Money;
        long sellerFunds = sellerSquad.Money;
        if (!ProcurementSettlement.TryPurchase(shop.Stock, lot, cargo, units, quotedUnitPrice, price,
            ref buyerFunds, ref sellerFunds))
            return false;

        buyerSquad.Money = buyerFunds;
        sellerSquad.Money = sellerFunds;
        return true;
    }
}
