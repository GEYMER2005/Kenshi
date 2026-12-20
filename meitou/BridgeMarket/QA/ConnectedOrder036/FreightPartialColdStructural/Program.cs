using LivingEconomyBridge.Market;
var id = new FreightIdentity("route:one", 237, "depot:exact", "lot:exact");
var original = new FreightStart(id, 2, 1, 140, 27);
var afterOne = new FreightSnapshot(id, 1, 2, 140, 27);
var final = afterOne with { CarrierUnits = 0, DepotUnits = 3 };
int checkedCount = 0;
void Check(string name, FreightResume expected, long journal, FreightSnapshot live,
    bool exact = true, bool intent = false, FreightStart? start = null)
{
    var actual = FreightColdFence.Check(start ?? original, journal, live, exact, intent);
    if (expected != actual) throw new Exception($"{name}: {actual}, expected {expected}");
    Console.WriteLine($"PASS {name}");
    checkedCount++;
}
Check("cold partial resumes with only one outstanding", FreightResume.Awaiting, 1, afterOne);
Check("crash after transfer before journal persistence reconciles not repeats", FreightResume.RecoverObservedOne, 0, afterOne, intent: true);
Check("unproven mutation does not reconcile", FreightResume.Reject, 0, afterOne);
Check("completed cold does not unload again", FreightResume.Complete, 2, final);
Check("last unit crash reconciles rather than unloading", FreightResume.RecoverObservedOne, 1, final, intent: true);
Check("another deposit is not counted", FreightResume.Reject, 1, afterOne with { DepotUnits = 3 });
Check("carrier missing only is not delivery", FreightResume.Reject, 1, afterOne with { CarrierUnits = 0 });
Check("wrong carrier", FreightResume.Reject, 1, afterOne with { Identity = id with { Carrier = 238 } });
Check("wrong depot", FreightResume.Reject, 1, afterOne with { Identity = id with { Depot = "depot:nearby" } });
Check("wrong route", FreightResume.Reject, 1, afterOne with { Identity = id with { Route = "route:old" } });
Check("wrong lot", FreightResume.Reject, 1, afterOne with { Identity = id with { Lot = "lot:other" } });
Check("ordinary aggregate SKU cannot prove lot identity", FreightResume.Reject, 1, afterOne, exact: false);
Check("changed squad wallet", FreightResume.Reject, 1, afterOne with { SquadCash = 139 });
Check("changed player wallet", FreightResume.Reject, 1, afterOne with { PlayerCash = 28 });
Check("two observed moves cannot reconcile using one intent", FreightResume.Reject, 0, final, intent: true);
Check("journal ahead of reality", FreightResume.Reject, 2, afterOne, intent: true);
Check("overflow rejects", FreightResume.Reject, 1, afterOne, start: original with { Baseline = long.MaxValue });
Console.WriteLine($"PASS {checkedCount}/17 structural; native adapter, serialization, and gameplay not tested.");
