using LivingEconomyBridge.Trading;

var epoch=Guid.NewGuid();
var q=new NativeTradeQuote(epoch,11,22,"counter-A","bandage:quality-A:charges-100",5,3);
int total=0;
void Check(bool ok,string name){if(!ok)throw new Exception("FAIL "+name); ++total; Console.WriteLine("PASS "+name);}
NativeSplitAttempt Plan(int n=5,int rack=3,int warehouse=2)
{
    if(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q,new(rack,warehouse),n,out var a))throw new Exception("fixture");
    return a!;
}
NativeImmediateReceipt Receipt(NativeSplitAttempt a, int n=3,bool settled=true)=>new(a.Plan.Attempt,q,n,settled);
NativeRemainderPrompt Prompt(NativeSplitAttempt a)
{
    if(!a.TryCompleteImmediate(Receipt(a),out var p))throw new Exception("fixture prompt");
    return p;
}
bool Rejected(NativeTradeQuote changed)
{
    var t=Plan();var p=Prompt(t);return !t.TryResolve(p,true,changed,2,out _);
}
var a=Plan();
Check(a.Plan.Immediate==3&&a.Plan.Deferred==2,"5 splits into 3 native plus 2 deferred");
Check(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q,new(3,2),6,out _),"quantity above physical and confirmed unreserved supply refused");
Check(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q,new(3,-1),3,out _),"unknown warehouse quantity refused");
Check(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q,new(3,2),0,out _),"zero quantity refused");
Check(!NativeSplitAttempt.TryPlan(Guid.Empty,q,new(3,2),5,out _),"missing attempt correlation refused");
Check(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q with{Buyer=11},new(3,2),5,out _),"seller cannot be buyer");
Check(Plan(int.MaxValue,int.MaxValue,int.MaxValue).Plan.Immediate==int.MaxValue,"availability addition cannot overflow");
var all=Plan(5,5,0);
Check(!all.TryCompleteImmediate(Receipt(all,5),out _),"all native stock never prompts");
var warehouse=Plan(5,0,5);
Check(warehouse.TryCompleteImmediate(NativeImmediateReceipt.NoImmediate(warehouse.Plan),out var full)&&full.Units==5,"warehouse only asks exact full amount");
var failed=Plan();
Check(!failed.TryCompleteImmediate(Receipt(failed,0,false),out _) && !failed.TryCompleteImmediate(Receipt(failed),out _),"native refusal never prompts or resurrects");
var shortDelivery=Plan();
Check(!shortDelivery.TryCompleteImmediate(Receipt(shortDelivery,2),out _),"short delivery due to fit/payment never becomes warehouse shortfall");
var wrong=Plan();
Check(!wrong.TryCompleteImmediate(Receipt(wrong) with{Attempt=Guid.NewGuid()},out _)&&Prompt(wrong).Units==2,"unrelated receipt cannot create or consume prompt");
var wrongRow=Plan();
Check(!wrongRow.TryCompleteImmediate(Receipt(wrongRow) with{Quote=q with{Row="other"}},out _),"receipt for different row refused");
var declined=Plan();var no=Prompt(declined);
Check(!declined.TryResolve(no,false,q,30,out _)&&!declined.TryResolve(no,true,q,2,out _),"No creates no intent and cannot be replayed as Yes");
var yes=Prompt(a);
Check(!a.TryCompleteImmediate(Receipt(a),out _)&&yes.Units==2,"receipt replay cannot create second prompt");
Check(a.TryResolve(yes,true,q,50,out var intent)&&intent.Units==2&&intent.Quote==q&&intent.Attempt==yes.Attempt,"Yes emits exact original remainder even with replenished stock");
Check(!a.TryResolve(yes,true,q,50,out _),"Yes replay does not repeat intent");
var depleted=Plan();var old=Prompt(depleted);
Check(!depleted.TryResolve(old,true,q,1,out _)&&!depleted.TryResolve(old,true,q,2,out _),"depleted warehouse refuses stale prompt permanently");
Check(Rejected(q with{Epoch=Guid.NewGuid()}),"cold load/other open trade epoch rejected");
Check(Rejected(q with{Seller=55}),"changed seller rejected");
Check(Rejected(q with{Buyer=55}),"changed buyer rejected");
Check(Rejected(q with{Counter="counter-B"}),"changed counter rejected");
Check(Rejected(q with{Row="bandage:quality-A:charges-50"}),"same base item with different charges rejected");
Check(Rejected(q with{UnitPrice=6}),"changed price rejected");
Check(Rejected(q with{Revision=4}),"changed revision rejected");
var shaped=Plan();var shape=Prompt(shaped);
Check(!shaped.TryResolve(shape with{Units=1},true,q,2,out _)&&shaped.TryResolve(shape,true,q,2,out _),"forged prompt cannot change quantity or consume genuine prompt");
var racing=Plan();var race=Prompt(racing);int won=0;
Parallel.For(0,40,i=>{if(racing.TryResolve(race,true,q,2,out _))Interlocked.Increment(ref won);});
Check(won==1,"concurrent confirmation yields exactly one intent");
var changedByPurchase=q with{Revision=4};
var nativeMoved=Plan();
Check(nativeMoved.TryCompleteImmediate(Receipt(nativeMoved) with{RemainingQuote=changedByPurchase},out var revisedPrompt)
    && revisedPrompt.Quote==changedByPurchase && revisedPrompt.Units==2,"native receipt can advance revision without changing the price or identity");
Check(nativeMoved.TryResolve(revisedPrompt,true,changedByPurchase,2,out var revisedIntent)
    && revisedIntent.Quote==changedByPurchase && revisedIntent.Units==2,"Yes commits only against the refreshed authoritative revision");
var badNativePrice=Plan();
Check(!badNativePrice.TryCompleteImmediate(Receipt(badNativePrice) with{RemainingQuote=q with{Revision=4,UnitPrice=6}},out _),
    "automatic follow-up cannot change the approved price");
var backwards=Plan();
Check(!backwards.TryCompleteImmediate(Receipt(backwards) with{RemainingQuote=q with{Revision=2}},out _),"older post-purchase revision refused");
var oldAfterDelivery=Plan();
Check(oldAfterDelivery.TryCompleteImmediate(Receipt(oldAfterDelivery) with{RemainingQuote=changedByPurchase},out var refreshed)
    && !oldAfterDelivery.TryResolve(refreshed,true,q,2,out _),"old revision cannot finish after native payment refreshed offer");
Console.WriteLine($"{total} tests passed");

