using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only bounded planning from fresh exact native quotes and an actual merged
/// recipe bill. It neither purchases nor reserves cargo; callers must fulfil each
/// native quotation under its own rights and re-quote after expiry or changed stock.
internal static class ProcurementBillPlan
{
    internal sealed record Need(string Record,int Required,int PhysicallyAvailable,int HeldForOthers,bool CountConfirmed);
    internal sealed record NativeBid(Guid Quote,string Business,string NativeLot,string Record,string ExactVariant,int Units,
        long TotalCats,float Distance,long ValidUntil,bool NativeSourceWitnessed,bool AuthorizedSeller);
    internal sealed record Intent(IReadOnlyList<NativeBid> Bids,long TotalCats);
    internal enum Result { Invalid, UnknownDestination, CompleteAlready, CannotFill, OverBudget, Ready }
    internal sealed record Answer(Result Status,Intent? Plan=null);
    sealed record Step(long Cats,int Count,NativeBid? Bid,Step? Previous);
    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&x.Trim()==x&&!x.Any(char.IsControl);
    public static Answer Plan(IReadOnlyList<Need> bill,IReadOnlyList<NativeBid> realQuotes,long now,long availableCats)
    {
       Answer End(Result value)=>new(value);
       if(now<0||availableCats<0||bill.Count is <=0 or >128||realQuotes.Count>4096||
          bill.Any(x=>x is null||!Key(x.Record)||x.Required is <=0 or >4096||
            x.PhysicallyAvailable<0||x.HeldForOthers<0||x.HeldForOthers>x.PhysicallyAvailable)||
          bill.Select(x=>x.Record).Distinct(StringComparer.Ordinal).Count()!=bill.Count)
           return End(Result.Invalid);
       if(bill.Any(x=>!x.CountConfirmed))return End(Result.UnknownDestination);
       var outstanding=bill.Select(x=>(x.Record,Missing:Math.Max(0,x.Required-(x.PhysicallyAvailable-x.HeldForOthers))))
          .Where(x=>x.Missing>0).OrderBy(x=>x.Record,StringComparer.Ordinal).ToArray();
       if(outstanding.Length==0)return End(Result.CompleteAlready);
       var valid=realQuotes.Where(q=>q is not null&&q.Quote!=Guid.Empty&&q.NativeSourceWitnessed&&q.AuthorizedSeller&&
          q.ValidUntil>now&&Key(q.Business)&&Key(q.NativeLot)&&Key(q.Record)&&Key(q.ExactVariant,4096)&&q.Units is >0 and <=4096&&
          q.TotalCats is >0 and <=10_000_000_000&&float.IsFinite(q.Distance)&&q.Distance>=0).ToArray();
       // Two rows aliasing the same physical lot are ambiguously represented
       // and may not both be counted. Re-quotation, not optimistic deduplication.
       var ambiguousLots=valid.GroupBy(x=>(x.Business,x.NativeLot)).Where(x=>x.Count()>1).Select(x=>x.Key).ToHashSet();
       var ambiguousTokens=valid.GroupBy(x=>x.Quote).Where(x=>x.Count()>1).Select(x=>x.Key).ToHashSet();
       var choices=valid.Where(x=>!ambiguousLots.Contains((x.Business,x.NativeLot))&&!ambiguousTokens.Contains(x.Quote))
           .ToLookup(x=>x.Record,StringComparer.Ordinal);
       var picks=new List<NativeBid>();long sum=0;
       foreach(var need in outstanding){
          // Consider only real, current, exact native bid quantities. Prices may
          // be nonlinear: partial or expanded sales demand a new native bid.
          var paths=new Step?[need.Missing+1];
          paths[0]=new(0,0,null,null);
          foreach(var offer in choices[need.Record].OrderBy(x=>x.Distance).ThenBy(x=>x.Business,StringComparer.Ordinal)
                     .ThenBy(x=>x.NativeLot,StringComparer.Ordinal).ThenBy(x=>x.Quote)){
             for(int amount=need.Missing;amount>=offer.Units;--amount){
                if(paths[amount-offer.Units] is not {} prior||offer.TotalCats>long.MaxValue-prior.Cats)continue;
                long cats=prior.Cats+offer.TotalCats;
                int count=prior.Count+1;
                if(paths[amount] is {} old&&(old.Cats<cats||old.Cats==cats&&old.Count<=count))continue;
                paths[amount]=new(cats,count,offer,prior);
             }
          }
          if(paths[need.Missing] is not {} best)return End(Result.CannotFill);
          if(best.Cats>long.MaxValue-sum)return End(Result.OverBudget);
          sum+=best.Cats;
          for(Step? cursor=best;cursor?.Bid is {} bid;cursor=cursor.Previous)picks.Add(bid);
       }
       if(sum>availableCats)return End(Result.OverBudget);
       return new(Result.Ready,new(picks.ToArray(),sum));
    }
}
