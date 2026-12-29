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
