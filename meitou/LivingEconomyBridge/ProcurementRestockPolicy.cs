namespace LivingEconomyBridge.Meitou;

// Hysteresis: wake at a shortage, complete the replenishment to the target, then wait.
// A carrier in transit is handled before this decision; its cargo is not warehouse stock.
public static class ProcurementRestockPolicy
{
    public static bool Active(bool alreadyReplenishing, int warehouseUnits, int low, int target) =>
        low >= 0 && target > low && warehouseUnits >= 0 && warehouseUnits < target &&
        (alreadyReplenishing || warehouseUnits <= low);
}
