using System;
namespace BridgeMarket.Wandering;
internal static class LedgerChecks
{
    internal static void Run()
    {
        var allow=new StartStockPolicy.Plan(true,400);
        var deny=new StartStockPolicy.Plan(false,0);
        const string world="world-a";
        const string shop="Shop:Squin/Shop-17";
        const string caravan="FreeCaravan:birth-18";
        var ledger=StartGrantLedger.OpenNew(world,true)!;
        int n=0;
        void Need(bool condition){if(!condition)throw new Exception($"Ledger check {n+1}");++n;}
        Need(ledger is not null);
        Need(StartGrantLedger.OpenNew(world,false) is null);
        Need(StartGrantLedger.Restore(world,null) is null);
        Need(StartGrantLedger.Restore(world,"{") is null);
        Need(!ledger!.TryPrepare(shop,deny));
        Need(ledger.TryPrepare(shop,allow));
        Need(!ledger.TryPrepare(shop,allow));
        var pending=ledger.Snapshot();
        var restored=StartGrantLedger.Restore(world,pending)!;
        Need(restored is not null && restored.Records(shop));
        Need(!restored!.TryPrepare(shop,allow));
        Need(!restored.TryMarkIssued(shop,false));
        Need(restored.TryMarkIssued(shop,true));
        Need(!restored.TryMarkIssued(shop,true));
        Need(!StartGrantLedger.Restore(world,restored.Snapshot())!.TryPrepare(shop,allow));
        Need(StartGrantLedger.Restore("other",pending) is null);
        Need(StartGrantLedger.Restore(world,pending.Replace("\"Version\":1","\"Version\":2")) is null);
        Need(StartGrantLedger.Restore(world,"{\"Version\":1,\"World\":\"world-a\",\"Rows\":[{\"Key\":\"X\",\"Stage\":0},{\"Key\":\"X\",\"Stage\":1}]}") is null);
        Need(restored.TryPrepare(caravan,allow));
        Need(!restored.TryPrepare(" ",allow));
        Console.WriteLine($"PASS: {n} start-grant ledger checks");
    }
}
