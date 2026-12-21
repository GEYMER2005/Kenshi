using System;
using BridgeMarket.QA;
using F=BridgeMarket.QA.MultiTripFence;

int checks=0;
void Check(bool a,string why){if(!a)throw new InvalidOperationException(why);checks++;}
var roots=new object[]{new(),new(),new(),new(),new(),new()};
F.Order Order(int n)=>new(Guid.NewGuid(),Guid.NewGuid(),"save","site","owner","exact variant",71,72,73,n,13,35,10);
F.Context C(F.Order o,long t)=>new(o,t,roots[0],roots[1],roots[2],roots[3],roots[4],roots[5]);
F.Evidence E(F.Context c,F.Amount a,F.Mark? m=null)=>new(c,a,true,true,true,true,m);
F.Amount Start(F.Order o)=>new(o.Units,0,45,2,2000,3100);
(F.Cargo,F.Money) Delivery(F.Order o,F.Mark m,F.Amount a,long tick) {
    var c=C(o,tick);long q=a.Carrier*billUnit(o);
    var b=a with {Carrier=0,BuyerGoods=a.BuyerGoods+a.Carrier,BuyerCats=a.BuyerCats-q,SellerCats=a.SellerCats+q};
    return(new(E(c,a,m),E(c,b)),new(c,c,a.BuyerCats,b.BuyerCats,a.SellerCats,b.SellerCats,true));
}
long billUnit(F.Order o)=>o.UnitPrice;
F.Cargo Load(F.Order o,F.Mark m,F.Amount a,int units,long tick) {
    var c=C(o,tick);return new(E(c,a),E(c,a with {Escrow=a.Escrow-units,Carrier=units},m));
}
void Conservation(F f,string label) {var s=f.State;Check(s.Parent.Units==s.Reserved+s.Paid+s.Returned+(s.Active?.Units??0),label);}
void Run(int total,int[] steps){
    var o=Order(total);var a=Start(o);var f=F.Open(o,E(C(o,0),a))!;long tick=1;int seq=0;
    foreach(int units in steps){
        var m=new F.Mark(o.Id,++seq);var pickup=Load(o,m,a,units,tick++);
        Check(f.Load(m,units,units,f.State.Revision,pickup,true)==F.Outcome.Applied,"load exact custody");
        Conservation(f,"in transit conservation");
        a=pickup.After.Amount;
        Check(a.BuyerCats==pickup.Before.Amount.BuyerCats&&a.SellerCats==pickup.Before.Amount.SellerCats,"load no debit");
        var saved=f.State;
        Check(F.Restore(o,saved,E(C(o,tick),a,m),false) is null,"no independent native fence");
        f=F.Restore(o,saved,E(C(o,tick),a,m),true)!;
        Check(f is not null,"cold unpaid trip resumes structurally");
        var (handoff,money)=Delivery(o,m,a,tick++);
        long rev=f!.State.Revision;
        Check(f.Handoff(m,rev,handoff,money,true)==F.Outcome.Applied,"exact audited handoff");
        Conservation(f,"settled conservation");
        Check(f.Handoff(m,rev,handoff,money,false)==F.Outcome.Refused,"same trip/revision replay");
        a=handoff.After.Amount;
        f=F.Restore(o,f.State,E(C(o,tick),a),true)!;
        Check(f is not null,"cold paid trip resumes structurally");
        Check(f!.Handoff(m,rev,handoff,money,false)==F.Outcome.Refused,"cold receipt replay refused");
    }
    Check(f.State.Paid==total&&f.State.Reserved==0&&f.State.Active is null&&f.State.Returned==0&&f.State.Receipts.Length==steps.Length,"complete exactly");
    Check(a.BuyerCats==2000-total*13&&a.SellerCats==3100+total*13&&a.BuyerGoods==45+total,"terminal goods/cats");
}
Run(50,[23,27]);
Run(100,[12,35,21,32]);
var o=Order(50);var start=Start(o);var m=new F.Mark(o.Id,1);
F New()=>F.Open(o,E(C(o,0),start))!;
var l=Load(o,m,start,17,1);
var f=New();
Check(F.Open(o,E(C(o,0),start) with{ExactLot=false}) is null,"missing exact lot");
Check(F.Open(o,E(C(o,0),start) with{AllLocationsKnown=false}) is null,"unknown unloaded custody");
Check(F.Open(o,E(C(o,0),start) with{PersistedCustody=false}) is null,"archive custody unknown");
Check(F.Open(o,E(C(o,0),start with{Escrow=49})) is null,"short escrow");
Check(f.Load(m,17,16,0,l,false)==F.Outcome.Refused,"unverified capacity");
Check(f.Load(m with{Sequence=2},17,17,0,l,false)==F.Outcome.Refused,"skipped trip");
Check(f.Load(m,17,17,0,l with{After=l.After with{Context=l.After.Context with{Site=new()}}},false)==F.Outcome.Refused,"cross grid ref");
Check(f.Load(m,17,17,0,l,true)==F.Outcome.Applied,"first test trip");
var swapped=C(o,2) with{Site=new()};
var foreign=new F.Cargo(E(swapped,l.After.Amount,m),E(swapped,l.After.Amount,m));
Check(f.Handoff(m,1,foreign,null,false)==F.Outcome.Refused,"both current sides substituted across same mounted runtime");

Check(f.Load(m with{Sequence=2},17,17,1,l,false)==F.Outcome.Refused,"only one active");
Check(F.Restore(o,f.State,E(C(o,2),l.After.Amount,m with{Sequence=2}),true) is null,"wrong cold marker");
var (h,bill)=Delivery(o,m,l.After.Amount,2);
var low=l.After.Amount with{BuyerCats=3};
var no=new F.Cargo(E(C(o,2),low,m),E(C(o,2),low,m));
Check(f.Handoff(m,1,no,null,false)==F.Outcome.WaitNoFunds,"funds missing before effects; no debit/no advance");
Check(f.State.Paid==0&&f.State.Active?.Units==17,"retain loaded amount");
Check(f.Handoff(m,0,h,bill,false)==F.Outcome.Refused,"stale revision");
Check(f.Handoff(m,1,h with{After=h.After with{Context=h.After.Context with{Tick=3}}},bill,false)==F.Outcome.Refused,"different tick");
Check(f.Handoff(m,1,h with{After=h.After with{Context=h.After.Context with{Parent=o with{Owner="other"}}}},bill,false)==F.Outcome.Refused,"foreign owner");
Check(f.Handoff(m,1,h with{After=h.After with{Amount=h.After.Amount with{BuyerCats=h.Before.Amount.BuyerCats,SellerCats=h.Before.Amount.SellerCats}}},null,true)==F.Outcome.Frozen,"post-drop pre-pay freeze");
Check(f.Handoff(m,1,h,bill,true)==F.Outcome.Frozen,"no retry from in-flight ambiguity");
Check(f.ReturnUnpaid(1,h,false)==F.Outcome.Frozen,"no return/refund after ambiguous effect");
Check(F.Restore(o,f.State,E(C(o,2),l.After.Amount,m),true) is null,"frozen image cannot cold resume");
foreach(var corrupted in new[]{bill with{BuyerAfter=bill.BuyerAfter+1},bill with{SellerAfter=bill.SellerAfter+1},
   bill with{PairedNative=false},bill with{Before=bill.Before with{SellerPurse=new()}}}) {
    f=New();Check(f.Load(m,17,17,0,l,true)==F.Outcome.Applied,"test preload");
    Check(f.Handoff(m,1,h,corrupted,true)==F.Outcome.Frozen,"cash proof corruption freezes");
}
f=New();f.Load(m,17,17,0,l,true);f.Handoff(m,1,h,bill,true);
var prior=f.State;var a1=h.After.Amount;
Check(F.Restore(o,prior with{Receipts=[]},E(C(o,3),a1),true) is null,"missing persisted receipt");
Check(F.Restore(o,prior with{Receipts=[prior.Receipts[0],prior.Receipts[0]]},E(C(o,3),a1),true) is null,"duplicate persisted receipt");
var ret=new F.Cargo(E(C(o,3),a1),E(C(o,3),a1 with{Escrow=0,ReturnedGoods=a1.ReturnedGoods+33}));
Check(f.ReturnUnpaid(2,ret,true)==F.Outcome.Applied,"return remainder only");
Check(f.State is {Paid:17,Returned:33,Reserved:0,Active:null}&&ret.Before.Amount.BuyerCats==ret.After.Amount.BuyerCats,"no paid refund");
Conservation(f,"return conservation");
Check(F.Restore(o,f.State,ret.After,true) is not null,"terminal returned debt restored without replay");
f=New();f.Load(m,17,17,0,l,true);var inA=l.After.Amount;
var allBack=new F.Cargo(E(C(o,3),inA,m),E(C(o,3),inA with{Escrow=0,Carrier=0,ReturnedGoods=inA.ReturnedGoods+50}));
Check(f.ReturnUnpaid(1,allBack,true)==F.Outcome.Applied&&F.Restore(o,f.State,allBack.After,true) is not null,"unpaid in-transit cancellation exact restore");
Console.WriteLine($"PASS {checks} pure structural assertions; not native evidence, no actions/dispatch");
