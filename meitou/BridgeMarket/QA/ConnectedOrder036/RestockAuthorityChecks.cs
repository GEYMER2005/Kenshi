using System;
using static LivingEconomyBridge.ConnectedOrder.RestockAuthority;
static void P(string label,bool condition){if(!condition)throw new InvalidOperationException(label); Console.WriteLine("PASS "+label);}
var state=new Ledger("world-lineage","registered-native-site",Stage.GenesisPending,1,0);
var fresh=new Observation("world-lineage","registered-native-site",true,true,true,0);
P("initial state permits one verified creation only",Decide(state,fresh)==Decision.PermitOneVerifiedGenesis);
P("zero fill in old unknown save does not allow genesis",Decide(state,fresh with {VerifiedNewWorldSpawn=false})==Decision.StopManagedActions);
P("another site not under management remains native",Decide(state,fresh with {NativeBusiness="other",OwnedScopeAttested=false})==Decision.LeaveNative);
P("identity conflict freezes managed actions",Decide(state,fresh with {WorldLineage="unrelated"})==Decision.StopManagedActions);
var issued=BeginGenesis(state,fresh)!;
P("no parallel second genesis before native receipt",BeginGenesis(issued,fresh)==null&&Decide(issued,fresh)==Decision.StopManagedActions);
P("cannot acknowledge an unverified callback",AcceptGenesisReceipt(issued,fresh with {NativeFillCount=1},false,0)==null);
P("cannot acknowledge before scheduling the native one-shot",AcceptGenesisReceipt(state,fresh with {NativeFillCount=1},true,0)==null);
var closed=AcceptGenesisReceipt(issued,fresh with {NativeFillCount=1},true,0)!;
P("verified first receipt is accepted once",closed.State==Stage.Managed&&Decide(closed,fresh with {NativeFillCount=1})==Decision.BlockPeriodicForThisScope);
P("receipt retry cannot create stock",AcceptGenesisReceipt(closed,fresh with {NativeFillCount=1},true,0)==null);
P("stock observer remains fail closed when native counter advances",Decide(closed,fresh with {NativeFillCount=2})==Decision.StopManagedActions);
P("missing inventory cannot be used to enroll",EnrollExisting(fresh with {NativeFillCount=4,CompletePhysicalEvidence=false},1)==null);
P("existing shop need not get new startup stock",Decide(EnrollExisting(fresh with {NativeFillCount=4},1)!,fresh with {NativeFillCount=4})==Decision.BlockPeriodicForThisScope);
