using System;
using System.Linq;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

// Called on the simulation thread after resolving the live lot and checking trading rights.
public static class ProcurementSettlement
{
    public static bool TryPurchase(Inventory stock, ItemInstance lot, Inventory cargo, int units,
        long quotedUnitPrice, long currentUnitPrice, ref long buyerFunds, ref long sellerFunds)
    {
        if (ReferenceEquals(stock, cargo) || units <= 0 || currentUnitPrice <= 0 ||
            currentUnitPrice != quotedUnitPrice || buyerFunds < 0 || sellerFunds < 0 ||
            !VanillaPriceScope.Contains(lot.Record) || units > lot.Quantity ||
            !stock.Items.Any(item => ReferenceEquals(item, lot)) ||
            units > buyerFunds / currentUnitPrice)
            return false;

        long price = units * currentUnitPrice;
        if (sellerFunds > long.MaxValue - price)
            return false;

        var purchased = lot.Copy();
        purchased.Quantity = units;
        purchased.Section = "main";

        // Add may place some units even when it returns false.
        if (!cargo.Copy().Add(purchased.Copy()))
            return false;

        if (!cargo.Add(purchased))
            throw new InvalidOperationException("The live cargo diverged from its capacity check.");

        if (units == lot.Quantity)
            stock.Remove(lot);
        else
            lot.Quantity -= units;
        buyerFunds -= price;
        sellerFunds += price;
        return true;
    }
}
