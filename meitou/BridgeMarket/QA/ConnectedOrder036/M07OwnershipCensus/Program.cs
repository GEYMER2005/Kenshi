using LivingEconomyBridge.Qa;
using static LivingEconomyBridge.Qa.M07CustodyGate;
var s=new Scope(new(),new(),new(),new(),"vault","shopshelf","shop:id","player:id","unit:cloth","authorized-tag");
var mine=new Lot(new(),0,s.Variant,Owner.PlayerDeposit,s.ExactDepositTag,100);
var s40=new Lot(new(),1,s.Variant,Owner.Store,null,40);
var foreign=new Lot(new(),2,s.Variant,Owner.Foreign,null,1);
var different=new Lot(new(),3,"iron",Owner.Store,null,80);
var facts=new Facts(s,10,true,true,true,true,[mine,s40,foreign,different]);
var b=Snapshot(s,facts)!;
int n=0;
void P(bool v,string name){if(!v)throw new Exception(name);n++;Console.WriteLine("PASS "+name);}
P(b.Own==100&&MayWithdrawOwn(b,facts,100),"own 100 entirely entitled");
P(!MayWithdrawOwn(b,facts,101),"101st unit foreign");
foreach(var (count,stock,deficit) in new[]{(100,40,60),(30,110,0),(0,140,0)}){
    var now=count==100?facts with{Revision=11,Lots=[s40,foreign,different]}:count==0?facts:
        facts with{Revision=11,Lots=[mine with{Units=70},s40,foreign,different]};
    P(AfterWithdrawal(b,now,count,100) is {} plan&&plan.AcceptedIfCommitted==stock&&plan.Deficit==deficit&&
        plan.EligibleSurplus==100-count,$"withdraw {count}, compatible stock {stock}, deficit {deficit}");
}
P(Snapshot(s,facts with{Lots=[mine,s40,foreign with{Owner=Owner.Ambiguous}]}) is null,"mixed attribution unknown");
P(Snapshot(s,facts with{Lots=[mine,s40,foreign with{Tag=s.ExactDepositTag}]}) is null,"foreign tag collision unknown");
P(Snapshot(s,facts with{Lots=[mine with{Variant="iron"},s40]}) is null,"mismatched surplus variant denies");
P(Snapshot(s,facts with{OriginalTheftPolicyUnchanged=false}) is null,"theft setting changed");
P(Snapshot(s,facts with{CompleteEnumeration=false}) is null,"no incomplete custody");
P(Snapshot(s,facts with{CurrentNativeMaterialization=false}) is null,"archive only no live grant");
P(!MayWithdrawOwn(b,facts with{Revision=11},100),"revised live invalidates old entitlement");
P(!MayWithdrawOwn(b,facts with{Scope=s with{Player=new object()}},100),"different exact player");
P(!MayWithdrawOwn(b,facts with{Scope=s with{Storage=new object()}},100),"different exact source store");
P(AfterWithdrawal(b,facts with{Revision=11,Lots=[mine with{Units=70},s40,foreign with{Units=2},different]},30,100) is null,"unrelated foreign stock mutation denies");
P(AfterWithdrawal(b,facts with{Revision=10,Lots=[mine with{Units=70},s40,foreign,different]},30,100) is null,"changed inventory without changed physical revision denies");
P(AfterWithdrawal(b,facts with{Revision=11,Lots=[mine with{Units=70,Physical=new object()},s40,foreign,different]},30,100) is null,"same tag on replacement lot is not continuous ownership");
Console.WriteLine($"M07_CUSTODY_END cases={n} structuralOnly=True nativeGame=False");
