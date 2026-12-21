using System;
using System.Collections.Generic;
using System.Linq;

namespace M10;

public static class MerchantChoice
{
    // An adapter must already have checked the full native value/reference. This
    // evaluator never interprets game objects or claims a synthetic witness is native.
    public sealed class Key(object native)
    {
        public object Native { get; }=native??throw new ArgumentNullException(nameof(native));
    }
    public enum Confidence { Unknown, Verified, Denied }
    public enum Outcome { Ready, Invalid, Unknown, AccessDenied, Stale, Replay, Capacity, Funds, Unprofitable, NoUniqueBest }
    public enum ChargeKind { Operating, TariffOutsideQuote, RiskLossBound }
    public sealed record Clock(Key World,long Epoch,long Tick,Key Frame);
    public sealed record State(Clock Now,Key Merchant,Key AtSite,Key MerchantPurse,Key ReceivingGrid);
    public sealed record Proof(Key World,Key Frame,long Epoch,long ReadTick,long ValidUntil,Guid Witness,Confidence Confidence);
    public sealed record Endpoint(Key Site,Key Business,Key Actor,Key Purse);
    public sealed record Funds(Key Owner,Key Purse,long Cats,long AlreadyHeld,Proof Proof);
    public sealed record ExactAsk(Guid Quote,Endpoint Seller,Key StockOwner,Key Grid,Key NativeLot,Key Variant,int Units,
        int OnHand,int AlreadyHeld,long ExactTotal,Proof StockProof,Proof Proof);
    // This is an upstream accepted buy-side quote, not deficit, survey, or forecast.
    public sealed record AcceptedBid(Guid Acceptance,Endpoint Buyer,Key Variant,int Units,int AcceptedUnitsRemaining,
        long ExactTotal,Funds BuyerFunds,Key ReceivingGrid,int FitUnits,Proof ReceiveFit,Proof Proof);
    public sealed record Access(Key Route,Endpoint From,Endpoint To,Key Merchant,Proof Proof);
    public sealed record Fit(Key Route,Key Merchant,Key Grid,Key Variant,int Units,int UnreservedFit,Proof Proof);
    public sealed record Charge(Key Route,ChargeKind Kind,long Cats,Proof Proof);
    public sealed record Leg(Key Route,ExactAsk Ask,AcceptedBid Bid,Access Access,Fit Fit,
        Charge Operating,Charge Tariff,Charge Risk);
    public sealed record Cycle(Leg Forward,Leg Return);
    public sealed record Limits(long MinNetPerLeg,long MinNetTotal);
    public sealed record Claim(Key Owner,Key GridOrPurse,Key? Lot,int Units,long Cats,Guid Authority);
    public sealed record LegSummary(long GrossRevenue,long GrossSpend,long ConservativeNet);
    public sealed record PlanResult(Outcome Status,Selection? Plan=null);
    public sealed class Selection
    {
        readonly Cycle[] source;
        public State State {get;}
        public Funds MerchantFunds {get;}
        public Limits Limits {get;}
        public Guid Decision {get;}
        public Cycle Chosen {get;}
        public LegSummary Forward {get;}
        public LegSummary Return {get;}
        public long GrossPurseReserve {get;}
        public long ConservativeNet {get;}
        public long ExpiresAt {get;}
        public IReadOnlyList<Claim> Requests {get;}
        internal Selection(State state,Funds funds,Limits lim,Guid decision,Cycle[] exact,Cycle chosen,
            LegSummary f,LegSummary r,long expires)
        {
            State=state; MerchantFunds=funds; Limits=lim; Decision=decision; source=exact.ToArray();
            Chosen=chosen; Forward=f; Return=r; GrossPurseReserve=f.GrossSpend+r.GrossSpend;
            ConservativeNet=f.ConservativeNet+r.ConservativeNet; ExpiresAt=expires;
            Requests=Array.AsReadOnly(new[]{
                new Claim(state.Merchant,state.MerchantPurse,null,0,GrossPurseReserve,decision),
                new Claim(chosen.Forward.Ask.Seller.Business,chosen.Forward.Ask.Grid,chosen.Forward.Ask.NativeLot,chosen.Forward.Ask.Units,0,chosen.Forward.Ask.Quote),
                new Claim(chosen.Return.Ask.Seller.Business,chosen.Return.Ask.Grid,chosen.Return.Ask.NativeLot,chosen.Return.Ask.Units,0,chosen.Return.Ask.Quote),
                new Claim(chosen.Forward.Bid.Buyer.Business,chosen.Forward.Bid.Buyer.Purse,null,0,chosen.Forward.Bid.ExactTotal,chosen.Forward.Bid.Acceptance),
                new Claim(chosen.Return.Bid.Buyer.Business,chosen.Return.Bid.Buyer.Purse,null,0,chosen.Return.Bid.ExactTotal,chosen.Return.Bid.Acceptance)
            });
        }
        internal bool SameCandidates(Cycle[] x)=>source.SequenceEqual(x);
    }

    const long MaxCats=1_000_000_000_000L,MaxLife=600;
    static bool Exact(Key? a, Key? b)=>a is not null&&ReferenceEquals(a,b);
    // Reject two distinct proof wrappers aliasing one underlying native entity.
    static bool Aliased(Key? a,Key? b)=>a is not null&&b is not null&&ReferenceEquals(a.Native,b.Native);
    static bool ValidMoney(long v)=>v>=0&&v<=MaxCats;
    static bool ValidEndpoint(Endpoint? e)=>e is {Site:{},Business:{},Actor:{},Purse:{}};
    static bool ValidState(State? s)=>s is {Now:{World:{},Frame:{},Epoch:>0,Tick:>=0},Merchant:{},AtSite:{},MerchantPurse:{},ReceivingGrid:{}};
    static Outcome Current(Proof? p,Clock c)
    {
        if(p is null||p.Witness==Guid.Empty||p.Confidence==Confidence.Unknown)return Outcome.Unknown;
        if(!Exact(p.World,c.World)||!Exact(p.Frame,c.Frame)||p.Epoch!=c.Epoch||p.ReadTick!=c.Tick||
           p.ReadTick<0||p.ValidUntil<=c.Tick||p.ValidUntil-p.ReadTick>MaxLife)return Outcome.Stale;
        return p.Confidence switch {Confidence.Verified=>Outcome.Ready, Confidence.Denied=>Outcome.AccessDenied,_=>Outcome.Invalid};
    }
    static Outcome Wallet(Funds? f,Key owner,Key purse,Clock c)
    {
        if(f is null)return Outcome.Unknown;
        var check=Current(f.Proof,c);
        if(check!=Outcome.Ready)return check;
        if(!Exact(f.Owner,owner)||!Exact(f.Purse,purse)||!ValidMoney(f.Cats)||
            !ValidMoney(f.AlreadyHeld)||f.AlreadyHeld>f.Cats)return Outcome.Invalid;
        return Outcome.Ready;
    }
    static IEnumerable<Guid> Tokens(Cycle c)
    {
        yield return c.Forward.Ask.Quote; yield return c.Forward.Bid.Acceptance;
        yield return c.Return.Ask.Quote; yield return c.Return.Bid.Acceptance;
    }
    static (Outcome Status,LegSummary? Summary,long Expiry) Rate(State s,Leg? l)
    {
        static (Outcome,LegSummary?,long) End(Outcome o)=>(o,null,0);
        if(l is not {Route:{},Ask:{StockOwner:{},Grid:{},NativeLot:{},Variant:{}},Bid:{Variant:{},ReceivingGrid:{}},Access:{},Fit:{},Operating:{},Tariff:{},Risk:{}})
            return End(Outcome.Unknown);
        var a=l.Ask;var b=l.Bid;var path=l.Access;var fit=l.Fit;
        if(!ValidEndpoint(a.Seller)||!ValidEndpoint(b.Buyer)||a.Quote==Guid.Empty||b.Acceptance==Guid.Empty||
          !Exact(a.StockOwner,a.Seller.Business)||!Exact(a.Variant,b.Variant)||a.Units!=b.Units||a.Units is <=0 or >4096||
          a.OnHand<0||a.AlreadyHeld<0||a.AlreadyHeld>a.OnHand||b.AcceptedUnitsRemaining<0||fit.UnreservedFit<0||b.FitUnits<0||
          !ValidMoney(a.ExactTotal)||a.ExactTotal==0||!ValidMoney(b.ExactTotal)||b.ExactTotal==0||
          Aliased(a.Seller.Site,b.Buyer.Site)||Aliased(a.Seller.Business,b.Buyer.Business)||
          Aliased(a.Seller.Actor,b.Buyer.Actor)||Aliased(a.Seller.Purse,b.Buyer.Purse)||
          Aliased(s.Merchant,a.Seller.Actor)||Aliased(s.Merchant,b.Buyer.Actor)||
          Aliased(s.MerchantPurse,a.Seller.Purse)||Aliased(s.MerchantPurse,b.Buyer.Purse)||
          Aliased(s.ReceivingGrid,a.Grid)||Aliased(s.ReceivingGrid,b.ReceivingGrid)||Aliased(a.Grid,b.ReceivingGrid)||
          !Exact(path.Route,l.Route)||path.From!=a.Seller||path.To!=b.Buyer||!Exact(path.Merchant,s.Merchant)||
          !Exact(fit.Route,l.Route)||!Exact(fit.Merchant,s.Merchant)||!Exact(fit.Grid,s.ReceivingGrid)||!Exact(fit.Variant,a.Variant)||fit.Units!=a.Units)
            return End(Outcome.Invalid);
        var proofs=new[]{a.Proof,a.StockProof,b.Proof,b.ReceiveFit,path.Proof,fit.Proof,l.Operating.Proof,l.Tariff.Proof,l.Risk.Proof};
        foreach(var p in proofs) {var status=Current(p,s.Now);if(status!=Outcome.Ready)return End(status);}
        if(proofs.Select(p=>p.Witness).Distinct().Count()!=proofs.Length)return End(Outcome.Invalid);
        var bf=Wallet(b.BuyerFunds,b.Buyer.Business,b.Buyer.Purse,s.Now);
        if(bf!=Outcome.Ready)return End(bf);
        if(!Exact(l.Operating.Route,l.Route)||!Exact(l.Tariff.Route,l.Route)||!Exact(l.Risk.Route,l.Route)||
            l.Operating.Kind!=ChargeKind.Operating||l.Tariff.Kind!=ChargeKind.TariffOutsideQuote||
            l.Risk.Kind!=ChargeKind.RiskLossBound||
            !ValidMoney(l.Operating.Cats)||!ValidMoney(l.Tariff.Cats)||!ValidMoney(l.Risk.Cats))
            return End(Outcome.Invalid);
        if(a.Units>a.OnHand-a.AlreadyHeld||b.Units>b.AcceptedUnitsRemaining||fit.Units>fit.UnreservedFit||b.Units>b.FitUnits)
            return End(Outcome.Capacity);
        if(b.ExactTotal>b.BuyerFunds.Cats-b.BuyerFunds.AlreadyHeld)return End(Outcome.Funds);
        var spend=checked(a.ExactTotal+l.Operating.Cats+l.Tariff.Cats+l.Risk.Cats);
        var summary=new LegSummary(b.ExactTotal,spend,checked(b.ExactTotal-spend));
        return (Outcome.Ready,summary,Math.Min(proofs.Min(x=>x.ValidUntil),b.BuyerFunds.Proof.ValidUntil));
    }

    public static PlanResult Evaluate(State? state,Funds? trader,Limits? limits,IReadOnlyList<Cycle>? alternatives,
        Guid decision,IReadOnlySet<Guid>? consumedTokens)
    {
        PlanResult End(Outcome o)=>new(o);
        if(!ValidState(state)||state is null||limits is null||decision==Guid.Empty||
           limits.MinNetPerLeg is <=0 or >MaxCats||limits.MinNetTotal is <=0 or >MaxCats||
           alternatives is null||alternatives.Count is <=0 or >32||consumedTokens is null||consumedTokens.Count>100000)
           return End(Outcome.Invalid);
        if(consumedTokens.Contains(decision))return End(Outcome.Replay);
        var wallet=Wallet(trader,state.Merchant,state.MerchantPurse,state.Now);
        if(wallet!=Outcome.Ready||trader is null)return End(wallet);
        var exact=alternatives.ToArray();
        var ids=new HashSet<Guid>{decision};
        var feasible=new List<(Cycle Cycle,LegSummary F,LegSummary R,long Expires,long Net)>();
        Outcome excluded=Outcome.Unprofitable;
        foreach(var c in exact)
        {
            if(c is not {Forward:{Ask:{},Bid:{}},Return:{Ask:{},Bid:{}}})return End(Outcome.Unknown);
            var (fs,f,fx)=Rate(state,c.Forward);var (rs,r,rx)=Rate(state,c.Return);
            if(fs is Outcome.Unknown or Outcome.Stale or Outcome.Invalid)return End(fs);
            if(rs is Outcome.Unknown or Outcome.Stale or Outcome.Invalid)return End(rs);
            foreach(var token in Tokens(c))
            {
                if(token==Guid.Empty||!ids.Add(token))return End(Outcome.Invalid);
                if(consumedTokens.Contains(token))return End(Outcome.Replay);
            }
            if(!Exact(c.Forward.Ask.Seller.Site,state.AtSite)||c.Forward.Ask.Seller!=c.Return.Bid.Buyer||
                c.Forward.Bid.Buyer!=c.Return.Ask.Seller||Aliased(c.Forward.Route,c.Return.Route)||
                Aliased(c.Forward.Ask.NativeLot,c.Return.Ask.NativeLot)||Aliased(c.Forward.Ask.Grid,c.Return.Ask.Grid))
                return End(Outcome.Invalid);
            if(fs!=Outcome.Ready||rs!=Outcome.Ready||f is null||r is null)
            {excluded=fs!=Outcome.Ready?fs:rs;continue;}
            if(f.GrossSpend+r.GrossSpend>trader.Cats-trader.AlreadyHeld){excluded=Outcome.Funds;continue;}
            var net=checked(f.ConservativeNet+r.ConservativeNet);
            if(f.ConservativeNet<limits.MinNetPerLeg||r.ConservativeNet<limits.MinNetPerLeg||net<limits.MinNetTotal)
                continue;
            feasible.Add((c,f,r,Math.Min(trader.Proof.ValidUntil,Math.Min(fx,rx)),net));
        }
        if(feasible.Count==0)return End(excluded);
        var best=feasible.OrderByDescending(x=>x.Net).ThenBy(x=>x.F.GrossSpend+x.R.GrossSpend).Take(2).ToArray();
        var x=best[0];
        if(best.Length>1&&x.Net==best[1].Net&&x.F.GrossSpend+x.R.GrossSpend==best[1].F.GrossSpend+best[1].R.GrossSpend)
            return End(Outcome.NoUniqueBest);
        return new PlanResult(Outcome.Ready,new Selection(state,trader,limits,decision,exact,x.Cycle,x.F,x.R,x.Expires));
    }

    // Same exact observation only. The caller must enforce replay and atomic native
    // holds in its own proven journal, then obtain independent fresh quotes at delivery.
    public static PlanResult Revalidate(Selection? prior,State? state,Funds? merchant,Limits? limits,
       IReadOnlyList<Cycle>? current,IReadOnlySet<Guid>? consumed)
    {
        if(prior is null||state is null||merchant is null||limits is null||current is null||current.Count>32||consumed is null)
            return new(Outcome.Invalid);
        if(consumed.Contains(prior.Decision)||Tokens(prior.Chosen).Any(consumed.Contains))
            return new(Outcome.Replay);
        var now=current.ToArray();
        if(state.Now.Tick>=prior.ExpiresAt||prior.State!=state||prior.MerchantFunds!=merchant||prior.Limits!=limits||!prior.SameCandidates(now))
            return new(Outcome.Stale);
        var validated=Evaluate(state,merchant,limits,now,prior.Decision,consumed);
        return validated.Plan is {} p&&p.Chosen==prior.Chosen&&p.GrossPurseReserve==prior.GrossPurseReserve
          ?validated : validated.Status==Outcome.Ready?new(Outcome.Stale):validated;
    }
}
