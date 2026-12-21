
using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Structural policy only. The caller must attest the native route and activation
/// from the original serial callback; config labels, proximity and caller booleans alone
/// are not runtime evidence. Does not install a prefix, construct a shop, fill or save.
internal static class NativeRefillOriginPolicy
{
    internal enum Route { Unknown, NativePeriodicDue, StockSquadMakeShopRefill, OtherDirectRefill }
    internal enum ScopeStatus { Unknown, VerifiedUnmanaged, ConfiguredManaged, VerifiedManaged }
    internal enum PhysicalStatus { Unknown, VerifiedEmpty, VerifiedNonEmpty }
    internal enum Relation { Unknown, SameNativeShop, NativeSameHomeSuccessor }
    internal enum Decision { LeaveNative, PermitOneVerifiedGenesis, BlockExistingPeriodic, BlockProvenSubsequentDirect, HoldManagedUnknown }

    // The native save identifier is absent only for a real NewGame. A named Save As
    // must not adopt a parent's licence by string equivalence; its own authoritative
    // save fence must be constructed upstream, which this policy cannot do.
    internal sealed record Fence(string Lineage,string? ExactNamedSave,string Business,string NativeHome,string OwnerFaction,string NativeTemplate);
    internal sealed record Open(Fence Extracted,object NativeWorld,object NativeHome,object NativeShop,long Tick,
        long LedgerRevision,ulong SellerStable,PhysicalStatus Physical);
    internal sealed record Prior(Open Installed,bool NativeActivated,bool HomeOwnerTemplateVerified);
    internal sealed record Successor(ulong OldSeller,ulong NewSeller,long PriorMedicalDeathTick,bool MedicalDead,
        bool NativePredecessorLinked,bool NativeSuccessorSpawned,bool SuccessorAliveAndPersistent);
    internal sealed record Request(Route NativeRoute,ScopeStatus Management,Fence Licensed,Open Current,
        bool ExactNormalOrigin, bool NativeStartKindNewGame,bool NativeWorldHadNoSave,bool FirstNativeActivationForHome,
        Relation ShopRelation,Prior? PriorActivation,Successor? VendorSuccessor);

    // Low-level policy opinions, never permission to directly execute any native
    // method. Unknown does not authorize emitting, skipping or replaying a refill.
    internal readonly record struct Result(Decision Choice, string Reason);
    static bool Text(string? x)=>!string.IsNullOrWhiteSpace(x)&&x.Length<=512&&x==x.Trim()&&
         Array.TrueForAll(x.ToCharArray(),c=>!char.IsControl(c));
    static bool Valid(Fence f)=>Text(f.Lineage)&&Text(f.Business)&&Text(f.NativeHome)&&Text(f.OwnerFaction)&&Text(f.NativeTemplate)&&
         (f.ExactNamedSave is null||Text(f.ExactNamedSave));
    static bool Known(PhysicalStatus p)=>p is PhysicalStatus.VerifiedEmpty or PhysicalStatus.VerifiedNonEmpty;
    static Result Hold(string why)=>new(Decision.HoldManagedUnknown,why);
    internal static Result Evaluate(RestockAuthority.Ledger row,RestockAuthority.Observation legacy,Request req)
    {
        if(req.Management==ScopeStatus.VerifiedUnmanaged)return new(Decision.LeaveNative,"verified-outside-managed-scope");
        if(req.Management!=ScopeStatus.VerifiedManaged)return Hold("owned-scope-unattested");
        var c=req.Current;var f=req.Licensed;
        if(!req.ExactNormalOrigin||!Valid(f)||f!=c.Extracted||c.NativeWorld is null||c.NativeHome is null||
           c.NativeShop is null||c.Tick<0||row.Revision<0||row.FillWitness<0||c.LedgerRevision!=row.Revision||
           row.State==RestockAuthority.Stage.Hold||legacy.NativeFillCount<0||row.WorldLineage!=f.Lineage||
           row.NativeBusiness!=f.Business||legacy.WorldLineage!=f.Lineage||legacy.NativeBusiness!=f.Business||
           !legacy.OwnedScopeAttested)return Hold("exact-native-lifecycle-fence-not-attested");
        if(!Known(c.Physical)||!legacy.CompletePhysicalEvidence)return Hold("physical-source-unknown");
        if(req.NativeRoute==Route.NativePeriodicDue)
        {
            // Periodic integration retains the existing proof policy; this branch
            // only translates its verdict and cannot authorize genesis off-route.
            var known=RestockAuthority.Decide(row,legacy);
            return known==RestockAuthority.Decision.BlockPeriodicForThisScope
                ?new(Decision.BlockExistingPeriodic,"existing-periodic-policy")
                :Hold("existing-periodic-policy-unattested");
        }

        if(req.NativeRoute==Route.StockSquadMakeShopRefill&&row.State==RestockAuthority.Stage.GenesisPending)
        {
            if(f.ExactNamedSave is not null||!req.NativeStartKindNewGame||!req.NativeWorldHadNoSave||
               !req.FirstNativeActivationForHome||req.PriorActivation is not null||req.VendorSuccessor is not null||
               req.ShopRelation!=Relation.Unknown||c.Physical!=PhysicalStatus.VerifiedEmpty)return Hold("not-exact-first-new-world-creation");
            return RestockAuthority.Decide(row,legacy)==RestockAuthority.Decision.PermitOneVerifiedGenesis
                ?new(Decision.PermitOneVerifiedGenesis,"existing-one-shot-genesis-proof")
                :Hold("unattested-genesis-counter-or-state");
        }

        if(row.State!=RestockAuthority.Stage.Managed||row.FillWitness<=0||req.NativeRoute is not(Route.StockSquadMakeShopRefill or Route.OtherDirectRefill)||
           req.NativeStartKindNewGame!=req.NativeWorldHadNoSave||req.FirstNativeActivationForHome||
           (req.NativeWorldHadNoSave!=(f.ExactNamedSave is null))||req.PriorActivation is not {NativeActivated:true,HomeOwnerTemplateVerified:true} p)
            return Hold("previous-managed-native-activation-missing");
        var old=p.Installed;
        if(old.Extracted!=f||old.Tick<0||old.Tick>=c.Tick||old.LedgerRevision!=c.LedgerRevision||
           !ReferenceEquals(old.NativeWorld,c.NativeWorld)||!ReferenceEquals(old.NativeHome,c.NativeHome)||
           old.NativeShop is null||!Known(old.Physical)||old.SellerStable==0||c.SellerStable==0)
            return Hold("previous-native-lineage-home-or-seller-unknown");

        // A Shop constructed by MakeShop cannot be the exact same live object.
        // Do not identify it by current owner/name or the zero-fill count.
        if(req.ShopRelation==Relation.SameNativeShop)
        {
            if(req.NativeRoute==Route.StockSquadMakeShopRefill||req.VendorSuccessor is not null||
               !ReferenceEquals(old.NativeShop,c.NativeShop)||old.SellerStable!=c.SellerStable||
               legacy.NativeFillCount!=row.FillWitness||row.FillWitness<=0)
                return Hold("same-shop-native-reference-or-counter-drift");
            return new(Decision.BlockProvenSubsequentDirect,"active-managed-shop-direct-refill-is-not-genesis");
        }
        if(req.ShopRelation==Relation.NativeSameHomeSuccessor&&req.VendorSuccessor is
            {MedicalDead:true,NativePredecessorLinked:true,NativeSuccessorSpawned:true,SuccessorAliveAndPersistent:true} v&&
            v.OldSeller==old.SellerStable&&v.NewSeller==c.SellerStable&&v.OldSeller!=v.NewSeller&&
            v.PriorMedicalDeathTick>=old.Tick&&v.PriorMedicalDeathTick<c.Tick&&
            (req.NativeRoute!=Route.StockSquadMakeShopRefill||!ReferenceEquals(old.NativeShop,c.NativeShop)))
            return new(Decision.BlockProvenSubsequentDirect,"exact-native-successor-is-not-first-world-stock");
        return Hold("successor-or-direct-hook-origin-unknown");
    }
}
