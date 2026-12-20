namespace LivingEconomyBridge.Trading;

internal readonly record struct BusinessRole(string Business, string Role, string Ledger, int Faction)
{
    internal bool Valid => Exact(Business) && Exact(Role) && Exact(Ledger) && Faction >= 0;
    static bool Exact(string value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 160 &&
        value == value.Trim() && !value.Any(char.IsControl);
}
internal enum ExecutorCondition { Unknown, Alive, Unloaded, Pinned, Captured, Injured, VerifiedDead }
internal enum RolePhase { Active, AwaitingAuthority, AwaitingNative, Vacant, ClosedByScenario }
internal enum ScenarioDisposition { Unknown, ClosedOrOwnerReplaced, NativePending, VerifiedNativeSuccessor, ContinuingWithoutNative }
internal readonly record struct ExecutorObservation(BusinessRole Role, long Revision, ulong Actor, ExecutorCondition Condition);
internal readonly record struct RoleAuthority(BusinessRole Role, long Revision, ScenarioDisposition Disposition,
    ulong NativeSuccessor = 0);
internal readonly record struct SuccessorCandidate(ulong Actor, int Faction, bool Existing, bool Living,
    bool Player, bool FactionLeader, bool IncompatiblePost);
internal readonly record struct RoleState(BusinessRole Identity, long Revision, RolePhase Phase,
    ulong Executor, ulong Departed, ulong AwaitingNative);

internal sealed class RoleSuccession
{
    readonly object gate = new();
    RoleState state;
    internal RoleState State { get { lock(gate) return state; } }
    internal RoleSuccession(BusinessRole identity, ulong initialExecutor)
    {
        if(!identity.Valid || initialExecutor==0) throw new ArgumentException("Expected exact role and existing initial executor");
        state = new(identity,0,RolePhase.Active,initialExecutor,0,0);
    }

    // Only the simulation adapter supplies observations of the current bound actor.
    internal bool Observe(ExecutorObservation observation)
    {
        lock(gate)
        {
            if(state.Phase!=RolePhase.Active || state.Revision==long.MaxValue ||
                observation.Role!=state.Identity || observation.Revision!=state.Revision ||
                observation.Actor!=state.Executor || observation.Condition!=ExecutorCondition.VerifiedDead) return false;
            state=state with { Revision=state.Revision+1, Phase=RolePhase.AwaitingAuthority,
                Executor=0, Departed=state.Executor, AwaitingNative=0 };
            return true;
        }
    }

    // Read-only verdict from the adapter over the actual native/scenario owner and exact post.
    // Unknown changes stop promotion; pending native mechanisms are not simulated a second time.
    internal bool Review(RoleAuthority review)
    {
        lock(gate)
        {
            if(state.Phase is RolePhase.Active or RolePhase.ClosedByScenario || state.Revision==long.MaxValue ||
                review.Role!=state.Identity || review.Revision!=state.Revision ||
                !Enum.IsDefined(review.Disposition) ||
                ((review.Disposition==ScenarioDisposition.VerifiedNativeSuccessor)!=(review.NativeSuccessor!=0)) ||
                (review.NativeSuccessor!=0 && review.NativeSuccessor==state.Departed))return false;
            var phase=review.Disposition switch{
                ScenarioDisposition.Unknown=>RolePhase.AwaitingAuthority,
                ScenarioDisposition.ClosedOrOwnerReplaced=>RolePhase.ClosedByScenario,
                ScenarioDisposition.NativePending or ScenarioDisposition.VerifiedNativeSuccessor=>RolePhase.AwaitingNative,
                ScenarioDisposition.ContinuingWithoutNative=>RolePhase.Vacant,
                _=>throw new InvalidOperationException()
            };
            // Ordinary polls do not churn revisions; obsolete actionable tokens remain invalid after
            // any meaningful transition of phase or the specifically verified native successor.
            if(state.Phase==phase && state.AwaitingNative==review.NativeSuccessor)return false;
            state=state with { Revision=state.Revision+1, Phase=phase, AwaitingNative=review.NativeSuccessor };
            return true;
        }
    }

    // The adapter must keep discovery/claims authoritative and atomic across different role ledgers.
    // This model never spawns actors, transfers assets, or claims across roles.
    internal bool TryAssign(BusinessRole expectedRole,long expectedRevision,SuccessorCandidate candidate)
    {
        lock(gate)
        {
            if(expectedRole!=state.Identity || expectedRevision!=state.Revision || state.Revision==long.MaxValue ||
                candidate.Actor==0 || candidate.Actor==state.Departed || candidate.Faction!=state.Identity.Faction ||
                !candidate.Existing || !candidate.Living || candidate.Player || candidate.FactionLeader ||
                candidate.IncompatiblePost)return false;
            bool expected = state.Phase==RolePhase.Vacant ||
                (state.Phase==RolePhase.AwaitingNative && state.AwaitingNative!=0 && state.AwaitingNative==candidate.Actor);
            if(!expected)return false;
            state=state with {Revision=state.Revision+1,Phase=RolePhase.Active,Executor=candidate.Actor,AwaitingNative=0};
            return true;
        }
    }
}

