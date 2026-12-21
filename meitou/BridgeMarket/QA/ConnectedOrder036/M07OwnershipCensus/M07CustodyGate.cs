namespace LivingEconomyBridge.Qa;

/// Isolated eligibility model, not storage interception, native ownership, a
/// theft bypass, or permission to move, buy or consume items.
internal static class M07CustodyGate
{
    internal sealed record Scope(object World,object Player,object Storage,object Shop,
        string Source,string Site,string StoreOwner,string PlayerId,string Variant,string ExactDepositTag);
    internal enum Owner { PlayerDeposit, Store, Foreign, Ambiguous }
    internal sealed record Lot(object Physical,int Slot,string Variant,Owner Owner,string? Tag,int Units);
    internal sealed record Facts(Scope Scope,long Revision,bool CurrentNativeMaterialization,bool CompleteEnumeration,
        bool NoUnresolvedHeldItem,bool OriginalTheftPolicyUnchanged,IReadOnlyList<Lot> Lots);
    internal sealed class Before
    {
        internal readonly Scope Scope;
        internal readonly long Revision;
        internal readonly long Own;
        internal readonly Lot[] ForeignAndStore;
        internal readonly Lot[] Rows;
        internal Before(Scope scope,long revision,long own,Lot[] foreignAndStore,Lot[] rows)
           =>(Scope,Revision,Own,ForeignAndStore,Rows)=(scope,revision,own,foreignAndStore,rows);
    }
    internal sealed record Plan(long Withdrawn,long RemainingPersonal,long EligibleSurplus,long AcceptedIfCommitted,long Deficit);
    static bool Key(string? x)=>x is {Length:>0 and <=1024}&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool Same(Scope a,Scope b)=>a==b&&ReferenceEquals(a.World,b.World)&&ReferenceEquals(a.Player,b.Player)&&
        ReferenceEquals(a.Storage,b.Storage)&&ReferenceEquals(a.Shop,b.Shop);
    static bool Valid(Scope s)=>s.World is not null&&s.Player is not null&&s.Storage is not null&&s.Shop is not null&&
        !ReferenceEquals(s.Storage,s.Shop)&&Key(s.Source)&&Key(s.Site)&&s.Source!=s.Site&&Key(s.StoreOwner)&&Key(s.PlayerId)&&
        s.StoreOwner!=s.PlayerId&&Key(s.Variant)&&Key(s.ExactDepositTag);
    static (Lot[] Own,Lot[] Else)? Census(Scope expected,Facts? f)
    {
        if(f is not {CurrentNativeMaterialization:true,CompleteEnumeration:true,NoUnresolvedHeldItem:true,
           OriginalTheftPolicyUnchanged:true,Lots:{Count:<=2048}}||f.Revision<0||!Valid(expected)||!Same(expected,f.Scope))return null;
        var refs=new HashSet<object>(ReferenceEqualityComparer.Instance);var slots=new HashSet<int>();
        var own=new List<Lot>();var rest=new List<Lot>();
        foreach(var lot in f.Lots){
            if(lot is null||lot.Physical is null||!refs.Add(lot.Physical)||lot.Slot<0||!slots.Add(lot.Slot)||
               !Key(lot.Variant)||lot.Units is <1 or >4096||
               lot.Owner is not (Owner.PlayerDeposit or Owner.Store or Owner.Foreign))return null;
            bool hasOurTag=lot.Tag==expected.ExactDepositTag;
            // Tag collision or uncertain attribution is Unknown, never foreign or own.
            if(hasOurTag!=(lot.Owner==Owner.PlayerDeposit))return null;
            if(hasOurTag){
                if(lot.Variant!=expected.Variant)return null;
                own.Add(lot);
            }else rest.Add(lot);
        }
        return(own.OrderBy(x=>x.Slot).ToArray(),rest.OrderBy(x=>x.Slot).ToArray());
    }
    internal static Before? Snapshot(Scope expected,Facts? f)
    {
        if(f is null||Census(expected,f) is not {} rows)return null;
        return new(expected,f.Revision,rows.Own.Sum(l=>(long)l.Units),rows.Else,
            [..rows.Own.Concat(rows.Else).OrderBy(l=>l.Slot)]);
    }
    static bool MatchRows(Lot[] a,Lot[] b)=>a.Length==b.Length&&a.Zip(b).All(x=>x.First==x.Second&&
        ReferenceEquals(x.First.Physical,x.Second.Physical));
    // true is entitlement evidence only; it never creates native access.
    internal static bool MayWithdrawOwn(Before prior,Facts? live,long units)
        => live is not null&&units>0&&units<=prior.Own&&live.Revision==prior.Revision&&
           Snapshot(prior.Scope,live) is {} f&&MatchRows(prior.Rows,f.Rows);
    // Buyer authority / exact sale prohibited here. Result is a prospective
    // accounting check conditional on a separate proven native transfer.
    internal static Plan? AfterWithdrawal(Before prior,Facts? live,long observedWithdrawal,long demand)
    {
        if(live is null||observedWithdrawal<0||demand<0||observedWithdrawal>prior.Own||
           live.Revision<prior.Revision||(observedWithdrawal==0)!=(live.Revision==prior.Revision)||
           Snapshot(prior.Scope,live) is not {} f||!MatchRows(prior.ForeignAndStore,f.ForeignAndStore)||
           f.Own!=prior.Own-observedWithdrawal||
           f.Rows.Where(x=>x.Owner==Owner.PlayerDeposit).Any(x=>!prior.Rows.Any(old=>
              old.Owner==Owner.PlayerDeposit&&ReferenceEquals(old.Physical,x.Physical)&&
              x.Units<=old.Units&&(old with{Units=x.Units})==x)))return null;
        var store=f.ForeignAndStore.Where(l=>l.Owner==Owner.Store&&l.Variant==prior.Scope.Variant).Sum(l=>(long)l.Units);
        return new(observedWithdrawal,f.Own,f.Own,store+f.Own,Math.Max(0,demand-store-f.Own));
    }
}
