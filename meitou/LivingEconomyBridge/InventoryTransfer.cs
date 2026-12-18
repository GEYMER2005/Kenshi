using System;
using System.Linq;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

internal static class InventoryTransfer
{
    // Must run in one serial simulation phase so the two grids cannot change between preflight and transfer.
    internal static bool TryMove(Inventory source, ItemInstance lot, Inventory destination, int units)
    {
        if (ReferenceEquals(source, destination) || units <= 0 || units > lot.Quantity ||
            !source.Items.Any(item => ReferenceEquals(item, lot)))
            return false;

        var moved = lot.Copy();
        moved.Quantity = units;
        moved.Section = "main";

        // Add may place some units even when it returns false.
        if (!destination.Copy().Add(moved.Copy()))
            return false;

        if (!destination.Add(moved))
            throw new InvalidOperationException("The destination diverged from its capacity check.");

        if (units == lot.Quantity)
            source.Remove(lot);
        else
            lot.Quantity -= units;
        return true;
    }
}
