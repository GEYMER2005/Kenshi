using System;
using static BridgeMarket.Wandering.StartStockPolicy;
namespace BridgeMarket.Wandering;
internal static class BootstrapChecks
{
    internal static void Run()
    {
        var r=new Request(Entity.Shop, Entry.FirstWorldPopulation,"world/town/shop",true,false,40,12,1000,0,false);
        int n=0;
        void Need(bool goods,long cash,Request input) {
            var p=Evaluate(input);
            if(p.AllowNativeInitialGoods!=goods||p.OpeningCashTopUp!=cash)throw new Exception($"Bootstrap case {n+1}: {p}");
            ++n;
        }
        Need(true,480,r);
        Need(true,380,r with {ExistingCash=100});
        Need(true,0,r with {ExistingCash=900});
        Need(true,300,r with {CashCap=300});
        Need(true,0,r with {UnitPrice=0});
        Need(true,300,r with {FoodUnitsAtFullCargo=long.MaxValue,UnitPrice=long.MaxValue,CashCap=300});
        Need(true,0,r with {Entity=Entity.Town});
        Need(true,480,r with {Entity=Entity.FreeCaravan,Entry=Entry.ConfirmedNewCaravan});
        Need(false,0,r with {Entry=Entry.ExistingLoad});
        Need(false,0,r with {Entry=Entry.ZoneActivation});
        Need(false,0,r with {Entry=Entry.RegularRestock});
        Need(false,0,r with {Entry=Entry.Replacement});
        Need(false,0,r with {RecordExistsOrOutcomeUnknown=true});
        Need(false,0,r with {SeenInBirthTransaction=true});
        Need(false,0,r with {ExactEngineBirth=false});
        Need(false,0,r with {StableBusinessKey=""});
        Need(false,0,r with {Entry=Entry.ConfirmedNewCaravan});
        Console.WriteLine($"PASS: {n} start-stock and opening till checks (pure QA)");
    }
}
