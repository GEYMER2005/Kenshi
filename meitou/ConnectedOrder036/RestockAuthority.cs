using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only chooses a policy for an explicitly authorized store/caravan already bound to
/// a physical world lineage. This does not patch engine stock or create inventory.
internal static class RestockAuthority
{
    internal enum Stage { Unverified, GenesisPending, GenesisInFlight, Managed, Hold }
    internal enum Decision { LeaveNative, PermitOneVerifiedGenesis, BlockPeriodicForThisScope, StopManagedActions }
    internal sealed record Ledger(string WorldLineage,string NativeBusiness,Stage State,long Revision,int FillWitness);
    internal sealed record Observation(string WorldLineage,string NativeBusiness,bool OwnedScopeAttested,
        bool CompletePhysicalEvidence,bool VerifiedNewWorldSpawn,int NativeFillCount);

    static bool Exact(Ledger row,Observation e)=>!string.IsNullOrWhiteSpace(row.WorldLineage)&&
        !string.IsNullOrWhiteSpace(row.NativeBusiness)&&string.Equals(row.WorldLineage,e.WorldLineage,StringComparison.Ordinal)&&
        string.Equals(row.NativeBusiness,e.NativeBusiness,StringComparison.Ordinal)&&row.Revision>=0&&row.FillWitness>=0&&e.NativeFillCount>=0;
    internal static Decision Decide(Ledger row,Observation e)
    {
        if(!e.OwnedScopeAttested)return Decision.LeaveNative;
        if(!Exact(row,e)||!e.CompletePhysicalEvidence||row.State==Stage.Hold||
           (row.State==Stage.Managed&&e.NativeFillCount!=row.FillWitness))return Decision.StopManagedActions;
        if(row.State==Stage.Managed)return Decision.BlockPeriodicForThisScope;
        if(row.State==Stage.GenesisPending&&e.VerifiedNewWorldSpawn&&row.FillWitness==0&&e.NativeFillCount==0)
            return Decision.PermitOneVerifiedGenesis;
        return Decision.StopManagedActions;
    }
    // The host must persist/replace this ledger in the same serial tick before
    // opening the native callback. A stale copy does not authorize another refill.
    internal static Ledger? BeginGenesis(Ledger row,Observation e)
        => Decide(row,e)==Decision.PermitOneVerifiedGenesis&&row.Revision<long.MaxValue
             ? row with {State=Stage.GenesisInFlight,Revision=row.Revision+1} : null;
    internal static Ledger? AcceptGenesisReceipt(Ledger pending,Observation first,bool sameExactNativeCallback,int before)
    {
        // Witness belongs to the single observed committed native refill, not an
        // inferred 'zero stock' or a counter read after losing the source.
        if(!Exact(pending,first)||pending.State!=Stage.GenesisInFlight||!first.OwnedScopeAttested||
           !first.CompletePhysicalEvidence||!first.VerifiedNewWorldSpawn||!sameExactNativeCallback||
           before!=0||pending.FillWitness!=0||first.NativeFillCount!=1||pending.Revision==long.MaxValue)return null;
        return pending with {State=Stage.Managed,Revision=pending.Revision+1,FillWitness=1};
    }
    internal static Ledger? EnrollExisting(Observation existing,long revision)
    {
        if(!existing.OwnedScopeAttested||!existing.CompletePhysicalEvidence||existing.NativeFillCount<=0||revision<0||
           string.IsNullOrWhiteSpace(existing.WorldLineage)||string.IsNullOrWhiteSpace(existing.NativeBusiness))return null;
        return new(existing.WorldLineage,existing.NativeBusiness,Stage.Managed,revision,existing.NativeFillCount);
    }
}
