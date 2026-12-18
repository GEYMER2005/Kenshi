using System;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

public enum LocalPurchaseResult
{
    Delivered,
    InvalidOrder,
    CarrierUnavailable,
    MerchantUnavailable,
    MissingPurseOrShop,
    Hostile,
    OutOfRange,
    MissingTradeSystem,
    MissingOrAmbiguousLot,
    QuoteChanged,
    InsufficientFunds,
    SettlementRejected,
}

// Resolve and execute during a serial simulation phase, using current shop and squad state.
public static class LocalProcurement
{
    public static LocalPurchaseResult Buy(World world, CharacterId carrier, string shopBuilding,
        string itemRecord, int units, long quotedUnitPrice, float counterRange)
    {
        var characters = world.Characters;
        if (!float.IsFinite(counterRange) || counterRange <= 0 || units <= 0 ||
            quotedUnitPrice <= 0 || string.IsNullOrEmpty(shopBuilding) || !VanillaPriceScope.Contains(itemRecord))
            return LocalPurchaseResult.InvalidOrder;
        if (!characters.TryResolveNext(carrier, out int buyerSlot) || !characters.IsAlive(carrier) ||
            characters.Cold(buyerSlot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } buyer)
            return LocalPurchaseResult.CarrierUnavailable;
        if (world.Squads.Find(buyer.SquadId) is not { OwnPurse: true } buyerSquad ||
            world.Squads.All.Where(squad => squad.Shop?.Building == shopBuilding).Take(2).ToArray()
                is not [{ Shop: { } shop } sellerSquad] ||
            buyerSquad.Id == sellerSquad.Id)
            return LocalPurchaseResult.MissingPurseOrShop;
        var merchant = sellerSquad.Leader;
        if (!characters.TryResolveNext(merchant, out int sellerSlot) || !characters.IsAlive(merchant) ||
            characters.Cold(sellerSlot) is not { IsPlayer: false, InCombat: false } seller ||
            seller.SquadId != sellerSquad.Id)
            return LocalPurchaseResult.MerchantUnavailable;
        if (world.RegardsEnemy(carrier, merchant) || world.RegardsEnemy(merchant, carrier))
            return LocalPurchaseResult.Hostile;
        if (Vector3.Distance(characters.Next[buyerSlot].Position, characters.Next[sellerSlot].Position) > counterRange)
            return LocalPurchaseResult.OutOfRange;
        if (world.SystemOf<TradeSystem>() is not { } trading)
            return LocalPurchaseResult.MissingTradeSystem;

        var matchingLots = shop.Stock.Items.Where(item => item.Record == itemRecord && item.Quantity >= units).Take(2).ToArray();
        if (matchingLots.Length != 1)
            return LocalPurchaseResult.MissingOrAmbiguousLot;
        var lot = matchingLots[0];
        long price = trading.Market(world).UnitPrice(lot, false, shop.Terms, seller.Faction);
        if (price != quotedUnitPrice)
            return LocalPurchaseResult.QuoteChanged;
        long buyerFunds = buyerSquad.Money;
        long sellerFunds = sellerSquad.Money;
        if (buyerFunds / price < units)
            return LocalPurchaseResult.InsufficientFunds;
        if (!ProcurementSettlement.TryPurchase(shop.Stock, lot, cargo, units, quotedUnitPrice, price,
            ref buyerFunds, ref sellerFunds))
            return LocalPurchaseResult.SettlementRejected;

        buyerSquad.Money = buyerFunds;
        sellerSquad.Money = sellerFunds;
        return LocalPurchaseResult.Delivered;
    }
}
