using LivingEconomyBridge.Trading;
var id=new BusinessRole("business:Ribs","post:seller","old-order-ledger",23);
int count=0;
void Check(bool ok,string s){if(!ok)throw new Exception("FAIL "+s);Console.WriteLine("PASS "+s);count++;}
RoleSuccession New()=>new(id,101);
ExecutorObservation Death(RoleSuccession x)=>new(id,x.State.Revision,x.State.Executor,ExecutorCondition.VerifiedDead);
bool Review(RoleSuccession x,ScenarioDisposition d, ulong successor=0)=>x.Review(new(id,x.State.Revision,d,successor));
SuccessorCandidate Person(ulong actor=111)=>new(actor,23,true,true,false,false,false);
bool Assign(RoleSuccession x,SuccessorCandidate p)=>x.TryAssign(id,x.State.Revision,p);
RoleSuccession Vacant(){var x=New();x.Observe(Death(x));Review(x,ScenarioDisposition.ContinuingWithoutNative);return x;}
var m=New();
foreach(var c in Enum.GetValues<ExecutorCondition>().Where(x=>x!=ExecutorCondition.VerifiedDead))
    Check(!m.Observe(new(id,0,101,c))&&m.State.Executor==101,$"{c} is not proof of death");
Check(!Review(m,ScenarioDisposition.ContinuingWithoutNative)&&!Assign(m,Person()),"living role cannot be displaced");
Check(!m.Observe(Death(m) with{Actor=102})&&!m.Observe(Death(m) with{Revision=1}),"wrong actor or revision cannot mark a death");
var death=Death(m);
Check(m.Observe(death)&&m.State.Phase==RolePhase.AwaitingAuthority&&m.State.Executor==0&&m.State.Departed==101,"proved death clears executor only");
Check(!m.Observe(death)&&!Assign(m,Person()),"duplicate death ignored and uncertain scenario blocks appointment");
Check(m.State.Identity==id,"business/role/ledger identity survives death");
Check(Review(m,ScenarioDisposition.NativePending)&&!Assign(m,Person()),"wait for native replacement instead of custom NPC");
Check(!Review(m,ScenarioDisposition.NativePending),"same pending observation is idempotent");
Check(!Review(m,ScenarioDisposition.VerifiedNativeSuccessor,101),"dead prior executor cannot be its own successor");
long pending=m.State.Revision;
Check(Review(m,ScenarioDisposition.VerifiedNativeSuccessor,112)&&!m.TryAssign(id,pending,Person(112)),"verified native successor advances revision");
Check(!Assign(m,Person(111))&&!Assign(m,Person(112) with{Living=false}),"other or now-dead successor cannot be adopted");
Check(Assign(m,Person(112))&&m.State.Executor==112&&m.State.Identity==id,"adopt native successor once and preserve ledger");
Check(!Assign(m,Person(112))&&!m.Observe(death),"replayed adoption/death cannot act on new executor");
var closed=New();closed.Observe(Death(closed));
Check(Review(closed,ScenarioDisposition.ClosedOrOwnerReplaced)&&closed.State.Phase==RolePhase.ClosedByScenario,"script closure or owner replacement terminates old role");
Check(!Review(closed,ScenarioDisposition.ContinuingWithoutNative)&&!Assign(closed,Person()),"closed role cannot be reopened by late callback");
var v=Vacant();
Check(v.State.Phase==RolePhase.Vacant&&v.State.Executor==0,"no existing candidate leaves role vacant");
Check(!Assign(v,Person() with{Existing=false})&&!Assign(v,Person() with{Living=false}),"no fabricated / dead candidate");
Check(!Assign(v,Person() with{Faction=24}),"wrong faction rejected");
Check(!Assign(v,Person() with{Player=true})&&!Assign(v,Person() with{FactionLeader=true}),"player and faction head excluded");
Check(!Assign(v,Person() with{IncompatiblePost=true}),"existing incompatible duty excluded");
Check(!v.TryAssign(id with{Role="post:porter"},v.State.Revision,Person()),"wrong business role rejected");
var stale=v.State.Revision;
Check(Review(v,ScenarioDisposition.Unknown)&&!v.TryAssign(id,stale,Person()),"new ambiguity vetoes previously offered candidate");
Check(Review(v,ScenarioDisposition.ContinuingWithoutNative)&&Assign(v,Person())&&v.State.Executor==111,"vacancy fills when eligible existing candidate appears");
Check(v.Observe(Death(v))&&Review(v,ScenarioDisposition.ContinuingWithoutNative)&&Assign(v,Person(120))&&v.State.Identity==id,"successive real deaths preserve role and existing ledger reference");
var race=Vacant();long rev=race.State.Revision; int winners=0;
Parallel.For(0,20,i=>{if(race.TryAssign(id,rev,Person((ulong)(130+i))))Interlocked.Increment(ref winners);});
Check(winners==1&&race.State.Phase==RolePhase.Active,"concurrent assignments are one-shot");
Console.WriteLine($"{count} tests passed");

