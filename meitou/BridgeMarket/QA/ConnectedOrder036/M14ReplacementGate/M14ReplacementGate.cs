namespace LivingEconomyBridge.Qa;

/// Isolated M14 read-only eligibility model. Nothing here transfers a role,
/// claims a corpse, changes wallets, releases a job or authorizes restoration.
internal sealed class M14ReplacementGate
{
    internal enum Role { Vendor,Porter,Keeper,Banker,Soldier,Bandit,Farmer,Engineer,Worker }
    internal enum State { Unknown,Vacant,Eligible,EvidenceExhausted }
    internal enum NativeDecision { Unknown,HasExactSuccessor,ConfirmedNoNativeSuccessor,Protected }
    internal sealed record Scope(object World,object Enterprise,string SaveLineage,string Business,
        string Owner,string Home,Role Role,ulong OldId);
    internal sealed record Footprint(string Goods,long Cash,string Routes,string Custody,string Duties,string Queue);
    internal sealed record Death(ulong NativeId,object OldActor,bool Loaded,bool NativeDead,bool CorpseResolved,
        bool ProtectedRole,bool NativeLeader);
    internal sealed record Candidate(ulong Id,object NativeActor,string Owner,string Home,Role Role,
        bool NativeStorylineSuccessor,bool LoadedAliveEligible);
    internal sealed record Observation(Scope Scope,long Tick,Footprint Enterprise,Death Death,NativeDecision Decision,
        IReadOnlyList<Candidate> Candidates,bool CompleteLiveCensus,bool ExactCommittedFence,bool ColdEnrollmentProven);
    // A one-shot evidence object, not native permissions or a command.
    internal sealed record Evidence(ulong OldId,ulong NewId,Role Role,long Tick);
    readonly Scope expected;
    readonly Footprint baseline;
    readonly long originalTick;
    readonly object old;
    Candidate? pending;
    long pendingTick;
    bool consumed;
    internal M14ReplacementGate(Scope exact,Footprint footprint,long tick,object exactOld)
        =>(expected,baseline,originalTick,old)=(exact,footprint,tick,exactOld);
    static bool Key(string? x)=>x is {Length:>0 and <=4096}&&x==x.Trim()&&!x.Any(char.IsControl);
    bool ValidScope(Scope a)=>a==expected&&ReferenceEquals(a.World,expected.World)&&a.World is not null&&
        ReferenceEquals(a.Enterprise,expected.Enterprise)&&a.Enterprise is not null&&
        Key(a.SaveLineage)&&Key(a.Business)&&Key(a.Owner)&&Key(a.Home)&&Enum.IsDefined(a.Role)&&a.OldId!=0;
    static bool ValidAssets(Footprint f)=>f is not null&&f.Cash>=0&&Key(f.Goods)&&Key(f.Routes)&&Key(f.Custody)&&Key(f.Duties)&&Key(f.Queue);
    internal State Observe(Observation? live)
    {
        if(consumed)return State.EvidenceExhausted;
        pending=null;
        if(live is null||!ValidScope(live.Scope)||originalTick<0||live.Tick<originalTick||live.Tick-originalTick>90||
           !live.ExactCommittedFence||!live.ColdEnrollmentProven||!live.CompleteLiveCensus||
           !ValidAssets(live.Enterprise)||live.Enterprise!=baseline||
           live.Death is not {Loaded:true,NativeDead:true,CorpseResolved:true,ProtectedRole:false,NativeLeader:false} d||
           d.NativeId!=expected.OldId||old is null||!ReferenceEquals(d.OldActor,old)||
           live.Decision is not (NativeDecision.HasExactSuccessor or NativeDecision.ConfirmedNoNativeSuccessor)||
           live.Candidates is not {Count:<=64})return State.Unknown;
        var ids=new HashSet<ulong>();var refs=new HashSet<object>(ReferenceEqualityComparer.Instance);
        foreach(var c in live.Candidates){
            if(c is null||c.Id==0||c.Id==expected.OldId||c.NativeActor is null||ReferenceEquals(c.NativeActor,old)||
               !ids.Add(c.Id)||!refs.Add(c.NativeActor)||!Key(c.Owner)||!Key(c.Home)||!Enum.IsDefined(c.Role))return State.Unknown;
        }
        bool Eligible(Candidate c)=>c.LoadedAliveEligible&&c.Owner==expected.Owner&&c.Home==expected.Home&&c.Role==expected.Role;
        var legitimate=live.Candidates.Where(c=>c.NativeStorylineSuccessor).Take(2).ToArray();
        if(live.Decision==NativeDecision.HasExactSuccessor){
            if(legitimate is not [var native]||!Eligible(native))return State.Unknown;
            pending=native;pendingTick=live.Tick;return State.Eligible;
        }
        // Confirmed native story has no successor; only an unambiguous exact
        // alternative is eligible. Empty means vacancy, not destruction/loss.
        if(legitimate.Length!=0)return State.Unknown;
        var alternatives=live.Candidates.Where(Eligible).Take(2).ToArray();
        if(alternatives.Length==0)return State.Vacant;
        if(alternatives is not [var fallback])return State.Unknown;
        pending=fallback;pendingTick=live.Tick;return State.Eligible;
    }
    internal Evidence? Take(Observation? fresh)
    {
        var before=pending;long tick=pendingTick;
        if(before is null||fresh is null||fresh.Tick<tick||fresh.Tick-tick>1||
           Observe(fresh)!=State.Eligible||pending is not {} now||before!=now||
           !ReferenceEquals(before.NativeActor,now.NativeActor)){pending=null;return null;}
        consumed=true;pending=null;
        return new(expected.OldId,now.Id,expected.Role,fresh.Tick);
    }
}
