using LivingEconomyBridge.Meitou;
using S = LivingEconomyBridge.Meitou.FreightCargoReadiness.Sample;
int cases = 0;
void Check(bool exact, bool dead, long? units, S expected, bool active)
{
    var status = FreightCargoReadiness.Classify(exact, dead, units);
    if (status != expected || FreightCargoReadiness.MayContinue(status) != active)
        throw new InvalidOperationException($"{exact}/{dead}/{units}: {status}");
    cases++;
}
Check(false, false, null, S.Unknown, false);
Check(false, true, 0, S.Unknown, false);
Check(false, false, 2, S.Unknown, false);
Check(true, true, 0, S.CarrierDead, false);
Check(true, true, 2, S.CarrierDead, false);
Check(true, true, null, S.CarrierDead, false);
Check(true, false, null, S.Unknown, false);
Check(true, false, -1, S.Unknown, false);
Check(true, false, 0, S.ExpectedSkuAbsent, false);
Check(true, false, 1, S.ExpectedSkuPresent, true);
Check(true, false, 2, S.ExpectedSkuPresent, true);
if (FreightCargoReadiness.MayContinue((S)251)) throw new InvalidOperationException("unknown enum admitted");
cases++;
Console.WriteLine($"M11_LEGACY_CUSTODY_READINESS cases={cases} structuralOnly=True engine=False lossReceipt=False");
