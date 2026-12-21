namespace LivingEconomyBridge.Meitou;

// This is a carrier availability sample, not disposition of the original lot.
internal static class FreightCargoReadiness
{
    internal enum Sample { Unknown, CarrierDead, ExpectedSkuAbsent, ExpectedSkuPresent }
    internal static Sample Classify(bool exactHolder, bool dead, long? units)
        => !exactHolder ? Sample.Unknown : dead ? Sample.CarrierDead : units switch
        {
            0 => Sample.ExpectedSkuAbsent,
            > 0 => Sample.ExpectedSkuPresent,
            _ => Sample.Unknown
        };
    internal static bool MayContinue(Sample s) => s == Sample.ExpectedSkuPresent;
}
