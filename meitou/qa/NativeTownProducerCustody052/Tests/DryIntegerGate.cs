namespace LivingEconomyBridge.Qa.TownCustody;

/// <summary>Offline-only dry integer counter check. Does not grant movement, authority, or custody.</summary>
public static class DryIntegerGate
{
    public readonly record struct Counts(int Donor,int Carrier,int Target);
    // VerifiedConsumption is separately counted from exact native target/SKU events
    // within the confirmed deposit interval, never inferred from target output or Level.
    public static bool Conserves(Counts before,Counts carried,Counts after,int verifiedConsumption,
        bool exactCompleteEvents,bool unrelatedUnchanged)
    {
        if(!exactCompleteEvents||!unrelatedUnchanged||verifiedConsumption<0||
           before is {Donor:<=0}||before.Carrier!=0||before.Target<0||
           carried.Donor<0||carried.Carrier<=0||carried.Target!=before.Target||
           after.Donor!=carried.Donor||after.Carrier!=0||after.Target<0)return false;
        long lot=(long)before.Donor-carried.Donor;
        return lot==carried.Carrier&&
            lot==(long)after.Target-carried.Target+verifiedConsumption;
    }
}
