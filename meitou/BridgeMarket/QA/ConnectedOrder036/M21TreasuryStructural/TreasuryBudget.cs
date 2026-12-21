using System;
using System.Collections.Generic;
using System.Linq;

namespace TreasuryQA;
internal enum Priority { Food=0, Bandages=1, InputAndStart=2, Guard=3, Expansion=4 }
internal enum Evidence { Unknown, NotRequired, Required }
internal enum Decision { Hold, NoNeed, NeedsEarnedIncome, ExactOfferOnly }
internal enum Encumbrance { Restricted, DueDebt, PendingHold }

internal sealed record Block(string Id, Encumbrance Kind, long Cats);
internal sealed record Treasury(string World, string Enterprise, string Payer, long Revision, long AtTick,
    long? Cash, IReadOnlyList<Block> Blocks, IReadOnlyList<string> Assets, bool ExactObservation);
internal sealed record Ask(Guid Quote, string World, Guid Need, string Seller, string SellerWallet, string Payer,
    string ExactVariant, int Units, long Cost, long ReadRevision, long ReadTick, long ValidUntil, bool ExactObservation);
internal sealed record Need(Guid Id, Priority Rank, string ExactVariant, int Units, long Deadline, Evidence Urgency, Ask? Offer);
internal sealed record Proposal(Decision State, Guid Need, Ask? Offer, long Spendable);
internal sealed record Lifecycle(Treasury Observation, bool Insolvent); // Report only, not a balance sheet update.
internal sealed record Receipt(Guid Id, Guid Quote, string World, string Payer, string Seller, string SellerWallet,
    string ExactVariant, int Units, long PriorRevision, long ResultRevision, long Tick,
    long PayerBefore, long PayerAfter, long SellerBefore, long SellerAfter, bool IndependentlyObservedPhysicalHandoff);

internal static class Budget
{
    const long MaxCats=1_000_000_000_000;
    static bool Key(string? x)=>!string.IsNullOrWhiteSpace(x);
    static bool Money(long v)=>v>=0&&v<=MaxCats;
    static bool Frame(Treasury? t)=>t is {Revision:>0,AtTick:>=0, Cash:{} funds, ExactObservation:true, Blocks:{Count:<=1024}, Assets:{Count:<=4096}}&&
      Key(t.World)&&Key(t.Enterprise)&&Key(t.Payer)&&Money(funds)&&
      t.Blocks.All(x=>x is not null&&Key(x.Id)&&Money(x.Cats)&&Enum.IsDefined(x.Kind))&&
      t.Blocks.Select(x=>x.Id).Distinct(StringComparer.Ordinal).Count()==t.Blocks.Count&&
      t.Assets.All(Key)&&t.Assets.Distinct(StringComparer.Ordinal).Count()==t.Assets.Count;
    static bool Fresh(Ask? q, Treasury t, Need n, IReadOnlySet<Guid> used)=>q is {ExactObservation:true,Units:>0,Cost:>0}&&
      q.Quote!=Guid.Empty&&!used.Contains(q.Quote)&&q.World==t.World&&q.Need==n.Id&&q.Payer==t.Payer&&
      Key(q.Seller)&&Key(q.SellerWallet)&&q.Seller!=t.Enterprise&&q.SellerWallet!=t.Payer&&
      q.ExactVariant==n.ExactVariant&&q.Units==n.Units&&Money(q.Cost)&&q.ReadRevision==t.Revision&&
      q.ReadTick==t.AtTick&&q.ValidUntil>q.ReadTick&&q.ValidUntil-q.ReadTick<=600;
    public static Proposal Plan(Treasury? t,IReadOnlyList<Need>? needs,IReadOnlySet<Guid>? used)
    {
        Proposal Hold()=>new(Decision.Hold,Guid.Empty,null,0);
        if(!Frame(t)||t is null||t.Cash is not {} cash||needs is null||needs.Count>1024||used is null)return Hold();
        var copy=needs.ToArray();
        if(copy.Any(n=>n is null||n.Id==Guid.Empty||!Enum.IsDefined(n.Rank)||!Enum.IsDefined(n.Urgency)||
                   !Key(n.ExactVariant)||n.Units is <=0 or >4096||n.Deadline<0)||
           copy.Select(n=>n.Id).Distinct().Count()!=copy.Length)return Hold();
        long blocked=t.Blocks.Sum(x=>x.Cats);
        long left=Math.Max(0,cash-blocked);
        foreach(var n in copy.OrderBy(n=>n.Rank).ThenBy(n=>n.Deadline).ThenBy(n=>n.Id))
        {
            if(n.Urgency==Evidence.NotRequired)continue;
            if(n.Urgency==Evidence.Unknown)return Hold();
            if(!Fresh(n.Offer,t,n,used))return Hold();
            if(left==0)return new(Decision.NeedsEarnedIncome,n.Id,null,0);
            if(n.Offer!.Cost>left)return Hold();  // Do not skip a more urgent need just because a lower one is cheap.
            return new(Decision.ExactOfferOnly,n.Id,n.Offer,left); // No actual hold or dispatch.
        }
        return new(Decision.NoNeed,Guid.Empty,null,left);
    }
    public static bool VerifyReceipt(Treasury? t, Proposal p, Receipt? r, IReadOnlySet<Guid> used)
    {
        if(!Frame(t)||t is null||t.Cash is not {} before||p is not {State:Decision.ExactOfferOnly,Offer:{} q}||
           q.Need!=p.Need||r is not {IndependentlyObservedPhysicalHandoff:true}||r.Id==Guid.Empty||
           r.Id==r.Quote||used.Contains(r.Id)||used.Contains(r.Quote)||p.Spendable!=Math.Max(0,before-t.Blocks.Sum(x=>x.Cats))||
           !Fresh(q,t,new Need(p.Need,Priority.Food,q.ExactVariant,q.Units,t.AtTick,Evidence.Required,q),used)||
           q.Cost>p.Spendable||r.Quote!=q.Quote||r.World!=t.World||r.Payer!=t.Payer||
           r.Seller!=q.Seller||r.SellerWallet!=q.SellerWallet||r.ExactVariant!=q.ExactVariant||r.Units!=q.Units||
           r.PriorRevision!=t.Revision||r.ResultRevision<=r.PriorRevision||r.Tick<t.AtTick||r.Tick>=q.ValidUntil||
           r.PayerBefore!=before||!Money(r.PayerAfter)||!Money(r.SellerBefore)||!Money(r.SellerAfter))return false;
        return r.PayerBefore-r.PayerAfter==q.Cost&&r.SellerAfter-r.SellerBefore==q.Cost;
    }
    public static Lifecycle? SignalInsolvency(Treasury t,bool independentlyObservedClosure)=>Frame(t)&&independentlyObservedClosure
        ?new(t,true):null;
}
