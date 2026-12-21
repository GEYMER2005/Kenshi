
using System;
using static LivingEconomyBridge.ConnectedOrder.NativeRefillOriginPolicy;
using R=LivingEconomyBridge.ConnectedOrder.RestockAuthority;
static void P(string label,bool ok)
{
    if(!ok)throw new System.Exception(label);
    System.Console.WriteLine("PASS "+label);
}
var f=new Fence("native-lineage-1","named-slot-A","licensed-business","zone18.35:17","squin-faction","native-template");
var w=new object();var home=new object();var shopA=new object();var shopB=new object();
var h=new Open(f,w,home,shopA,101,4,91,PhysicalStatus.VerifiedNonEmpty);
var a=new Prior(h,true,true);
var b=h with {Tick=900,NativeShop=shopB,SellerStable=92};
var dead=new Successor(91,92,600,true,true,true,true);
var row=new R.Ledger(f.Lineage,f.Business,R.Stage.Managed,4,3);
var e=new R.Observation(f.Lineage,f.Business,true,true,false,0);
var q=new Request(Route.StockSquadMakeShopRefill,ScopeStatus.VerifiedManaged,f,b,true,false,false,false,Relation.NativeSameHomeSuccessor,a,dead);
Result Req(Request t)=>Evaluate(row,e,t);
P("native whole-squad successor blocks direct refill despite native Fills zero",Req(q).Choice==Decision.BlockProvenSubsequentDirect);
P("native in-place successor only via other native direct origin can never be genesis",Req(q with {NativeRoute=Route.OtherDirectRefill,Current=b with {NativeShop=shopA}}).Choice==Decision.BlockProvenSubsequentDirect);
P("fabricated Managed ledger without prior fill cannot establish protection",Evaluate(row with{FillWitness=0},e,q).Choice==Decision.HoldManagedUnknown);
P("supposed prior activation with a different persisted save cannot be borrowed",Req(q with{PriorActivation=a with{Installed=h with{Extracted=f with{ExactNamedSave="another"}}}}).Choice==Decision.HoldManagedUnknown);
P("native successor not proved actively alive is refused",Req(q with{VendorSuccessor=dead with{SuccessorAliveAndPersistent=false}}).Choice==Decision.HoldManagedUnknown);
P("invalid native fill counter does not become zero",Evaluate(row,e with{NativeFillCount=-1},q).Choice==Decision.HoldManagedUnknown);
P("ordinary unmanaged C remains native",Req(q with {Management=ScopeStatus.VerifiedUnmanaged}).Choice==Decision.LeaveNative);
P("configured-but-unattested is not mislabeled unmanaged",Req(q with {Management=ScopeStatus.ConfiguredManaged}).Choice==Decision.HoldManagedUnknown);
P("unknown management is not native allow",Req(q with {Management=ScopeStatus.Unknown}).Choice==Decision.HoldManagedUnknown);
P("unknown origin does not authorize a masked native remainder",Req(q with {NativeRoute=Route.Unknown}).Choice==Decision.HoldManagedUnknown);
P("nested or unverified engine native origin refused",Req(q with {ExactNormalOrigin=false}).Choice==Decision.HoldManagedUnknown);
P("missing activation is not same-home proof",Req(q with {PriorActivation=null}).Choice==Decision.HoldManagedUnknown);
P("ordinary copies with same house coordinate do not bind",Req(q with {Current=b with {NativeHome=new object()}}).Choice==Decision.HoldManagedUnknown);
P("unknown prior physical fixture not interpreted as empty",Req(q with {PriorActivation=a with {Installed=h with {Physical=PhysicalStatus.Unknown}}}).Choice==Decision.HoldManagedUnknown);
P("unknown post-remake physical source not zero",Req(q with {Current=b with {Physical=PhysicalStatus.Unknown}}).Choice==Decision.HoldManagedUnknown);
P("known exact empty physical source is not genesis",Req(q with {Current=b with {Physical=PhysicalStatus.VerifiedEmpty}}).Choice==Decision.BlockProvenSubsequentDirect);
foreach(var mismatched in new[]{f with{Lineage="unrelated"},f with{ExactNamedSave="named-slot-B"},f with{Business="C"},
             f with{NativeHome="nearby-store"},f with{OwnerFaction="different-owner"},f with{NativeTemplate="different-template"}})
    P("exact scope mismatch "+mismatched,Req(q with{Current=b with{Extracted=mismatched}}).Choice==Decision.HoldManagedUnknown);
P("different native worlds cannot reuse live activation reference",Req(q with {Current=b with {NativeWorld=new object()}}).Choice==Decision.HoldManagedUnknown);
P("stale revision cannot anchor",Req(q with {Current=b with {LedgerRevision=3}}).Choice==Decision.HoldManagedUnknown);
P("old event must be strictly earlier",Req(q with {PriorActivation=a with {Installed=h with{Tick=900}}}).Choice==Decision.HoldManagedUnknown);
P("home only with no activation refused",Req(q with {PriorActivation=a with {NativeActivated=false}}).Choice==Decision.HoldManagedUnknown);
P("unverified old template owner held",Req(q with {PriorActivation=a with {HomeOwnerTemplateVerified=false}}).Choice==Decision.HoldManagedUnknown);
P("living absentee is distinct from dead predecessor",Req(q with {VendorSuccessor=dead with{MedicalDead=false}}).Choice==Decision.HoldManagedUnknown);
P("unknown DiedTick is not dead",Req(q with {VendorSuccessor=dead with{PriorMedicalDeathTick=-1}}).Choice==Decision.HoldManagedUnknown);
P("future death cannot prove predecessor",Req(q with {VendorSuccessor=dead with{PriorMedicalDeathTick=901}}).Choice==Decision.HoldManagedUnknown);
P("unknown unique spawn is not replacement",Req(q with {VendorSuccessor=dead with{NativeSuccessorSpawned=false}}).Choice==Decision.HoldManagedUnknown);
P("unknown predecessor binding held",Req(q with {VendorSuccessor=dead with{NativePredecessorLinked=false}}).Choice==Decision.HoldManagedUnknown);
P("reused old stable ID is not a different successor",Req(q with {Current=b with{SellerStable=91},VendorSuccessor=dead with{NewSeller=91}}).Choice==Decision.HoldManagedUnknown);
P("MakeShop cannot reuse exact prior native Shop reference",Req(q with {Current=b with {NativeShop=shopA}}).Choice==Decision.HoldManagedUnknown);

var same=q with{NativeRoute=Route.OtherDirectRefill,Current=h with{Tick=900},ShopRelation=Relation.SameNativeShop,VendorSuccessor=null};
P("same persistent seller and same native Shop proven direct blocked",Evaluate(row,e with{NativeFillCount=3},same).Choice==Decision.BlockProvenSubsequentDirect);
P("same shop direct with diverged counter held",Evaluate(row,e with{NativeFillCount=4},same).Choice==Decision.HoldManagedUnknown);
P("same nominal shop with different ref held",Evaluate(row,e with{NativeFillCount=3},same with{Current=same.Current with{NativeShop=shopB}}).Choice==Decision.HoldManagedUnknown);
VaryPeriodic();
void VaryPeriodic()
{
    var t=same with{NativeRoute=Route.NativePeriodicDue};
    P("scheduled exact scoped periodic remains existing verdict",Evaluate(row,e with{NativeFillCount=3},t).Choice==Decision.BlockExistingPeriodic);
    P("scheduled native counter drift retains existing fail-closed verdict",Evaluate(row,e with{NativeFillCount=4},t).Choice==Decision.HoldManagedUnknown);
}
var gf=f with{ExactNamedSave=null};
var genesis=q with{Licensed=gf,Current=b with{Extracted=gf,Physical=PhysicalStatus.VerifiedEmpty},NativeStartKindNewGame=true,
    NativeWorldHadNoSave=true,FirstNativeActivationForHome=true,ShopRelation=Relation.Unknown,PriorActivation=null,VendorSuccessor=null};
var start=row with{State=R.Stage.GenesisPending,FillWitness=0};
var ev=e with{VerifiedNewWorldSpawn=true};
P("exact NewGame first shop delegates to old one-shot authority",Evaluate(start,ev,genesis).Choice==Decision.PermitOneVerifiedGenesis);
P("new mounted amount with unknown stock is held",Evaluate(start,ev,genesis with{Current=genesis.Current with{Physical=PhysicalStatus.Unknown}}).Choice==Decision.HoldManagedUnknown);
P("later first observed shop not necessarily first generated",Evaluate(start,ev,genesis with{FirstNativeActivationForHome=false}).Choice==Decision.HoldManagedUnknown);
P("old zero-fill named save never gets genesis",Evaluate(start,ev,genesis with{Licensed=f,Current=genesis.Current with{Extracted=f}}).Choice==Decision.HoldManagedUnknown);
P("scheduled path never authorizes fresh genesis",Evaluate(start,ev,genesis with{NativeRoute=Route.NativePeriodicDue}).Choice==Decision.HoldManagedUnknown);
var flight=R.BeginGenesis(start,ev)!;
var genesisFlight=genesis with{Current=genesis.Current with{LedgerRevision=flight.Revision}};
P("already in flight does not permit duplicate genesis",Evaluate(flight,ev,genesisFlight).Choice==Decision.HoldManagedUnknown);
var received=R.AcceptGenesisReceipt(flight,ev with{NativeFillCount=1},true,0)!;
P("verified original receipt transitions existing policy once",received.State==R.Stage.Managed&&
      R.AcceptGenesisReceipt(received,ev with{NativeFillCount=1},true,0)==null);
P("managed new-world later call cannot re-arm initial generation",Evaluate(received,ev,
      genesis with{Current=genesis.Current with{LedgerRevision=received.Revision}}).Choice==Decision.HoldManagedUnknown);
Console.WriteLine("NATIVE_REFILL_ORIGIN_STRUCTURAL only pure model no native callback, fixture, cash, stock, writer, or installation");
