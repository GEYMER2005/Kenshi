using LivingEconomyBridge.Qa;
using static LivingEconomyBridge.Qa.M14ReplacementGate;
var world=new object();var shop=new object();var old=new object();var native=new object();var other=new object();
var p=new Scope(world,shop,"L","B","Owner","Home",Role.Vendor,10);
var a=new Footprint("G",40,"R","C","D","Q");
var d=new Death(10,old,true,true,true,false,false);
var n1=new Candidate(11,native,"Owner","Home",Role.Vendor,true,true);
var v=new Candidate(12,other,"Owner","Home",Role.Vendor,false,true);
var live=new Observation(p,50,a,d,NativeDecision.HasExactSuccessor,[v,n1],true,true,true);
M14ReplacementGate N(Scope? s=null)=>new(s??p,a,50,old);
int n=0;
void Check(bool ok,string name){if(!ok)throw new Exception(name);n++;Console.WriteLine("PASS "+name);}
var g=N();
Check(g.Observe(live)==State.Eligible&&g.Take(live) is {NewId:11},"native successor preferred over otherwise eligible alternative");
Check(g.Take(live) is null&&g.Observe(live)==State.EvidenceExhausted,"replay one-shot");
Check(N().Observe(live with{Candidates=[],Decision=NativeDecision.ConfirmedNoNativeSuccessor})==State.Vacant,"no replacement leaves enterprise vacant");
Check(N().Observe(live with{Candidates=[v],Decision=NativeDecision.ConfirmedNoNativeSuccessor})==State.Eligible,"explicit native no-successor permits exact fallback");
Check(N().Observe(live with{Candidates=[v],Decision=NativeDecision.Unknown})==State.Unknown,"unknown native storyline blocks fallback");
Check(N().Observe(live with{Candidates=[v,n1 with{LoadedAliveEligible=false}]})==State.Unknown,"offscreen native successor blocks alternative");
foreach(var bad in new[]{d with{Loaded=false},d with{NativeDead=false},d with{CorpseResolved=false},d with{NativeLeader=true},d with{ProtectedRole=true},d with{OldActor=new object()}}){
    Check(N().Observe(live with{Death=bad})==State.Unknown,"death/role evidence refuses "+(n-5));
}
Check(N().Observe(live with{ExactCommittedFence=false})==State.Unknown,"uncertain checkpoint fence");
Check(N().Observe(live with{ColdEnrollmentProven=false})==State.Unknown,"cold ownership not inferred");
Check(N().Observe(live with{Candidates=[n1,n1]})==State.Unknown,"duplicate durable actor");
Check(N().Observe(live with{Candidates=[n1,n1 with{Id=12}]})==State.Unknown,"opaque actor alias");
Check(N().Observe(live with{Candidates=[n1 with{Owner="Foreign"}]})==State.Unknown,"foreign owner");
Check(N().Observe(live with{Candidates=[n1 with{Home="Other"}]})==State.Unknown,"different home");
Check(N().Observe(live with{Enterprise=a with{Cash=41}})==State.Unknown,"cash drift can't release");
Check(N().Observe(live with{Enterprise=a with{Custody="Changed"}})==State.Unknown,"custody drift can't release");
Check(N().Observe(live with{Enterprise=a with{Queue="Changed"}})==State.Unknown,"queue drift can't release");
Check(N().Observe(live with{Tick=141})==State.Unknown,"stale baseline");
var gg=N();gg.Observe(live);
Check(gg.Take(live with{Tick=52}) is null,"stale final evidence");
foreach(var role in new[]{Role.Porter,Role.Worker}){
    var s=p with{Role=role};
    var more=live with{Scope=s,Candidates=[n1 with{Role=role}]};
    Check(N(s).Observe(more)==State.Eligible,"role-specific "+role);
}
Console.WriteLine($"M14_REPLACEMENT_END cases={n} structuralOnly=True nativeHandoff=False");
