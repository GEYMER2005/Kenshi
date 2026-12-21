using System;
using System.Collections.Generic;
using System.Linq;
using static M10.MerchantChoice;

Key K()=>new(new object());
var now=new Clock(K(),1,15,K());
var a=new Endpoint(K(),K(),K(),K());
var b=new Endpoint(K(),K(),K(),K());
var c=new Endpoint(K(),K(),K(),K());
var state=new State(now,K(),a.Site,K(),K());
Proof P(Confidence confidence=Confidence.Verified)=>new(now.World,now.Frame,now.Epoch,now.Tick,now.Tick+30,Guid.NewGuid(),confidence);
Funds F(Key owner,Key purse,long cats,long held=0)=>new(owner,purse,cats,held,P());
var merchant=F(state.Merchant,state.MerchantPurse,2000,100);
var limits=new Limits(1,2);
var decision=Guid.NewGuid();
var used=new HashSet<Guid>();
Leg L(Endpoint from,Endpoint to,long ask,long bid)
{
    var route=K();var variant=K();
    return new(route,new(Guid.NewGuid(),from,from.Business,K(),K(),variant,3,5,0,ask,P(),P()),
        new(Guid.NewGuid(),to,variant,3,5,bid,F(to.Business,to.Purse,2000),K(),5,P(),P()),
        new(route,from,to,state.Merchant,P()),new(route,state.Merchant,state.ReceivingGrid,variant,3,5,P()),
        new(route,ChargeKind.Operating,10,P()),new(route,ChargeKind.TariffOutsideQuote,10,P()),new(route,ChargeKind.RiskLossBound,15,P()));
}
var x=new Cycle(L(a,b,100,200),L(b,a,80,140));
var y=new Cycle(L(a,c,100,190),L(c,a,100,145));
PlanResult E(params Cycle[] options)=>Evaluate(state,merchant,limits,options,decision,used);
var count=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);count++;Console.WriteLine("PASS "+name);}
void Expect(PlanResult v,Outcome o,string n)=>Check(v.Status==o && (o==Outcome.Ready)==(v.Plan is not null),n+" status="+v.Status);
var baseResult=E(x,y);
Expect(baseResult,Outcome.Ready,"known profitable alternatives");
var plan=baseResult.Plan!;
Check(plan.Chosen==x&&plan.Forward.ConservativeNet==65&&plan.Return.ConservativeNet==25&&plan.ConservativeNet==90&&plan.GrossPurseReserve==250,"precise round-trip costs and gross reserve");
Check(plan.Requests.Count==5&&plan.Requests[0].Cats==250&&plan.Requests.Skip(1).Count(z=>z.Units==3)==2,"requests only: own purse, two lots, two destination amounts");
var flip=y with {Forward=y.Forward with {Bid=y.Forward.Bid with {ExactTotal=290}}};
Check(E(x,flip).Plan?.Chosen==flip,"price change flips choice");
Expect(Revalidate(plan,state,merchant,limits,new[]{x,flip},used),Outcome.Stale,"price change invalidates prior decision");
Expect(Revalidate(plan,state,merchant,limits,new[]{x,y},used),Outcome.Ready,"same exact cohort revalidation");
Expect(E(x with {Return=x.Return with {Operating=x.Return.Operating with {Cats=90}}}),Outcome.Unprofitable,"return must cover its own costs");
Expect(E(x with {Return=x.Return with {Tariff=x.Return.Tariff with {Kind=ChargeKind.Operating}}}),Outcome.Invalid,"tariff cannot alias operating or quote");
Expect(E(x with {Forward=x.Forward with {Risk=x.Forward.Risk with {Proof=P(Confidence.Unknown)}}}),Outcome.Unknown,"unknown risk abstains");
Expect(E(x with {Forward=x.Forward with {Access=x.Forward.Access with {Proof=P(Confidence.Denied)}}}),Outcome.AccessDenied,"access denial abstains");
Expect(E(x with {Forward=x.Forward with {Bid=x.Forward.Bid with {Proof=P(Confidence.Unknown)}}}),Outcome.Unknown,"unaccepted demand abstains");
Expect(E(x with {Forward=x.Forward with {Bid=x.Forward.Bid with {Variant=K()}}}),Outcome.Invalid,"same SKU insufficient without exact variant");
Expect(E(x with {Forward=x.Forward with {Fit=x.Forward.Fit with {UnreservedFit=2}}}),Outcome.Capacity,"fit counts actual unreserved cells");
Expect(E(x with {Forward=x.Forward with {Ask=x.Forward.Ask with {AlreadyHeld=3}}}),Outcome.Capacity,"held-lot units cannot be reserved twice");
Expect(E(x with {Forward=x.Forward with {Bid=x.Forward.Bid with {AcceptedUnitsRemaining=2}}}),Outcome.Capacity,"accepted demand cannot be expanded");
Expect(E(x with {Forward=x.Forward with {Bid=x.Forward.Bid with {BuyerFunds=x.Forward.Bid.BuyerFunds with {Cats=100}}}}),Outcome.Funds,"destination buyer budget insufficient");
Expect(Evaluate(state,merchant with {Cats=249,AlreadyHeld=0},limits,new[]{x},decision,used),Outcome.Funds,"cannot pre-spend forward revenue for return");
Expect(Evaluate(state,merchant with {Cats=350,AlreadyHeld=101},limits,new[]{x},decision,used),Outcome.Funds,"existing merchant reserve not spendable");
Expect(E(x with {Return=x.Return with {Ask=x.Return.Ask with {NativeLot=x.Forward.Ask.NativeLot}}}),Outcome.Invalid,"same physical lot cannot back both legs");
Expect(E(x with {Return=x.Return with {Ask=x.Return.Ask with {NativeLot=new Key(x.Forward.Ask.NativeLot.Native)}}}),Outcome.Invalid,"alternate wrapper cannot hide native lot alias");
Expect(E(x,x),Outcome.Invalid,"duplicate native quote and accepted demand IDs");
Expect(E(y with {Forward=y.Forward with {Risk=y.Forward.Risk with {Proof=y.Forward.Operating.Proof}}}),Outcome.Invalid,"separate cost evidence required");
Expect(E(new Cycle(x.Return,x.Forward)),Outcome.Invalid,"cannot depart other town when merchant is here");
Expect(E(x with {Forward=x.Forward with {Ask=x.Forward.Ask with {Proof=x.Forward.Ask.Proof with {ValidUntil=15}}}}),Outcome.Stale,"expiry boundary fails");
Expect(E(x with {Forward=x.Forward with {Fit=x.Forward.Fit with {Proof=x.Forward.Fit.Proof with {Frame=K()}}}}),Outcome.Stale,"other native frame not current");
Expect(Revalidate(plan,state,merchant,limits,new[]{x,y},new HashSet<Guid>{decision}),Outcome.Replay,"decision replay blocked by supplied ledger");
Expect(Evaluate(state,merchant,limits,new[]{x},Guid.NewGuid(),new HashSet<Guid>{x.Return.Bid.Acceptance}),Outcome.Replay,"new decision nonce cannot reuse used economics");
var tied=new Cycle(L(a,c,100,200),L(c,a,80,140));
Expect(E(x,tied),Outcome.NoUniqueBest,"exact economic tie abstains");
Expect(Revalidate(plan,state,merchant with {Cats=1999},limits,new[]{x,y},used),Outcome.Stale,"live wallet changes invalidate prior decision");
Expect(Evaluate(state with {AtSite=b.Site},merchant,limits,new[]{new Cycle(x.Return,x.Forward)},decision,used),Outcome.Ready,"reverse can be first choice only when merchant is actually there");
Expect(E(x with {Forward=x.Forward with {Ask=x.Forward.Ask with {StockOwner=K()}}}),Outcome.Invalid,"third-party lot does not belong to quoted seller");
Expect(E(x with {Forward=x.Forward with {Ask=x.Forward.Ask with {StockProof=P(Confidence.Unknown)}}}),Outcome.Unknown,"owned physical lot witness cannot be replaced by quote");
Expect(E(x with {Return=x.Return with {Bid=x.Return.Bid with {FitUnits=2}}}),Outcome.Capacity,"return destination actual capacity insufficient");
Console.WriteLine($"PASS {count} structural tests; no native trips, reservations, payments or AI invoked.");
