using LivingEconomyBridge.Qa.TownCustody;
var a=new Sample(10,4,0,0,0,"108.0","well/R",true,false,true,false,true,false,true,false);
var b=a with {Tick=11,Source=2,Carrier=2};
var c=b with {Tick=12,NativeCollect=false,AtSource=false,HasTravelWitness=true};
var d=c with {Tick=13,Carrier=0,Input=2,NativeFill=true,AtTarget=true};
State Wait()=>new(Verdict.Waiting);
State Run(params Sample[] frames)=>frames.Aggregate(Wait(),Evidence.Advance);
int n=0;
void Check(Verdict result,Verdict expected,string name){if(result!=expected)throw new Exception(name+": "+result);n++;}
Check(Run(a).Verdict,Verdict.CollectObserved,"exact baseline");
Check(Run(a,b).Verdict,Verdict.CarryObserved,"intervening native individual inventory");
Check(Run(a,b,c,d).Verdict,Verdict.Delivered,"native physical debit+carry+input");
Check(Run(a,d with {Tick=11}).Verdict,Verdict.Blocked,"same-tick donor/input with no carrier sample");
Check(Run(a,b with {Source=1}).Verdict,Verdict.Blocked,"wrong source delta");
Check(Run(a,b with {NativeCollect=false}).Verdict,Verdict.Blocked,"no source act");
Check(Run(a,b,c,d with {NativeFill=false}).Verdict,Verdict.Blocked,"no target act");
Check(Run(a,b,c,d with {HasTravelWitness=false}).Verdict,Verdict.Blocked,"no physical carried motion");
Check(Run(a,b,c,d with {AtTarget=false}).Verdict,Verdict.Blocked,"no target contact");
Check(Run(a,b,c,d with {Actor="108.1"}).Verdict,Verdict.Blocked,"different actor generation");
Check(Run(a,b with {Scope="other"}).Verdict,Verdict.Blocked,"different endpoint set");
Check(Run(a,b with {Tick=15}).Verdict,Verdict.Blocked,"observation gap");
Check(Run(a,b with {ExternalReceipt=true}).Verdict,Verdict.Blocked,"same-SKU sale");
Check(Run(a,b with {OtherUnchanged=false}).Verdict,Verdict.Blocked,"different live inventory changes");
Check(Run(a,b with {CleanVariant=false}).Verdict,Verdict.Blocked,"variant ambiguity");
Check(Run(a,b,c,d with {Output=1}).Verdict,Verdict.Blocked,"parallel processing confound");
Check(Run(a with {Carrier=1}).Verdict,Verdict.Waiting,"pre-carried is not provenance");
Console.WriteLine($"PASS {n} detached native custody sequence checks; no game, stock or authority mutations.");

var fit=new Prequalifier.Candidate("adult","target","donor","water",true,true,true,true,1);
void P(int wanted,params Prequalifier.Candidate[] rows)
{
    if(Prequalifier.Select(rows).Length!=wanted)throw new System.Exception("Prequalifier acceptance mismatch");
}
P(1,fit);P(0,fit with {Authority=false});P(0,fit with {Civilian=false});P(0,fit with {LiveDemand=false});
P(0,fit with {Geometry=false});P(0,fit with {Stock=0});P(0,fit,fit with {Donor="another"});P(0,fit,fit with {Actor="another"});
P(0,fit with {Sku=" "});P(0,fit with {Actor="bad\nidentity"});P(0,fit with {Donor=fit.Target});
System.Console.WriteLine("PASS 11 pure prequalification cases; no delivery claims.");

if(Prequalifier.Ambiguous([fit,fit with {Geometry=false,Donor="blocked"}])!=0||Prequalifier.Ambiguous([fit,fit with {Donor="standable"}])!=1)throw new System.Exception("Geometry rejection is not ambiguity.");
System.Console.WriteLine("PASS explicit geometry versus ambiguity test.");

var dryBefore=new DryIntegerGate.Counts(9,0,3);
var dryCarried=new DryIntegerGate.Counts(7,2,3);
var dryAfter=new DryIntegerGate.Counts(7,0,4);
void Dry(bool expected,DryIntegerGate.Counts a,DryIntegerGate.Counts b,DryIntegerGate.Counts c,int uses,bool complete=true,bool others=true)
{
    if(DryIntegerGate.Conserves(a,b,c,uses,complete,others)!=expected)throw new System.Exception("Dry integer balance");
}
Dry(true,dryBefore,dryCarried,dryAfter,1);
Dry(true,dryBefore,dryCarried,dryAfter with {Target=5},0);
Dry(false,dryBefore,dryCarried,dryAfter,0);
Dry(false,dryBefore,dryCarried,dryAfter,2);
Dry(false,dryBefore,dryCarried,dryAfter,1,false);
Dry(false,dryBefore,dryCarried,dryAfter,1,true,false);
Dry(false,dryBefore,dryCarried with {Target=4},dryAfter,1);
Dry(false,dryBefore,dryCarried,dryAfter with {Donor=8},1);
System.Console.WriteLine("PASS 8 offline dry integer conservation checks; no native transfer evidence.");

void DryCandidate(bool expected,bool distinct=true,bool weatherIndependent=true,bool exact=true,float level=0,int room=1,int stock=1,int capacity=10)
{
    if(Prequalifier.DryEligible(distinct,weatherIndependent,exact,level,room,stock,capacity)!=expected)
        throw new System.Exception("Dry candidate scope or integer contradiction");
}
DryCandidate(true);DryCandidate(false,distinct:false);DryCandidate(false,weatherIndependent:false);
DryCandidate(false,exact:false);DryCandidate(false,level:0.01f);DryCandidate(false,level:float.NaN);
DryCandidate(false,room:0);DryCandidate(false,stock:0);DryCandidate(false,stock:11);
var dryHistory=new Prequalifier.DryHistory();
if(dryHistory.Observe(1500,[fit]).Length!=0||
   dryHistory.Observe(3000,[fit with {Stock=2}]).Length!=1||
   dryHistory.Observe(6000,[fit]).Length!=0||
   dryHistory.Observe(7500,[fit with {Donor="other"}]).Length!=0||
   dryHistory.Observe(9000,[]).Length!=0||
   dryHistory.Observe(10500,[fit with {Donor="other"}]).Length!=0)
    throw new System.Exception("Dry evidence crossed gaps, actor/site changes or ambiguity");
System.Console.WriteLine("PASS 15 detached dry candidate scope/repeatability checks; no native haul or authority.");

void ActorGate(string expected,bool live=true,bool free=true,bool civ=true,bool squad=true,bool post=true,
    bool busy=true,bool machine=true,bool contact=true)
{
    if(Prequalifier.DryActorGate(live,free,civ,squad,post,busy,machine,contact)!=expected)
        throw new System.Exception("Wrong dry actor first rejection");
}
ActorGate("not-live",live:false,free:false);ActorGate("not-free-fit-adult",free:false,civ:false);
ActorGate("not-native-civilian",civ:false,squad:false);ActorGate("not-canonical-local-squad",squad:false,post:false);
ActorGate("no-exact-native-post",post:false,machine:false);ActorGate("not-operating-cleanly",busy:false);
ActorGate("post-not-unique-owned-loaded-machine",machine:false,contact:false);ActorGate("no-exterior-worker-contact",contact:false);
ActorGate("worker-contact-qualified");
System.Console.WriteLine("PASS 9 detached dry actor first-rejection checks; no changes to native eligibility.");

var dryPlan=new DryWorkshopPlan.Candidate("town","owner","adult","quarry","station","material",10,8,2,2,true,true,true,true,true);
void PlanSelection(bool yes,params DryWorkshopPlan.Candidate[] rows)
{
    if((DryWorkshopPlan.Select(rows) is not null)!=yes)throw new System.Exception("Dry plan selection");
}
PlanSelection(true,dryPlan);PlanSelection(false,dryPlan with {Authority=false});
PlanSelection(false,dryPlan with {VoluntaryCivilianDuty=false});PlanSelection(false,dryPlan with {ExactLiveDemand=false});
PlanSelection(false,dryPlan with {AuthenticatedEndpoints=false});PlanSelection(false,dryPlan with {CompleteRoutes=false});
PlanSelection(false,dryPlan with {CarryRoom=1});PlanSelection(false,dryPlan with {FillRoom=1});
PlanSelection(false,dryPlan with {Stock=1});PlanSelection(false,dryPlan,dryPlan with {Source="another"});
PlanSelection(false,dryPlan,dryPlan with {Worker="another"});PlanSelection(false,dryPlan with {Target=dryPlan.Source});
var frame=new DryWorkshopPlan.Frame(0,10,0,0,true,true,false,false,false,false);
var atSource=frame with {Tick=1,SourceContact=true};
var picked=atSource with {Tick=3,Source=8,Carrier=2,NativeReceipt=true};
var atTarget=picked with {Tick=4,SourceContact=false,TargetContact=true,NativeReceipt=false};
void Trip(DryWorkshopPlan.Intent[] expected,params DryWorkshopPlan.Frame[] frames)
{
    var t=new DryWorkshopPlan.Trip(dryPlan,10);
    if(!frames.Select(t.Step).SequenceEqual(expected))throw new System.Exception("Dry native intents/reservation sequence");
}
TestNativeIntents();
void TestNativeIntents()
{
    const DryWorkshopPlan.Intent walk=DryWorkshopPlan.Intent.WalkToSource,take=DryWorkshopPlan.Intent.TakeNative,
        carry=DryWorkshopPlan.Intent.WalkToTarget,put=DryWorkshopPlan.Intent.PutNative,done=DryWorkshopPlan.Intent.Complete,
        none=DryWorkshopPlan.Intent.None,stop=DryWorkshopPlan.Intent.Abort,hold=DryWorkshopPlan.Intent.Reconcile;
    var walked=atTarget with {Tick=5,ObservedWalk=true};
    var deposit=walked with {Tick=6,Carrier=0,Target=2,NativeReceipt=true};
    Trip([walk,take,none,carry,none,put,done,none],frame,atSource,atSource with {Tick=2},picked,atTarget,walked,deposit,deposit with {Tick=7});
    Trip([stop],frame with {Carrier=1});
    Trip([walk,stop],frame,atSource with {Source=9});
    Trip([walk,take,hold,none],frame,atSource,picked with {Carrier=1},picked);
    Trip([walk,take,hold],frame,atSource,picked with {NativeReceipt=false});
    Trip([walk,take,hold],frame,atSource,picked with {Tick=11});
    Trip([walk,take,carry,hold],frame,atSource,picked,atTarget with {LegalCurrentState=false});
    Trip([walk,take,carry,none,put,hold],frame,atSource,picked,atTarget,walked,deposit with {Target=1});
}
System.Console.WriteLine("PASS 20 optional dry autonomous bootstrap planner checks; no action implementation or authority.");

var binding=new DryNativeReceipt.Identity("owner","worker","source","target","sku","canonical-plain",0,17);
var req=new DryNativeReceipt.Request(binding,DryNativeReceipt.Leg.Take,2,true,true,true,true,true,true,true);
var cut1=new DryNativeReceipt.Cut(80,4,binding,10,0,0,"same-other","before");
var cut2=cut1 with {Source=8,Bag=2,CompleteDigest="after"};
var ack=new DryNativeReceipt.Acknowledgement(binding,DryNativeReceipt.Leg.Take,2,true);
const DryNativeReceipt.Result exactNative=DryNativeReceipt.Result.ExactCommit,
    failedNative=DryNativeReceipt.Result.Unverifiable, refusedNative=DryNativeReceipt.Result.UnchangedRefusal;
void NativeReceipt(DryNativeReceipt.Result expected,DryNativeReceipt.Request q,DryNativeReceipt.Cut before,DryNativeReceipt.Cut after,
    DryNativeReceipt.Acknowledgement a)
{
    if(DryNativeReceipt.Verify(q,before,after,a)!=expected)throw new System.Exception("Native NPC receipt/no-write evidence");
}
NativeReceipt(exactNative,req,cut1,cut2,ack);
NativeReceipt(refusedNative,req with {Capacity=false},cut1,cut1,ack with {Applied=false,Units=0});
NativeReceipt(failedNative,req,cut1,cut2,ack with {Applied=false,Units=0});
NativeReceipt(failedNative,req,cut1,cut1 with {CompleteDigest="equipment-changed"},ack with {Applied=false,Units=0});
NativeReceipt(failedNative,req,cut1,cut2 with {UnrelatedDigest="trade"},ack);
NativeReceipt(failedNative,req,cut1,cut2 with {Tick=81},ack);
NativeReceipt(failedNative,req,cut1,cut2 with {SerialFence=5},ack);
NativeReceipt(failedNative,req,cut1,cut2 with {Binding=binding with {CanonicalVariant="stolen"}},ack);
NativeReceipt(failedNative,req,cut1,cut2,ack with {Binding=binding with {Request=16}});
NativeReceipt(failedNative,req,cut1,cut2,ack with {Units=1});
NativeReceipt(failedNative,req with {FreeNonPlayer=false},cut1,cut2,ack);
NativeReceipt(failedNative,req with {Scoped=false},cut1,cut2,ack);
NativeReceipt(failedNative,req with {ExactContact=false},cut1,cut2,ack);
NativeReceipt(failedNative,req with {SameOwner=false},cut1,cut2,ack);
NativeReceipt(failedNative,req with {WholePlainVariant=false},cut1,cut2,ack);
NativeReceipt(failedNative,req with {AllWritesCovered=false},cut1,cut1,ack with {Applied=false,Units=0});
var putReq=req with {Leg=DryNativeReceipt.Leg.Put};
var putAck=ack with {Leg=DryNativeReceipt.Leg.Put};
var putAfter=cut2 with {Bag=0,Target=2,CompleteDigest="delivered"};
NativeReceipt(exactNative,putReq,cut2,putAfter,putAck);
NativeReceipt(failedNative,putReq,cut2,putAfter with {Target=1},putAck);
NativeReceipt(failedNative,putReq,cut2,putAfter with {Source=9},putAck);
Console.WriteLine("PASS 19 detached exact same-fence NPC transaction receipt and unchanged refusal checks; no game adapter or writes.");
