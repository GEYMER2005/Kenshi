using System;

namespace BridgeMarket.Wandering;

// Pure QA policy: no native fill, payment, spawn, or ledger write is performed here.
internal static class StartStockPolicy
{
    internal enum Entity { Town, Shop, FreeCaravan }
    internal enum Entry { FirstWorldPopulation, ConfirmedNewCaravan, ExistingLoad, ZoneActivation, Replacement, RegularRestock }
    internal sealed record Request(Entity Entity, Entry Entry, string StableBusinessKey, bool ExactEngineBirth,
        bool RecordExistsOrOutcomeUnknown, long FoodUnitsAtFullCargo, long UnitPrice,
        long CashCap, long ExistingCash, bool SeenInBirthTransaction);
    internal sealed record Plan(bool AllowNativeInitialGoods, long OpeningCashTopUp);

    internal static Plan Evaluate(Request r)
    {
        if(string.IsNullOrWhiteSpace(r.StableBusinessKey) || !r.ExactEngineBirth ||
           r.RecordExistsOrOutcomeUnknown || r.SeenInBirthTransaction ||
           r.FoodUnitsAtFullCargo<0 || r.UnitPrice<0 || r.CashCap<0 || r.ExistingCash<0)
            return new(false,0);
        bool eligible=r.Entry==Entry.FirstWorldPopulation ||
            r.Entity==Entity.FreeCaravan && r.Entry==Entry.ConfirmedNewCaravan;
        if(!eligible)return new(false,0);
        if(r.Entity==Entity.Town || r.FoodUnitsAtFullCargo==0 || r.UnitPrice==0 || r.CashCap==0)
            return new(true,0);
        long capped=r.FoodUnitsAtFullCargo>r.CashCap/r.UnitPrice
            ? r.CashCap : r.FoodUnitsAtFullCargo*r.UnitPrice;
        return new(true,Math.Max(0,capped-r.ExistingCash));
    }
}
