using System;
static class Program {
 static Demand Need(string id="mine-need",long revision=1)=>new(id,"mine-1","region-1",DestinationRole.HungryMine,"food:v1",3,revision,true,true);
 static Surplus Feed(string origin="local-1",string lot="lot-1")=>new(origin,"region-1","food:v1",lot,10,5,0,3,7,true,true);
 static Policy Local=>new(Mode.IndependentLocal,"region-1","capital-depot");
 static Policy Center=>new(Mode.Centralized,"region-1","capital-depot");
 static AllocationObservation On(string id="r1")=>new(id,"local-1","lot-1","food:v1",3,7,8,10,7,"actual-holder",0,3,true);
 static Outcome End(ClaimStage stage,bool same,long revision=8)=>new("r1","lot-1","food:v1","local-1","mine-1",3,stage,revision,true,same,same);
 static void Check(bool g,string n){if(!g)throw new Exception(n);Console.WriteLine("M22_STRUCTURAL "+n);}
 static void Main(){
  var c=new DispatchContract();
  Check(!c.Reserve("r1",Local,Need(),Feed() with {Retain=8},3),"retention-floor");
  Check(!c.Reserve("r1",Local,Need(),Feed() with {Attested=false},3),"unknown-is-not-surplus");
  Check(!c.Reserve("r1",Local,Need() with {SelfSupplyFailed=false},Feed(),3),"self-supply-first");
  Check(!c.Reserve("r1",Local,Need(),Feed() with {District="region-2"},3),"local-not-foreign");
  Check(!c.Reserve("r1",Center,Need(),Feed(),3),"central-policy-not-local-fallback");
  Check(c.Reserve("r1",Local,Need(),Feed(),3),"reserve-exact-lot");
  Check(!c.Reserve("r2",Local,Need("another"),Feed("local-1","lot-2"),3),"independent-demand-still-fenced-by-source-floor");
  Check(c.ObserveAllocation(On())&&!c.ObserveAllocation(On()),"witnessed-allocation-at-most-once");
  Check(c.ObserveOutcome(End(ClaimStage.Intercepted,false))&&!c.ObserveOutcome(End(ClaimStage.Intercepted,false)),"interception-terminal");
  Check(!c.Reserve("r2",Center,Need(revision:2),Feed("capital-depot","lot-1"),3),"intercepted-lot-never-reused");
  Check(!c.Reserve("r2",Center,Need(),Feed("capital-depot","lot-2"),3),"fresh-demand-required-to-switch");
  Check(c.Reserve("r2",Center,Need(revision:2),Feed("capital-depot","lot-2"),3),"explicit-central-switch-new-origin-and-lot");
  c=new();
  Check(c.Reserve("r1",Local,Need(),Feed(),3)&&c.ObserveOutcome(End(ClaimStage.Refused,true,7))&&c.Reserve("r2",Local,Need(revision:2),Feed("local-2","lot-2"),3),"exact-no-move-refusal-then-new-local");
  c=new();
  Check(c.Reserve("r1",Local,Need(),Feed(),3)&&!c.ObserveAllocation(On() with {HolderAfter=2})&&c.Get("r1")?.Stage==ClaimStage.Frozen&&
     !c.Reserve("r2",Center,Need(revision:2),Feed("capital-depot","lot-2"),3),"ambiguous-physical-delta-freezes-switch");
  c=new();
  Check(c.Reserve("cap",Center,Need("capital-need") with {Destination="capital-city",Role=DestinationRole.Capital},Feed("capital-depot"),3),"capital-is-explicit-separate-destination");
  c=new();
  Check(c.Reserve("r1",Local,Need(),Feed(),3)&&c.ObserveAllocation(On())&&c.ObserveOutcome(End(ClaimStage.Delivered,false))&&
      !c.Reserve("r2",Center,Need(revision:2),Feed("capital-depot","lot-2"),3),"delivered-demand-not-replayed");
  var parallel=new DispatchContract();int wins=0;
  System.Threading.Tasks.Parallel.For(0,20,i=>{if(parallel.Reserve("r"+i,Local,Need("d"+i),Feed("local-1","lot-"+i),3))System.Threading.Interlocked.Increment(ref wins);});
  Check(wins==1,"concurrent-surplus-one-winner");
  Console.WriteLine("NO_NATIVE_GAMEPLAY_MOVEMENT_PAYOUT_AUTHORITY_OR_PERSISTENCE");
 }
}
