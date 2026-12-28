namespace LivingEconomyBridge.Qa;

/// This reducer has no game or file APIs. Every observation must be independently acquired
/// from the actual native owner, inventory, archive, and command stream; it does not grant authority.
internal static class Custody
{
    internal enum Route { NativeNpc, QaPlayer }
    internal enum Destination { StableCarrier, AuthoredDepot }
    internal record Id(string Town, string Source, string Sku, string SourceOwner, string Carrier,
        string DestinationKey, string DestinationOwner, Route Route, Destination Destination);
    internal record Count(int Source, int Carrier, int Depot, int Twin, int BuyerCats, int OwnerCats);
    internal record Before(Id Identity, long Tick, Count Count, bool ActualCivicReceipt,
        bool AuthorityObserved, bool ExactSourceContact, bool NativeVillagerOrPlayerAsDeclared,
        bool NoOtherSameSku, bool DepositOwnerReserved, bool NoUnrelatedStockChange);
    internal record Extract(long Tick, Count Count, int ActualCommands, bool NativeCommandObserved,
        bool NativeRefusedOrCrime, string CanonicalVariant, bool Clean, bool UnrelatedPackUnchanged);
    internal record Store(long Tick, Count Count, int ActualCommands, bool NativeCommandObserved, bool NativeOwnerAndAliasExact,
        bool ActualOrdinaryArrival, bool OpenUnlockedNoBypass, string CanonicalVariant, bool Clean, bool UnrelatedPackUnchanged);
    internal record Cold(Id Identity, string WrittenSaveDigest, string ReadSaveDigest, Count FirstLive, Count IndependentDisk,
        bool SameNativeStableOwnerAndLocation, bool NoOtherActorOrGridSameSku, bool FirstEligibleFrame,
        bool ColdHelperReadOnly, bool AppropriationOrRestore, string LiveCanonicalVariant, string DiskCanonicalVariant);
    internal record Verdict(bool Pass, string Reason);
    private static Verdict Fail(string why)=>new(false,why);
    private static bool Sha(string s)=>s.Length==64&&s.All(c=>char.IsAsciiHexDigitUpper(c));
    internal static Verdict Assess(Before b, Extract ex, Store? store, Cold cold)
    {
        if(b.Identity!=cold.Identity||!b.ActualCivicReceipt||!b.AuthorityObserved||!b.ExactSourceContact||
           !b.NativeVillagerOrPlayerAsDeclared||!b.NoOtherSameSku||!b.NoUnrelatedStockChange||
           b.Count is not {Source:1,Carrier:0,Depot:0,Twin:0}||b.Tick<1||ex.Tick<=b.Tick)
            return Fail("exact produced lot/source authority, contact, and virgin custody not proven");
        if(ex.ActualCommands!=1||!ex.NativeCommandObserved||ex.NativeRefusedOrCrime||!ex.Clean||
           !ex.UnrelatedPackUnchanged||!Sha(ex.CanonicalVariant)||
           ex.Count!=b.Count with {Source=0,Carrier=1})
            return Fail("actual authorized native extraction did not settle 1:0 -> 0:1");
        Count expected=ex.Count;
        if(b.Identity.Destination==Destination.AuthoredDepot)
        {
            if(!b.DepositOwnerReserved||store is not {ActualCommands:1,NativeCommandObserved:true,
                NativeOwnerAndAliasExact:true,ActualOrdinaryArrival:true,OpenUnlockedNoBypass:true,Clean:true,UnrelatedPackUnchanged:true} st||
               st.Tick<=ex.Tick||st.CanonicalVariant!=ex.CanonicalVariant||
               st.Count!=ex.Count with {Carrier=0,Depot=1})
                return Fail("actual native authorized depot deposit did not settle 1:0 -> 0:1");
            expected=st.Count;
        }
        else if(store is not null)return Fail("carrier-only lane cannot claim a depot handoff");
        if(!Sha(cold.WrittenSaveDigest)||cold.WrittenSaveDigest!=cold.ReadSaveDigest||
           !cold.SameNativeStableOwnerAndLocation||!cold.NoOtherActorOrGridSameSku||
           !cold.FirstEligibleFrame||!cold.ColdHelperReadOnly||cold.AppropriationOrRestore||
           cold.LiveCanonicalVariant!=ex.CanonicalVariant||cold.DiskCanonicalVariant!=ex.CanonicalVariant||
           cold.FirstLive!=expected||cold.IndependentDisk!=expected)
            return Fail("exact native disk and first eligible live custody are not equal to one preserved lot");
        return new(true,b.Identity.Route==Route.QaPlayer?
            "native-produced lot survived cold via authorized PLAYER QA custody; NPC logistics unproven":
            "native-produced lot survived cold via independently authorized native NPC custody");
    }
}
