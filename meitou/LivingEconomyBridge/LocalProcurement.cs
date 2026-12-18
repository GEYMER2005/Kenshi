using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

public enum LocalPurchaseResult
{
    Delivered,
    TargetStockMet,
    DestinationUnavailable,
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
        string itemRecord, int units, long quotedUnitPrice, float counterRange, int? targetCargoUnits = null,
        string? destinationSite = null) =>
        Buy(world, carrier, shopBuilding, itemRecord, units, quotedUnitPrice, counterRange, out _, out _, targetCargoUnits, destinationSite);

    internal static LocalPurchaseResult Buy(World world, CharacterId carrier, string shopBuilding,
        string itemRecord, int units, long quotedUnitPrice, float counterRange, out int purchasedUnits, out int deliveryUnits,
        int? targetCargoUnits, string? destinationSite, bool priceIsCeiling = false)
    {
        purchasedUnits = 0;
        deliveryUnits = 0;
        int originalBatch = units;
        int existingCargo = 0;
        int warehouseShortfall = 0;
        var characters = world.Characters;
        if (!float.IsFinite(counterRange) || counterRange <= 0 || units <= 0 ||
            quotedUnitPrice <= 0 || targetCargoUnits is <= 0 ||
            (destinationSite is not null && (string.IsNullOrWhiteSpace(destinationSite) || targetCargoUnits is null)) ||
            string.IsNullOrEmpty(shopBuilding) || !VanillaPriceScope.Contains(itemRecord))
            return LocalPurchaseResult.InvalidOrder;
        if (!characters.TryResolveNext(carrier, out int buyerSlot) || !characters.IsAlive(carrier) ||
            characters.Cold(buyerSlot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } buyer)
            return LocalPurchaseResult.CarrierUnavailable;
        if (targetCargoUnits is int target)
        {
            if (destinationSite is not null)
            {
                if (world.Buildings.Find(destinationSite) is not { Complete: true } building ||
                    building.Owner != buyer.Faction ||
                    world.Machines.Find(destinationSite) is not { Storage: { } storage } machine ||
                    ReferenceEquals(storage, cargo) || !machine.Data.Accepts(itemRecord, FcsRecordType.Item))
                    return LocalPurchaseResult.DestinationUnavailable;

                warehouseShortfall = MissingCargoUnits(storage, itemRecord, target);
                target = warehouseShortfall;
                existingCargo = target - MissingCargoUnits(cargo, itemRecord, target);
            }
            units = Math.Min(units, MissingCargoUnits(cargo, itemRecord, target));
            if (destinationSite is not null)
                units = Math.Min(units, Math.Max(0, originalBatch - existingCargo));
            if (units == 0)
            {
                deliveryUnits = Math.Min(originalBatch, existingCargo);
                return LocalPurchaseResult.TargetStockMet;
            }
        }
        if (world.Squads.Find(buyer.SquadId) is not { } buyerSquad ||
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
        if (priceIsCeiling ? price <= 0 || price > quotedUnitPrice : price != quotedUnitPrice)
            return LocalPurchaseResult.QuoteChanged;
        long buyerFunds = buyerSquad.Money;
        long sellerFunds = sellerSquad.Money;
        if (buyerFunds / price < units)
            return LocalPurchaseResult.InsufficientFunds;
        if (!ProcurementSettlement.TryPurchase(shop.Stock, lot, cargo, units, priceIsCeiling ? price : quotedUnitPrice, price,
            ref buyerFunds, ref sellerFunds))
            return LocalPurchaseResult.SettlementRejected;

        buyerSquad.Money = buyerFunds;
        sellerSquad.Money = sellerFunds;
        purchasedUnits = units;
        deliveryUnits = Math.Min(originalBatch, Math.Min(warehouseShortfall, existingCargo + units));
        return LocalPurchaseResult.Delivered;
    }

    internal static int MissingCargoUnits(Inventory cargo, string itemRecord, int target)
    {
        long onHand = cargo.Items.Where(item => item.Record == itemRecord).Sum(item => (long)item.Quantity);
        if (cargo.Backpack?.Contents is { } bag)
            onHand += bag.Items.Where(item => item.Record == itemRecord).Sum(item => (long)item.Quantity);
        return (int)Math.Max(0, target - onHand);
    }
}
