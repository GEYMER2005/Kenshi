using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

// Called on the simulation thread after resolving the live lot and checking trading rights.
public static class ProcurementSettlement
{
    public static bool TryPurchase(Inventory stock, ItemInstance lot, Inventory cargo, int units,
        long quotedUnitPrice, long currentUnitPrice, ref long buyerFunds, ref long sellerFunds)
    {
        if (units <= 0 || currentUnitPrice <= 0 ||
            currentUnitPrice != quotedUnitPrice || buyerFunds < 0 || sellerFunds < 0 ||
            !VanillaPriceScope.Contains(lot.Record) ||
            units > buyerFunds / currentUnitPrice)
            return false;

        long price = units * currentUnitPrice;
        if (sellerFunds > long.MaxValue - price || !InventoryTransfer.TryMove(stock, lot, cargo, units))
            return false;
        buyerFunds -= price;
        sellerFunds += price;
        return true;
    }
}
