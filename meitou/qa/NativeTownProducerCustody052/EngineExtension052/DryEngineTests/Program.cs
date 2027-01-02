using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using System.Numerics;
using Meitou.Content;
using Meitou.Data;
using Meitou.Data.Gameplay;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using static Meitou.Simulation.Production.ProductionSystem;

ItemInstance Unit() => new()
{
    Record = DryQaRaw, Type = FcsRecordType.Item, Quantity = 1, MaxCharges = 1, Charges = 1, Width = 6, Height = 4, MaterialId = DryQaMaterial,
};
var source = new Machine
{
    Site = "townwork:" + DryQaDonor, Status = 1,
    Data = new() { Id = "2073-gamedata.base", Name = "synthetic quarry", Function = MachineData.MineFunction },
    Output = new(new(DryQaRaw, 2)) { Count = 2, Progress = .27f },
};
var target = new Machine
{
    Site = "townwork:" + DryQaTarget, Status = 2,
    Data = new() { Id = "1863-gamedata.base", Name = "synthetic processor", Function = MachineData.RefineryFunction },
    Inputs = [new(new(DryQaRaw, 2, 1))],
    Output = new(new("580-gamedata.base", 2)),
};
var inv = new Inventory(8, 10);
var offered = Unit();
var reg = new MachineRegistry();
var ask = new DryUnitAsk(DryUnitLeg.Take, CharacterId.None, new(5, 0, 2, 0, 0), null);
int n = 0;
DryUnitReceipt Call(DryUnitAsk q, long tick = 5, Inventory? bag = null, ItemInstance? canonical = null) =>
    CommitPreparedDryUnit(reg, tick, source, target, bag ?? inv, canonical ?? offered, q);
void Assert(bool yes, string why)
{
    if (!yes) throw new InvalidOperationException(why);
    n++;
}
void Refuse(DryUnitReason reason, Func<DryUnitReceipt> fn)
{
    var snap = (source.Output!.Count, source.Status, source.Output.Progress, target.Inputs[0].Count,
        target.Inputs[0].Level, reg.Version, inv.Items.Count);
    var result = fn();
    Assert(result.Reason == reason && result.Token is null && result.Before == default && result.After == default &&
        snap == (source.Output!.Count, source.Status, source.Output.Progress, target.Inputs[0].Count,
            target.Inputs[0].Level, reg.Version, inv.Items.Count), $"No unchanged {reason} ({result.Reason})");
}
Refuse(DryUnitReason.Stale, () => Call(ask, 6));
Refuse(DryUnitReason.Stale, () => Call(ask with { Expected = ask.Expected with { Source = 1 } }));
Refuse(DryUnitReason.WrongUnit, () => Call(ask, canonical: Unit().WithQuantity(2)));
var full = new Inventory(1, 1);
var unrelated = Unit();
unrelated.Section = "main";
full.Items.Add(unrelated);
Refuse(DryUnitReason.Stale, () => Call(ask, bag: full));
var packed = new Inventory(6, 4);
var block = new ItemInstance { Record="unrelated test", Width=1, Height=1, Quantity=1, Section="main" };
packed.Items.Add(block);
Refuse(DryUnitReason.NoRoom, () => Call(ask, bag: packed));
Assert(packed.Items is [var item] && ReferenceEquals(item, block), "Occupied cell altered on refusal.");
target.Inputs[0].Level = .12f;
Refuse(DryUnitReason.WrongRecipe, () => Call(ask));
target.Inputs[0].Level = 0;
var genericStone = Unit(); genericStone.MaterialId = "";
Refuse(DryUnitReason.WrongUnit, () => Call(ask, canonical: genericStone));
var taken = Call(ask);
Assert(taken.Reason == DryUnitReason.Committed && taken.Before == ask.Expected && taken.After == new DryUnitCut(5, 1, 1, 1, 0) &&
    source.Status == 2 && source.Output!.Count == 1 && source.Output.Progress == .27f && inv.Items is [var tracked] &&
    ReferenceEquals(tracked, taken.Token) && reg.Version == 1, "Exact Take failed.");
Refuse(DryUnitReason.Stale, () => Call(ask));
var put = new DryUnitAsk(DryUnitLeg.Put, CharacterId.None, taken.After with { Tick = 6 }, taken.Token);
Refuse(DryUnitReason.WrongUnit, () => Call(put with { Token = Unit() }, 6, canonical: Unit()));
Refuse(DryUnitReason.WrongUnit, () => Call(put, 6, canonical: Unit().WithQuantity(2)));
var placed = Call(put, 6, canonical: Unit());
Assert(placed.Reason == DryUnitReason.Committed && placed.After == new DryUnitCut(6, 2, 1, 0, 1) &&
    inv.Items.Count == 0 && target.Inputs[0].Count == 1 && source.Output!.Count == 1 && reg.Version == 2, "Exact Put failed.");
Refuse(DryUnitReason.Stale, () => Call(put, 6, canonical: Unit()));
var game = GameInstall.Open(@"D:\Kenshi-LEB-Test\game");
var database = GameDatabase.Load(LoadOrder.BaseGame(game));
var factory = new ItemFactory(database, GameConstants.FromDatabase(database));
var actualStone = factory.Create(DryQaRaw, 1) ?? throw new InvalidOperationException("Native raw stone record absent.");
Console.WriteLine($"stock canary rec={actualStone.Record} ty={actualStone.Type} fn={actualStone.ItemFunction} C={actualStone.Charges}/{actualStone.MaxCharges} dims={actualStone.Width}x{actualStone.Height} F={actualStone.IsFood} M={actualStone.MaterialId} Co={actualStone.CompanyId} T={actualStone.Tags} Mark={actualStone.Mark}");
var actualTake = Call(new(DryUnitLeg.Take, CharacterId.None, new(7, 2, 1, 0, 1), null), 7, canonical: actualStone);
Assert(actualTake.Reason == DryUnitReason.Committed && ReferenceEquals(actualTake.Token, actualStone) &&
    source.Output!.Count == 0 && target.Inputs[0].Count == 1, $"Vanilla item factory refused: {actualTake.Reason}.");
var actualPut = Call(new(DryUnitLeg.Put, CharacterId.None, actualTake.After with { Tick = 8 }, actualStone), 8,
    canonical: factory.Create(DryQaRaw, 1));
Assert(actualPut.Reason == DryUnitReason.Committed && inv.Items.Count == 0 && target.Inputs[0].Count == 2,
    "Same vanilla token not consumed at deposit.");
using var dryEmptyWorld = new World(new WorldSettings(), new OpenGroundWalkability((_, _) => 0));
var production = new ProductionSystem(database, factory.Constants, new Meitou.Simulation.Bodies.BodyOptions(), factory, null);
var qaAsk = new DryUnitAsk(DryUnitLeg.Take, CharacterId.None,
    new(dryEmptyWorld.Tick, dryEmptyWorld.Machines.Version, 0, 0, 0), null);
Assert(production.TryTransferUnit(dryEmptyWorld, qaAsk).Reason == DryUnitReason.WrongPhase,
    "Prototype accepted work outside Commit.");
dryEmptyWorld.Characters.Phase = TablePhase.Commit; // test shell only, no world tick or game
Assert(production.TryTransferUnit(dryEmptyWorld, qaAsk with { Expected = qaAsk.Expected with { Tick = qaAsk.Expected.Tick + 1 } }).Reason ==
    DryUnitReason.Stale, "Prototype accepted an out-of-tick plan.");
Assert(production.TryTransferUnit(dryEmptyWorld, qaAsk).Reason == DryUnitReason.NotQa && dryEmptyWorld.Machines.Version == 0,
    "Prototype admitted non-QA world or changed its empty registry.");
dryEmptyWorld.Characters.Phase = TablePhase.Outside;
var man=MachineData.From(database,database.Find("1863-gamedata.base")!)!;
Assert(man.Inputs is [{Item:"1515-gamedata.base",Rate:2}]&&man.Output is {Item:"580-gamedata.base"},
    "Native manual processor FCS does not use 2 raw stone per nominal output.");
float oneUnitWorkMaximum=1/man.Inputs[0].Rate;
Assert(oneUnitWorkMaximum<.999f&&MathF.Ceiling(.999f*man.Inputs[0].Rate)==2,
    "One delivered unit cannot complete virgin output work.");
Console.WriteLine($"Native refinery {man.Id}: input {man.Inputs[0].Item} rate={man.Inputs[0].Rate} capacity={man.Inputs[0].Capacity}; 1 unit advances at most {oneUnitWorkMaximum}; output {man.Output!.Value.Item}.");
using var planner=new DryCarryPlanner();
Assert(planner.Pulse(dryEmptyWorld,production).Reason=="not-serial-commit","Planner may not act outside Commit.");
dryEmptyWorld.Characters.Phase=TablePhase.Commit;
Assert(planner.Pulse(dryEmptyWorld,production).Reason=="exact-native-scope-not-ready"&&dryEmptyWorld.Machines.Version==0,
    "Planner changed an unbound World.");
var first=new Vector3(1,1,1);var mid=new Vector3(71,1,1);var finish=new Vector3(141,1,1);
var route=new PathResult([first,mid,finish]);
Assert(DryCarryPlanner.ExactDryRoute(route,first,finish,_=>true),"Complete bounded route refused.");
Assert(DryCarryPlanner.ExactDryRoute(new([finish,mid,first]),finish,first,_=>true),"Return route refused.");
Assert(!DryCarryPlanner.ExactDryRoute(route with {Exact=2},first,finish,_=>true),"Provisional route accepted.");
Assert(!DryCarryPlanner.ExactDryRoute(route with {IsDeadEnd=true},first,finish,_=>true),"Dead-end route accepted.");
Assert(!DryCarryPlanner.ExactDryRoute(route,first,finish,p=>p.X is <31 or >50),"Unsafe segment between path vertices accepted.");
Assert(!DryCarryPlanner.ExactDryRoute(route,new(5,1,1),finish,_=>true),"Wrong live path origin accepted.");
Assert(!DryCarryPlanner.ExactDryRoute(new([first,new Vector3(float.NaN,1,1),finish]),first,finish,_=>true),"Invalid intermediate point accepted.");
dryEmptyWorld.Characters.Phase=TablePhase.Outside;
var stockHost=new DryQaCarryHost();
using(var controlWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[stockHost]))
{
    controlWorld.TellReady(false);controlWorld.RunTick(publish:false,views:false);
    Assert(!stockHost.WantsRegistration&&stockHost.CommitVisits==0&&stockHost.PlannerPulses==0&&stockHost.Last is null&&
        controlWorld.Machines.Version==0,"Default World dispatched dry goal/planner.");
}
var lockedHost=new DryQaCarryHost(DryQaCarryHost.Mode.Active);
using(var lockedWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[lockedHost]))
{
    lockedWorld.TellReady(false);lockedWorld.RunTick(publish:false,views:false);
    Assert(!lockedHost.WantsRegistration&&lockedHost.CommitVisits==1&&lockedHost.PlannerPulses==0&&
        lockedWorld.Machines.Version==0,"Active without stage approval dispatched planner.");
}
// Actual World dispatch must wait for native warehouse admission, never pulse or register on an unbound scene.
using(var warehouseHost=new DryQaCarryHost(DryQaCarryHost.Mode.ActiveTwo,physicalStageApproved:true,warehouseStage:true))
using(var warehouseUnbound=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[warehouseHost]))
{
    warehouseUnbound.TellReady(false);warehouseUnbound.RunTick(publish:false,views:false);
    Assert(warehouseHost.PlannerPulses==0&&warehouseHost.CommitVisits==0&&warehouseUnbound.Machines.Version==0,
        "Warehouse host bypassed its earliest serial Commit admission.");
}
var nativeHost=new DryQaCarryHost(DryQaCarryHost.Mode.Active,physicalStageApproved:true);
var extensions=new SimulationExtensions();
const string claimOwner=DryQaCarryHost.GoalOwner;
extensions.GoalTypes[DryCarryGoal]=new(claimOwner,"QA only");
extensions.TaskOwners[DryCarryGoal]=claimOwner;
extensions.TaskOwners[DryCarryWalk]=claimOwner;
extensions.TaskOwners[DryQaCarryHost.WaitRow]=claimOwner;
SimulationExtensions.Made(nativeHost,new(claimOwner,"qa-native-source-test",SystemAnchor.End,_=>nativeHost));
var nativeAi=new AiSystem(PopulationData.Create(database,[])){Extensions=extensions};
using(var unbound=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[nativeAi,production,nativeHost]))
{
    unbound.TellReady(false);
    Assert(nativeHost.WantsRegistration&&nativeAi.Duties?.IsMod(DryCarryGoal)==true,
        "Native chooser did not register the claimed QA goal.");
    unbound.RunTick(publish:false,views:false);
    Assert(nativeHost.CommitVisits==1&&nativeHost.PlannerPulses==1&&nativeHost.Last?.Reason=="exact-native-scope-not-ready"&&
        nativeHost.StartCalls==0&&nativeHost.EndCalls==0&&unbound.Machines.Version==0,
        "Claimed mode didn't dispatch the bounded scope check or touched an unauthenticated world.");
    unbound.Characters.Phase=TablePhase.Commit;
    var nativeScratch=unbound.Machines;
    var barrierSource=new Machine
    {
        Site="townwork:"+DryQaDonor,Status=2,Data=source.Data,Output=new(new(DryQaRaw,2)){Count=1}
    };
    var barrierTarget=new Machine
    {
        Site="townwork:"+DryQaTarget,Status=2,Data=target.Data,
        Inputs=[new(new(DryQaRaw,20,2))],Output=new(new("580-gamedata.base",2))
    };
    var barrierBag=new Inventory(8,10);
    var baselineCut=new DryUnitCut(unbound.Tick,nativeScratch.Version,1,0,0);
    var barrierTake=CommitPreparedDryUnit(nativeScratch,unbound.Tick,barrierSource,barrierTarget,
        barrierBag,Unit(),new(DryUnitLeg.Take,CharacterId.None,baselineCut,null));
    Assert(barrierTake is {Reason:DryUnitReason.Committed,Token:not null},"Detached staged barrier take failed.");
    var putCut=CommitPreparedDryUnit(nativeScratch,unbound.Tick,barrierSource,barrierTarget,
        barrierBag,Unit(),new(DryUnitLeg.Put,CharacterId.None,barrierTake.After,barrierTake.Token));
    Assert(putCut.Reason==DryUnitReason.Committed&&barrierBag.Items.Count==0&&barrierTarget.Inputs[0].Count==1,
        "Expected exact native-kernel receipt for barrier test.");
    Assert(!nativeHost.TrySealTerminal(unbound,putCut with {After=putCut.After with {Target=0}}),
        "Incomplete before/after receipt sealed the next tick.");
    Assert(!nativeHost.TrySealTerminal(unbound,putCut with {After=putCut.After with {Tick=unbound.Tick+1}}),
        "Cross-tick receipt sealed the next tick.");
    Assert(nativeHost.TrySealTerminal(unbound,putCut)&&nativeHost.TerminalReceipt==putCut&&
        !nativeHost.TrySealTerminal(unbound,putCut),
        "Same-tick exact put receipt did not seal exactly once.");
    unbound.Characters.Phase=TablePhase.Outside;
    var sealedAt=unbound.Tick;
    unbound.RunTick(publish:false,views:false);
    Assert(unbound.Tick==sealedAt&&nativeHost.CommitVisits==1&&nativeHost.PlannerPulses==1,
        "An engine tick began after the terminal put fence.");
}

var faultLog=new List<string>();
var faultHost=new DryQaCarryHost(DryQaCarryHost.Mode.Active,physicalStageApproved:true,log:faultLog.Add);
SimulationExtensions.Made(faultHost,new(claimOwner,"qa-malformed-post-put",SystemAnchor.End,_=>faultHost));
var faultAi=new AiSystem(PopulationData.Create(database,[])){Extensions=extensions};
using(var faultWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[faultAi,production,faultHost]))
{
    faultWorld.TellReady(false);
    faultWorld.Characters.Phase=TablePhase.Commit;
    var bogus=new DryUnitReceipt(DryUnitReason.Committed,new(faultWorld.Tick,0,9,1,0),new(faultWorld.Tick,1,8,0,1),null);
    Assert(!faultHost.CompleteDeliveryFence(faultWorld,new CharacterId(3,1),bogus)&&
        faultHost.TerminalReceipt is null&&faultHost.FaultBlocksRemainder(faultWorld)&&faultHost.BlockNextTick(faultWorld)&&
        faultLog.Count(x=>x.Contains("\"terminal\":\"fault-frozen\"",StringComparison.Ordinal)&&x.Contains("\"pass\":false",StringComparison.Ordinal))==1&&
        !faultLog.Any(x=>x.Contains("PUT",StringComparison.Ordinal)),
        "An invalid delivered receipt did not lock both serial remainder and next tick, or falsely claimed PUT.");
    var frozen=faultWorld.Tick;
    faultWorld.RunTick(publish:false,views:false);
    Assert(faultWorld.Tick==frozen&&faultHost.CommitVisits==0&&faultWorld.Machines.Version==0,
        "An invalid receipt allowed another world mutation.");
    faultWorld.Characters.Phase=TablePhase.Outside;
}
var life=new GoalLifecycleProbe();
SimulationExtensions.Made(life,new(claimOwner,"qa-goal-lifetime-test",SystemAnchor.End,_=>life));
var lifeAi=new AiSystem(PopulationData.Create(database,[])){Extensions=extensions};
var flat=new OpenGroundWalkability((_,_)=>0);
using var paths=new PathService(flat,true);
using var labWorld=new World(new WorldSettings(),flat,[new MovementSystem(paths),lifeAi,life]);
var squadTest=new Squad {Id=11,TemplateId="offline-chooser-test"};
var npcMind=new AiMind {Squad=squadTest,Goal=new AiGoal(new AiTask("previous-native-quarry","Previous native quarry",TaskType.AutoLabouringMines,default,default,default),0,24,1), Behaviour=AiBehaviour.Work,WorkActive=true,WorkClip="stonemine"};
var npc=new CharacterCold {Ai=npcMind,IsPlayer=false,ActionClip="stonemine"};
var who=labWorld.Characters.Spawn(new CharacterHot
    {Alive=true,Task=(byte)CharacterTask.Idle,Position=new Vector3(100,0,100)},npc,labWorld.Tick);
var duty=lifeAi.Duties??throw new InvalidOperationException("Native chooser is missing.");
var selectedTask=new AiTask("qa-dry-chooser-sandbox","QA selected test goal",DryCarryGoal,default,default,default);
var testGoal=new AiGoal(selectedTask,0,24,1);
labWorld.Characters.Phase=TablePhase.Commit;
Assert(DryQaCarryHost.StartHeldWalk(labWorld,who.Slot,new(115,0,100))==StartResult.NotEligible&&
    npc.Running is null,"Unheld native walk was dispatched.");
Assert(!DryCarryPlanner.NativeQuarryReleased(npcMind,0),"Old native goal not released just because body stands idle.");
duty.PrepareStartMailbox(1);
lifeAi.DryQaTestUseChosenGoal(labWorld,who.Slot,npcMind,testGoal,new Blackboard([]));
Assert(npcMind.Behaviour==AiBehaviour.Duty&&!npcMind.WorkActive&&npc.ActionClip is null&&
    npc.Running is {Row:TaskType.Idle,Source:TaskSource.Goal},
    "Native goal adoption did not naturally stop standing quarry work before custom Start.");
Assert(!DryCarryPlanner.NativeQuarryReleased(npcMind,1)&&DryCarryPlanner.NativeQuarryReleased(npcMind,0),
    "Role handoff ignored remaining native operator slot.");
duty.Step(labWorld,1);
Assert(life.Starts==1&&npc.Running is {Row:DryQaCarryHost.WaitRow,Source:TaskSource.Goal,Task:CharacterTask.Idle}&&
    ModGoals.Holds(labWorld,who.Slot,DryCarryGoal),"Native chooser did not turn Wait into an owned hold.");
Assert(DryQaCarryHost.StartHeldWalk(labWorld,who.Slot,new(115,0,100))==StartResult.Started&&
    npc.Running is {Row:DryCarryWalk,Source:TaskSource.Goal,Task:CharacterTask.GoTo}&&
    TaskStart.OnAiWalk(labWorld.Characters,who.Slot)&&ModGoals.Holds(labWorld,who.Slot,DryCarryGoal),
    "Native task did not transition from held Wait to owned Walk.");
duty.Leave(npcMind);duty.Step(labWorld,1);
Assert(life.Ends==1&&!ModGoals.Holds(labWorld,who.Slot,DryCarryGoal)&&
    DryQaCarryHost.StartHeldWalk(labWorld,who.Slot,new(130,0,100))==StartResult.NotEligible,
    "Displaced native goal retained/restarted its walk.");
labWorld.Characters.Phase=TablePhase.Outside;
Assert(!DryQaCarryHost.TravelThreshold(DryCarryStep.Travelling,1)&&
    DryQaCarryHost.TravelThreshold(DryCarryStep.Travelling,2)&&
    DryQaCarryHost.TravelThreshold(DryCarryStep.Travelling,3)&&
    !DryQaCarryHost.TravelThreshold(DryCarryStep.WalkIssued,2),"Travel telemetry must flag the threshold only during travel.");
var window=new DryQaControlWindow();
Assert(window.Sample(10,who,0,false,true)==0&&window.Sample(11,who,1,true,true)==0&&
    window.Sample(1210,who,1,false,true)==0&&window.Sample(1211,who,2,false,true)==1,
    "Control needs a clean native edge and 1200 complete ticks.");
window=new DryQaControlWindow();
Assert(window.Sample(10,who,0,false,true)==0&&window.Sample(12,who,1,true,true)==-1,
    "Control cannot infer the native edge across missing samples.");
window=new DryQaControlWindow();
Assert(window.Sample(10,who,0,false,true)==0&&window.Sample(11,who,1,true,true)==0&&
    window.Sample(12,who,1,false,false)==-1,"Control does not ignore dirty state after production.");
Assert(DryCarryPlanner.QuarryEvidenceBits(true,1,1,true,true,true,true,true)==0&&
    DryCarryPlanner.QuarryEvidenceBits(true,1,1,true,true,true,false,false)==0xC0&&
    DryCarryPlanner.QuarryEvidenceBits(false,2,0,false,false,false,false,false)==0xFF,
    "Quarry reject telemetry must preserve proof predicates and distinguish contact from nav.");
using(var diagnosis=new DryQaCarryHost(DryQaCarryHost.Mode.Diagnose,true))
{
    diagnosis.OnDryQaCommit(labWorld);
    Assert(!diagnosis.WantsRegistration&&diagnosis.CommitVisits==0&&diagnosis.PlannerPulses==0&&
        !diagnosis.BlockNextTick(labWorld),"Read-only diagnosis must never dispatch or freeze.");
}
var edge=new DryQaDiagnosticWindow();
Assert(edge.Observe(who,1)==-1&&edge.Observe(who,0)==0&&edge.Observe(CharacterId.None,-1)==0&&edge.Observe(who,1)==1,
    "Diagnosis needs the exact same actor and witnessed virgin source.");
var meshWalk=new Meitou.Simulation.Navigation.NavmeshWalkability((_,_)=>0);
var adapter=new Meitou.Simulation.Navigation.NavAdapter(meshWalk);
var meshCut=meshWalk.World;int doorCut=meshWalk.Doors.Version;
Assert(ReferenceEquals(DryCarryPlanner.NativeNav(adapter),meshWalk)&&DryCarryPlanner.NativeNav(flat) is null&&
    DryCarryPlanner.NativeNavIsFresh(adapter,adapter,meshWalk,meshCut,doorCut)&&
    !DryCarryPlanner.NativeNavIsFresh(new Meitou.Simulation.Navigation.NavAdapter(meshWalk),adapter,meshWalk,meshCut,doorCut),
    "Native typed adapter must unwrap, with strict adapter instance identity and no flat fallback.");
meshWalk.Doors.Set("qa-native-door",true);
Assert(!DryCarryPlanner.NativeNavIsFresh(adapter,adapter,meshWalk,meshCut,doorCut),"Door mask change must invalidate route.");
doorCut=meshWalk.Doors.Version;
meshWalk.SetWorld(meshCut.With(new Meitou.Simulation.Navigation.ZoneNavMesh
{
    ZoneX=44, ZoneZ=11, Vertices=[], Polygons=[], Neighbours=[], Areas=[], Kept=[],
    BoundsMin=System.Numerics.Vector2.Zero, BoundsMax=System.Numerics.Vector2.One
}));
Assert(!DryCarryPlanner.NativeNavIsFresh(adapter,adapter,meshWalk,meshCut,doorCut),"Mesh replacement must invalidate route.");
var interruption=new DryQaInterruptionWindow();
var working=new DryQaInterruptionWindow.State(true,true,false,false,false,false,true,1,"quarry","Idle");
var fighting=working with{FullScope=false,Combat=true,Operators=0};
Assert(interruption.Sample(100,working,.9f,out var flatCut)&&!flatCut&&
    !interruption.Sample(101,working,.91f,out _)&&interruption.Sample(102,fighting,.91f,out _)&&
    !interruption.Sample(400,fighting,.91f,out _)&&interruption.Sample(401,fighting,.91f,out flatCut)&&flatCut&&
    !interruption.Sample(402,fighting,.91f,out _)&&interruption.Sample(403,fighting with{MineAvailable=false,Operators=null},null,out flatCut)&&!flatCut,
    "Diagnosis logs interruption, stalled progress and unavailable views only at transitions.");
Assert(DryCarryPlanner.GeometryBits(true,true,true,true,true,true)==0&&
    DryCarryPlanner.GeometryBits(false,false,false,false,false,false)==7&&
    DryCarryPlanner.GeometryBits(true,true,true,false,false,false)==56,
    "Geometry telemetry distinguishes absent floor from rejected surface, snap and travel.");
var approachOrigin=new Vector3(0,0,0);
var approachMarker=new Vector3(150,0,0);
Assert(DryCarryPlanner.ValidWorkApproach(approachOrigin,approachMarker,new(150,0,8),true,true)&&
    !DryCarryPlanner.ValidWorkApproach(approachOrigin,approachMarker,new(150,0,8.01f),true,true)&&
    !DryCarryPlanner.ValidWorkApproach(approachOrigin,approachMarker,approachMarker,false,true)&&
    !DryCarryPlanner.ValidWorkApproach(approachOrigin,approachMarker,approachMarker,true,false)&&
    !DryCarryPlanner.ValidWorkApproach(new(200,0,0),approachMarker,approachMarker,true,true)&&
    !DryCarryPlanner.ValidWorkApproach(approachOrigin,approachMarker,new(float.NaN,0,0),true,true),
    "Native marker approach still requires finite exact surface, prospective contact, <=8 snap and 100..280 spacing.");
var secondActor=new CharacterId(77,0); var foreignActor=new CharacterId(78,0);
Assert(DryCarryPlanner.SecondLotSpacing(true,1,secondActor,secondActor,secondActor)&&
    !DryCarryPlanner.SecondLotSpacing(false,1,secondActor,secondActor,secondActor)&&
    !DryCarryPlanner.SecondLotSpacing(true,0,secondActor,secondActor,secondActor)&&
    !DryCarryPlanner.SecondLotSpacing(true,1,null,secondActor,secondActor)&&
    !DryCarryPlanner.SecondLotSpacing(true,1,foreignActor,secondActor,secondActor)&&
    !DryCarryPlanner.SecondLotSpacing(true,1,secondActor,secondActor,foreignActor),
    "Short native second-lot route is only allowed after exact prior actor receipt, not any shorter first route.");
var shortMarker=new Vector3(98,0,0);
Assert(!DryCarryPlanner.ValidWorkApproach(Vector3.Zero,shortMarker,shortMarker,true,true)&&
    DryCarryPlanner.ValidWorkApproach(Vector3.Zero,shortMarker,shortMarker,true,true,true)&&
    !DryCarryPlanner.ValidWorkApproach(Vector3.Zero,shortMarker,new(94.99f,0,0),true,true,true)&&
    !DryCarryPlanner.ValidWorkApproach(Vector3.Zero,shortMarker,shortMarker,false,true,true)&&
    !DryCarryPlanner.ValidWorkApproach(Vector3.Zero,shortMarker,shortMarker,true,false,true)&&
    !DryCarryPlanner.ValidWorkApproach(Vector3.Zero,shortMarker,new(98,0,8.01f),true,true,true),
    "Second native marker keeps finite floor, surface, contact, snap, maximum range and 95 actual movement minimum.");
var shortRoute=new PathResult([Vector3.Zero,new Vector3(49,0,0),shortMarker]);
Assert(!DryCarryPlanner.ExactDryRoute(shortRoute,Vector3.Zero,shortMarker,_=>true)&&
    DryCarryPlanner.ExactDryRoute(shortRoute,Vector3.Zero,shortMarker,_=>true,true)&&
    DryCarryPlanner.ExactDryRoute(new PathResult([shortMarker,new Vector3(49,0,0),Vector3.Zero]),shortMarker,Vector3.Zero,_=>true,true)&&
    !DryCarryPlanner.ExactDryRoute(shortRoute with {Exact=1},Vector3.Zero,shortMarker,_=>true,true)&&
    !DryCarryPlanner.ExactDryRoute(shortRoute,Vector3.Zero,shortMarker,p=>MathF.Abs(p.X-8)>.01f,true)&&
    !DryCarryPlanner.ExactDryRoute(new PathResult([Vector3.Zero,new Vector3(94,0,0)]),Vector3.Zero,new Vector3(94,0,0),_=>true,true)&&
    !DryCarryPlanner.ExactDryRoute(shortRoute,new(3,0,0),shortMarker,_=>true,true),
    "Short second route still needs both exact native endpoints, >=95 complete path, nonprovisional, all sampled surfaces and no dead-end.");
var chooserTrace=new DryQaChooserTrace();
Parallel.For(0,840,i=>{chooserTrace.Ask(i%2==0);chooserTrace.Start(i%7);});
var chooserCut=chooserTrace.Read();
Assert(chooserCut.Asked==840&&chooserCut.Positive==420&&chooserCut.Starts.All(n=>n==120),
    "Chooser trace must preserve disjoint attempts and accepted desire counts across partitions.");
Assert(!chooserTrace.Start(5)&&chooserTrace.Start(6),
    "Tracing native Start must not change its result.");
Assert(DryQaCarryHost.FairQuarryDesire(true,TaskType.AutoLabouringMines,true,1.25f)==1.251f&&
    DryQaCarryHost.FairQuarryDesire(false,TaskType.AutoLabouringMines,true,1.25f)==1f&&
    DryQaCarryHost.FairQuarryDesire(true,TaskType.AutoLabouringMines,false,1.25f)==1f&&
    DryQaCarryHost.FairQuarryDesire(true,TaskType.StayInHome,true,1.25f)==1f&&
    DryQaCarryHost.FairQuarryDesire(true,TaskType.AutoLabouringMines,true,1.5f)==1f,
    "The stock continuity budget is confined to the exact certified candidate and stock quarry incumbent.");
var twolot=new DryTwoLotLedger(labWorld,who);
var token1=new ItemInstance{Record=DryQaRaw,Width=6,Height=4,Quantity=1,Section="main"};
var token2=new ItemInstance{Record=DryQaRaw,Width=6,Height=4,Quantity=1,Section="main"};
DryUnitReceipt TakeLot(long t,int prior,ItemInstance item)=>new(DryUnitReason.Committed,new(t,t,1,0,prior),new(t,t+1,0,1,prior),item);
DryUnitReceipt PutLot(long t,int prior)=>new(DryUnitReason.Committed,new(t,t,0,1,prior),new(t,t+1,0,0,prior+1),null);
bool FeedLot(DryTwoLotLedger l,long t,int prior,ItemInstance item)=>
    l.Quarry(labWorld,who,t,0,0,prior,0,0,0,true,true)&&
    l.Quarry(labWorld,who,t+1,1,0,prior,0,0,0,true,true)&&
    l.Receipt(labWorld,who,DryUnitLeg.Take,t+2,t+3,TakeLot(t+2,prior,item),item,false)&&
    l.Receipt(labWorld,who,DryUnitLeg.Put,t+5,t+6,PutLot(t+5,prior),item,true);
Assert(FeedLot(twolot,100,0,token1)&&FeedLot(twolot,200,1,token2)&&twolot.Delivered==2&&
    !twolot.Receipt(labWorld,who,DryUnitLeg.Take,230,231,TakeLot(230,2,token2),token2,false),
    "Two isolated physical receipts are required; a third transfer is refused.");
Assert(twolot.Work(labWorld,who,206,1,0,.5f,0,true)&&
    twolot.Work(labWorld,who,207,0,.003f,.9985f,0,true)&&
    twolot.Work(labWorld,who,208,0,.0019f,0,1,true)&&twolot.Current==DryTwoLotLedger.Stage.ObservedOutput,
    "Real-operation proof model accounts for fractional input and native output edge separately.");
var leftovers=new DryTwoLotLedger(labWorld,who);
Assert(FeedLot(leftovers,100,0,token1)&&!leftovers.Quarry(labWorld,who,200,1,0,1,0,0,0,true,true),
    "Existing stock cannot certify a second independently mined unit.");
var duplicateToken=new DryTwoLotLedger(labWorld,who);
Assert(FeedLot(duplicateToken,100,0,token1)&&!FeedLot(duplicateToken,200,1,token1),
    "Prior delivered token cannot be used for a second lot.");
var premature=new DryTwoLotLedger(labWorld,who);
Assert(FeedLot(premature,100,0,token1)&&!premature.Quarry(labWorld,who,200,0,0,0,.5f,.25f,0,false,true)&&
    premature.Current==DryTwoLotLedger.Stage.Refused,"Early partial refining is not a two-lot accumulation proof.");
using(var twoActive=new DryQaCarryHost(DryQaCarryHost.Mode.ActiveTwo,true))
using(var twoUnarmed=new DryQaCarryHost(DryQaCarryHost.Mode.ActiveTwo))
using(var twoControl=new DryQaCarryHost(DryQaCarryHost.Mode.ControlTwo,true,controlTwoHorizon:8000))
{
    twoControl.OnDryQaCommit(labWorld);
    Assert(twoActive.WantsRegistration&&!twoUnarmed.WantsRegistration&&!twoControl.WantsRegistration&&
        twoControl.PlannerPulses==0&&twoControl.CommitVisits==0,
        "Only physically approved explicit two-lot active can register; control never dispatches.");
}
Assert(DryQaCarryHost.ImmediatelyBefore(10,11)&&!DryQaCarryHost.ImmediatelyBefore(10,12)&&
    !DryQaCarryHost.ImmediatelyBefore(-1,0)&&!DryQaCarryHost.ImmediatelyBefore(long.MaxValue,0),
    "Only adjacent actual accepted native operator ticks can label OUTPUT.");
var gapWork=new DryTwoLotLedger(labWorld,who);
Assert(FeedLot(gapWork,100,0,token1)&&FeedLot(gapWork,200,1,token2)&&
    gapWork.Work(labWorld,who,206,1,0,.5f,0,true)&&!gapWork.Work(labWorld,who,208,0,.001f,0,1,true),
    "A skipped native operation frame cannot establish the exact output edge.");
var activeTwoLog=new List<string>();
using(var wiredTwo=new DryQaCarryHost(DryQaCarryHost.Mode.ActiveTwo,true,activeTwoLog.Add))
{
    var twoAi=new AiSystem(PopulationData.Create(database,[])){Extensions=extensions};
    SimulationExtensions.Made(wiredTwo,new(claimOwner,"qa-two-live-commit-test",SystemAnchor.End,_=>wiredTwo));
    using var twoWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[twoAi,production,wiredTwo]);
    twoWorld.TellReady(false);
    twoWorld.RunTick(publish:false,views:false);
    Assert(wiredTwo.CommitVisits==1&&wiredTwo.TwoQuarryVisits==1&&wiredTwo.PlannerPulses==1&&
        activeTwoLog.Count(x=>x.StartsWith("DRY2_052 ARMED "))==1&&!activeTwoLog.Any(x=>x.StartsWith("DRY_CARRY052 ARMED ")),
        "Actual World Commit must reach the two-lot quarry probe before planner, never old arming.");
    twoWorld.Characters.Phase=TablePhase.Commit;
    Assert(!wiredTwo.RouteTwoCommitResult(twoWorld,who,new(DryCarryStep.Delivered,"test-missing-receipt"),true)&&
        activeTwoLog.Count(x=>x.StartsWith("DRY2_052 END "))==1&&
        !activeTwoLog.Any(x=>x.StartsWith("DRY_CARRY052 END ")||x.StartsWith("DRY_CARRY052 PUT ")||x.StartsWith("DRY_CARRY052 PICKUP "))&&
        wiredTwo.BlockNextTick(twoWorld),"The host's active-two result routing must fail closed with one terminal and no legacy receipts.");
    twoWorld.Characters.Phase=TablePhase.Outside;
}
Assert(DryCarryPlanner.RecertificationCutFresh(true,1,1)&&
    !DryCarryPlanner.RecertificationCutFresh(false,1,0)&&
    !DryCarryPlanner.RecertificationCutFresh(true,1,1.001f)&&
    !DryCarryPlanner.RecertificationCutFresh(true,31,0)&&
    !DryCarryPlanner.RecertificationCutFresh(true,0,0)&&
    !DryCarryPlanner.RecertificationCutFresh(true,1,float.NaN),
    "Post-pick recertification must require a stable new snapshot and strict current-origin tolerance.");
Meitou.Simulation.Navigation.ZoneNavMesh EmptyZone(int x,int z)=>new(){ZoneX=x,ZoneZ=z,Vertices=[],Polygons=[],Neighbours=[],Areas=[],Kept=[],BoundsMin=Vector2.Zero,BoundsMax=Vector2.One};
// Native With/Without changes actual immutable stamps; no mocked equality or numeric drift waiver.
var localOrigin=new Vector3(56613.96f,949.29114f,-94063.164f);var localGoal=new Vector3(56616.496f,947.50757f,-93992.93f);
var localZone=Meitou.Data.World.WorldLayout.ZoneOf(localOrigin.X,localOrigin.Z);
var localMesh=EmptyZone(localZone.X,localZone.Y);var remoteMesh=EmptyZone(localZone.X+6,localZone.Y+6);
var priorNative=Meitou.Simulation.Navigation.NavWorld.Empty.With(remoteMesh).With(localMesh);
var distantRemoved=priorNative.Without(new Meitou.Data.World.ZoneCoordinate(remoteMesh.ZoneX,remoteMesh.ZoneZ));
var neighborAdded=priorNative.With(EmptyZone(localZone.X+1,localZone.Y));
var ownReplaced=priorNative.With(EmptyZone(localZone.X,localZone.Y));
var localForward=new PathResult([localOrigin,localGoal]);var localReverse=new PathResult([localGoal,localOrigin]);
var localPaths=new[]{localForward,localReverse};var localGoals=new[]{localOrigin,localGoal};
Assert(priorNative.ZoneCount==2&&distantRemoved.ZoneCount==1&&priorNative.StampOf(localZone)>0&&priorNative.StampOf(localZone)==distantRemoved.StampOf(localZone)&&
    DryCarryPlanner.SameNativeSingleZone(priorNative,distantRemoved,localOrigin,localGoals,localPaths),"Actual native remote zone removal preserves exact immutable local mesh/stamp even if slot closes.");
Assert(!DryCarryPlanner.SameNativeSingleZone(priorNative,neighborAdded,localOrigin,localGoals,localPaths)&&
    !DryCarryPlanner.SameNativeSingleZone(priorNative,ownReplaced,localOrigin,localGoals,localPaths)&&
    !DryCarryPlanner.SameNativeSingleZone(priorNative,priorNative.Without(localZone),localOrigin,localGoals,localPaths)&&
    !DryCarryPlanner.SameNativeSingleZone(priorNative,distantRemoved,localOrigin,localGoals,[localForward with{Exact=1},localReverse])&&
    !DryCarryPlanner.SameNativeSingleZone(priorNative,distantRemoved,localOrigin,localGoals,[new PathResult([localOrigin,new(0,0,0),localGoal]),localReverse]),"Reject actual neighbor relink, local rebuild/unload, provisional or cross-zone route even on remote stamp change.");
var currentMoved=localOrigin+new Vector3(.07f,-.02014f,1);var goalXZ=new Vector2(localGoal.X,localGoal.Z);
Assert(Vector3.Distance(currentMoved,localOrigin)>1&&!DryCarryPlanner.RecertificationCutFresh(true,1,Vector3.Distance(currentMoved,localOrigin))&&
    DryCarryPlanner.ExactNativeSuffix(currentMoved,localGoal,[localGoal],0,int.MaxValue,goalXZ,goalXZ,true,_=>true,(_,_)=>true),"Measured >1 native motion is not a new origin tolerance; actual full accepted suffix and exact native stamp can continue.");
Assert(!DryCarryPlanner.ExactNativeSuffix(currentMoved,localGoal,[localGoal],0,1,goalXZ,goalXZ,true,_=>true,(_,_)=>true)&&
    !DryCarryPlanner.ExactNativeSuffix(currentMoved,localGoal,[localGoal],0,int.MaxValue,goalXZ,goalXZ,false,_=>true,(_,_)=>true)&&
    !DryCarryPlanner.ExactNativeSuffix(currentMoved,localGoal,[localGoal],0,int.MaxValue,goalXZ,goalXZ+Vector2.One,true,_=>true,(_,_)=>true)&&
    !DryCarryPlanner.ExactNativeSuffix(currentMoved,localGoal,[localGoal],0,int.MaxValue,goalXZ,goalXZ,true,_=>true,(_,_)=>false)&&
    !DryCarryPlanner.ExactNativeSuffix(currentMoved,localGoal,[localGoal],0,int.MaxValue,goalXZ,goalXZ,true,p=>p.Z!=localGoal.Z,(_,_)=>true),"Native suffix refuses provisional, no path, wrong goal, blocked collision/line or unsafe contact surface.");
var meshA=new object();var meshB=new object();var meshC=new object();var meshD=new object();
Assert(DryCarryPlanner.MayRecertifyGeneration(0,meshA,meshA,meshB,true)&&
    DryCarryPlanner.MayRecertifyGeneration(1,meshA,meshB,meshC,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(2,meshA,meshC,meshD,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(1,meshA,meshB,meshA,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(1,meshA,meshB,meshB,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(1,meshA,meshA,meshC,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(0,meshA,meshB,meshC,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(0,meshA,meshA,null,true)&&
    !DryCarryPlanner.MayRecertifyGeneration(0,meshA,meshA,meshB,false),
    "Only two distinct new immutable mesh snapshots may be re-certified without a movement retry.");
const string warehouseTown="native-test-town",warehouseSource="native-test-producer",warehouseTarget="native-test-nonshop-grid",warehouseProduct="native-product";
var warehouse=new WarehouseReceiptLedger(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct);
var carrierGrid=new Inventory(8,10);var depotGrid=new Inventory(8,10);
var product=new ItemInstance{Record=warehouseProduct,Type=FcsRecordType.Item,Quantity=1,Charges=1,MaxCharges=1,Width=2,Height=2,Section="main"};
var unrelatedCargo=new ItemInstance{Record="unrelated",Quantity=1,Width=1,Height=1,Section="main",X=6,Y=6};
carrierGrid.Items.Add(unrelatedCargo);
WarehouseReceiptLedger.Cut WarehouseCut(long tick,long version,int stock)=>WarehouseReceiptLedger.Observe(tick,version,stock,carrierGrid,depotGrid);
bool WarehouseProduced(WarehouseReceiptLedger l,WarehouseReceiptLedger.Cut c,bool proof)=>l.Produced(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct,who,c,true,proof);
bool WarehousePickup(WarehouseReceiptLedger l,WarehouseReceiptLedger.Cut b,WarehouseReceiptLedger.Cut a)=>l.Pickup(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct,who,b,a,product,WarehouseReceiptLedger.Of(product),true,true);
Assert(WarehouseProduced(warehouse,WarehouseCut(10,10,0),false)&&WarehouseProduced(warehouse,WarehouseCut(11,11,1),true),"Independent native production must precede custody.");
var beforeTake=WarehouseCut(12,12,1);carrierGrid.Items.Add(product);var afterTake=WarehouseCut(12,13,0);
Assert(WarehousePickup(warehouse,beforeTake,afterTake),"Exact physical pickup receipt required.");
var beforePut=WarehouseCut(20,14,0);carrierGrid.Items.Remove(product);depotGrid.Items.Add(product);
var afterPut=WarehouseCut(20,15,0);
Assert(warehouse.Put(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct,who,beforePut,afterPut,product,true,true,true)&&
    warehouse.Current==WarehouseReceiptLedger.Stage.Delivered&&
    !warehouse.Put(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct,who,beforePut,afterPut,product,true,true,true),
    "Warehouse ledger must prove single actual object transfer and no duplicate deposit.");
var wrongScope=new WarehouseReceiptLedger(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct);
Assert(!wrongScope.Produced(labWorld,warehouseTown,3,warehouseSource,warehouseTarget,warehouseProduct,who,beforeTake,true,true),"Foreign owner must fail.");
var noFresh=new WarehouseReceiptLedger(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct);
Assert(!WarehouseProduced(noFresh,beforeTake,true),"Existing output cannot imply a fresh native produce event.");
var clonePut=new WarehouseReceiptLedger(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct);
Assert(WarehouseProduced(clonePut,beforeTake with{Tick=10,Stock=0},false)&&WarehouseProduced(clonePut,beforeTake with{Tick=11},true)&&
    WarehousePickup(clonePut,beforeTake,afterTake)&&
    !clonePut.Put(labWorld,warehouseTown,9,warehouseSource,warehouseTarget,warehouseProduct,who,beforePut,
        afterPut with{Stored=[WarehouseReceiptLedger.Copy(new ItemInstance{Record=warehouseProduct,Type=FcsRecordType.Item,Quantity=1,Charges=1,MaxCharges=1,Width=2,Height=2,Section="main"})]},product,true,true,true),
    "A visually identical replacement object must not count as delivered.");
const string nativeWarehouseProduct="580-gamedata.base";
var nativeProduct=factory.Create(nativeWarehouseProduct,1)??throw new InvalidOperationException("Native building material record absent");
var producer=new Machine{Site="test-native-producer",Status=2,Data=target.Data,
    Output=new(new(nativeWarehouseProduct,20)){Count=1,Progress=.004f}};
var warehouseRegistry=new MachineRegistry();warehouseRegistry.Add(producer);
var lotBag=new Inventory(8,10);var lotStore=new Inventory(6,3);
var preparedLot=new PreparedWarehouseLot(producer,lotBag,lotStore,nativeWarehouseProduct);
var takeCut=new WarehouseCut(10,warehouseRegistry.Version,1,0,0);
Assert(!preparedLot.TakePrepared(warehouseRegistry,10,takeCut with{Version=takeCut.Version+1},nativeProduct).Committed&&
    producer.Output.Count==1&&lotBag.Items.Count==0&&lotStore.Items.Count==0&&warehouseRegistry.Version==takeCut.Version,
    "Stale native source stock cut must leave both inventories and output unchanged.");
var preparedTake=preparedLot.TakePrepared(warehouseRegistry,10,takeCut,nativeProduct);
Assert(preparedTake.Committed&&producer.Output.Count==0&&producer.Output.Progress==.004f&&
    lotBag.Items is [var exact]&&ReferenceEquals(exact,nativeProduct)&&lotStore.Items.Count==0,"Native output debit must create exactly one original physical token.");
var warehousePutCut=preparedTake.After with{Tick=20};
var obstruction=new ItemInstance{Record="unrelated-blocker",Width=1,Height=1,Quantity=1,Section="main"};
lotStore.Items.Add(obstruction);
Assert(!preparedLot.PutPrepared(warehouseRegistry,20,warehousePutCut,nativeProduct).Committed&&lotStore.Items.Contains(obstruction)&&
    lotBag.Items.Contains(nativeProduct)&&producer.Output.Count==0&&warehouseRegistry.Version==warehousePutCut.Version,
    "Refusal after a valid carry must preserve the native token and unrelated grid exactly.");
lotStore.Items.Remove(obstruction);
var fakeTwin=factory.Create(nativeWarehouseProduct,1)!;
Assert(!preparedLot.PutPrepared(warehouseRegistry,20,warehousePutCut,fakeTwin).Committed&&lotBag.Items.Contains(nativeProduct)&&
    lotStore.Items.Count==0&&warehouseRegistry.Version==warehousePutCut.Version,"Identical variant cannot replace exact reported native token.");
var preparedPut=preparedLot.PutPrepared(warehouseRegistry,20,warehousePutCut,nativeProduct);
Assert(preparedPut.Committed&&lotBag.Items.Count==0&&lotStore.Items is [var depositedProduct]&&ReferenceEquals(depositedProduct,nativeProduct)&&
    preparedPut.After==new WarehouseCut(20,warehousePutCut.Version+1,0,0,1)&&
    !preparedLot.PutPrepared(warehouseRegistry,20,preparedPut.After,nativeProduct).Committed,
    "Exact native fixed-cell move must retain object identity and refuse duplicate deposit.");
Assert(DryQaCarryHost.WarehouseOutputEligible(true,true,true,true,DryTwoLotLedger.Stage.ObservedOutput,2)&&
    !DryQaCarryHost.WarehouseOutputEligible(false,true,true,true,DryTwoLotLedger.Stage.ObservedOutput,2)&&
    !DryQaCarryHost.WarehouseOutputEligible(true,false,true,true,DryTwoLotLedger.Stage.ObservedOutput,2)&&
    !DryQaCarryHost.WarehouseOutputEligible(true,true,false,true,DryTwoLotLedger.Stage.ObservedOutput,2)&&
    !DryQaCarryHost.WarehouseOutputEligible(true,true,true,false,DryTwoLotLedger.Stage.ObservedOutput,2)&&
    !DryQaCarryHost.WarehouseOutputEligible(true,true,true,true,DryTwoLotLedger.Stage.AwaitWork,2)&&
    !DryQaCarryHost.WarehouseOutputEligible(true,true,true,true,DryTwoLotLedger.Stage.ObservedOutput,1),"Product route only after exact independent native output and explicit compiled phase.");
Assert(DryQaCarryHost.WarehousePassivePorterEligible(true,true,true,true)&&
    !DryQaCarryHost.WarehousePassivePorterEligible(false,true,true,true)&&
    !DryQaCarryHost.WarehousePassivePorterEligible(true,false,true,true)&&
    !DryQaCarryHost.WarehousePassivePorterEligible(true,true,false,true)&&
    DryQaCarryHost.WarehousePassivePorterEligible(false,false,false,false),"Only registered exact passive porter injury in explicit product route sibling does not block unrelated raw custody.");
var passiveMedic=new Meitou.Simulation.Bodies.MedicalState([]);
var passivePorter=new CharacterCold{Medical=passiveMedic,NpcClass=FundamentalType.Civilian,Faction=19};
Assert(DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,true,false,false,false),"Initial native medically able exact civilian can be admitted before registration.");
passiveMedic.KnockOut(30);
Assert(passiveMedic.Incapacitated&&DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,true,true,true,true)&&
    !DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,true,false,true,true)&&
    !DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,true,true,false,true),"Actual native knockout only preserves previously registered passive exact porter in explicit phase.");
Assert(!DryQaCarryHost.WarehousePorterAdmitted(null,19,true,true,true,true,true)&&
    !DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,false,true,true,true,true)&&
    !DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,false,true,true,true)&&
    !DryQaCarryHost.WarehousePorterAdmitted(passivePorter,20,true,true,true,true,true)&&
    !DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,true,true,true,false),"Missing/dead-registry, wrong role, foreign owner or changed exact actor cannot use passive injury exception.");
passiveMedic.Kill();
Assert(passiveMedic.Dead&&!DryQaCarryHost.WarehousePorterAdmitted(passivePorter,19,true,true,true,true,true),"Actual native medically dead porter must refuse, even with live registry and exact prior identity.");
// Exercise the actual native BodyOrders.Woke serial pass, not hand-authored player movement.
using(var wakeWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0)))
{
    var wakeCold=new CharacterCold{Medical=new Meitou.Simulation.Bodies.MedicalState([]),NpcClass=FundamentalType.Civilian,Faction=19,IsPlayer=false};
    var wakeId=wakeWorld.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=new(100,0,100)},wakeCold,wakeWorld.Tick);
    wakeWorld.Characters.Phase=TablePhase.Commit;
    var bodyOrders=new Meitou.Simulation.Combat.BodyOrders();wakeCold.BodyEvents=Meitou.Simulation.Combat.BodyEvents.Woke;bodyOrders.NoteEvent();bodyOrders.Pass(wakeWorld);
    Assert(wakeCold.OrderQueue is [{Row:TaskType.GetUp,Owner:Meitou.Simulation.Combat.BodyOrders,Interrupts:true}]&&wakeWorld.Machines.Version==0,"Actual native non-player wake serial pass posts body-owned GetUp order without stock mutation.");
    Assert(DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,true,true,true,true,true,true)&&
        !DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,true,true,false,true,true,true)&&
        !DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,true,true,true,true,true,false)&&
        !DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,true,true,true,true,false,true)&&
        !DryQaCarryHost.StrictProductPorterTask(wakeCold),"Only exact registered passive identity tolerates real native wake queue; initial, old mode, wrong actor and actual product action refuse.");
    Assert(!DryQaCarryHost.WarehousePorterAdmitted(wakeCold,20,true,true,true,true,true,true)&&
        !DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,false,true,true,true,true,true)&&
        !DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,true,false,true,true,true,true)&&
        !DryQaCarryHost.WarehousePorterAdmitted(null,19,true,true,true,true,true,true),"Passive ordinary task cannot hide foreign, replaced, dead-registry or missing identity.");
    wakeCold.Medical!.Kill();Assert(!DryQaCarryHost.WarehousePorterAdmitted(wakeCold,19,true,true,true,true,true,true),"Passive body queue cannot hide native death.");
    wakeWorld.Characters.Phase=TablePhase.Outside;
}
Assert(DryQaCarryHost.ProductWalkSample(11,10,new(1,0,0),Vector3.Zero)&&
    !DryQaCarryHost.ProductWalkSample(12,10,new(1,0,0),Vector3.Zero)&&
    !DryQaCarryHost.ProductWalkSample(11,10,new(13,0,0),Vector3.Zero),"Product owned walk continuity refuses missing native frames or impossible jump.");
Assert(DryQaCarryHost.ProductArrival(2,new(60,0,0),Vector3.Zero,new(60,0,0),true,true)&&
    !DryQaCarryHost.ProductArrival(1,new(60,0,0),Vector3.Zero,new(60,0,0),true,true)&&
    !DryQaCarryHost.ProductArrival(2,new(55,0,0),Vector3.Zero,new(60,0,0),true,true)&&
    !DryQaCarryHost.ProductArrival(2,new(60,0,0),Vector3.Zero,new(60,0,0),false,true)&&
    !DryQaCarryHost.ProductArrival(2,new(60,0,0),Vector3.Zero,new(60,0,0),true,false),"Product arrival needs actual movement, exact stopped proximity and native contact.");
var warehouseLeg=new PathResult([new(0,0,0),new(60,0,0)]);
Assert(DryQaCarryHost.ExactWarehouseRoute(warehouseLeg,new(0,0,0),new(60,0,0),_=>true)&&
    !DryCarryPlanner.ExactDryRoute(warehouseLeg,new(0,0,0),new(60,0,0),_=>true),"Separate authored short warehouse leg accepted without modifying old whole-route rule.");
Assert(!DryQaCarryHost.ExactWarehouseRoute(warehouseLeg with{Exact=1},new(0,0,0),new(60,0,0),_=>true)&&
    !DryQaCarryHost.ExactWarehouseRoute(warehouseLeg,new(0,0,0),new(60,0,0),p=>p.X!=8)&&
    !DryQaCarryHost.ExactWarehouseRoute(warehouseLeg,new(0,0,0),new(65,0,0),_=>true)&&
    !DryQaCarryHost.ExactWarehouseRoute(new PathResult([new(0,0,0),new(300,0,0)]),new(0,0,0),new(300,0,0),_=>true),"Provisional, interpolated unsafe surface, endpoint drift and overlong product route rejected.");
using(var routeHost=new DryQaCarryHost(DryQaCarryHost.Mode.ActiveTwo,physicalStageApproved:true,warehouseStage:true,warehouseRouteStage:true))
using(var routeWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[routeHost]))
{
    routeWorld.TellReady(false);routeWorld.RunTick(publish:false,views:false);
    Assert(!routeHost.WarehouseRoutePending&&routeHost.PlannerPulses==0&&routeWorld.Machines.Version==0,"Unbound native route phase cannot issue a request or alter stock.");
}
if(DryQaCarryHost.WarehouseRouteCompiled)
{
    // Same native chooser Act/Start/Holds lifecycle as the raw probe, but product goal/wait only; no movement or item placement.
    var productProbe=new ProductGoalLifecycleProbe();var productExtensions=new SimulationExtensions();
    productExtensions.GoalTypes[DryQaCarryHost.WarehouseProductGoal]=new(claimOwner,"QA product goal");
    productExtensions.TaskOwners[DryQaCarryHost.WarehouseProductGoal]=claimOwner;
    productExtensions.TaskOwners[DryQaCarryHost.WarehouseProductWait]=claimOwner;
    bool custodyCompiled=DryQaCarryHost.WarehouseCustodyCompiled;
    if(custodyCompiled)productExtensions.TaskOwners[DryQaCarryHost.WarehouseProductWalk]=claimOwner;
    SimulationExtensions.Made(productProbe,new(claimOwner,"qa-product-goal-lifetime-test",SystemAnchor.End,_=>productProbe));
    var productAi=new AiSystem(PopulationData.Create(database,[])){Extensions=productExtensions};
    using var productWorld=new World(new WorldSettings(),flat,[new MovementSystem(paths),productAi,productProbe]);
    var productMind=new AiMind{Squad=new Squad{Id=15,TemplateId="offline-product-test"}};
    var productNpc=new CharacterCold{Ai=productMind,IsPlayer=false};var productPos=new Vector3(100,0,100);
    var porterId=productWorld.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=productPos},productNpc,productWorld.Tick);
    var productDuty=productAi.Duties??throw new InvalidOperationException("Native product chooser missing");
    var productGoal=new AiGoal(new AiTask("qa-product-chooser-sandbox","QA selected product goal",DryQaCarryHost.WarehouseProductGoal,default,default,default),0,24,1);
    productWorld.Characters.Phase=TablePhase.Commit;
    Assert(!ModGoals.Holds(productWorld,porterId.Slot,DryQaCarryHost.WarehouseProductGoal),"Product is not held before native Act/Start");
    productDuty.PrepareStartMailbox(1);productAi.DryQaTestUseChosenGoal(productWorld,porterId.Slot,productMind,productGoal,new Blackboard([]));productDuty.Step(productWorld,1);
    Assert(productProbe.Starts==1&&ModGoals.Holds(productWorld,porterId.Slot,DryQaCarryHost.WarehouseProductGoal)&&
        productNpc.Running is {Row:DryQaCarryHost.WarehouseProductWait,Source:TaskSource.Goal,Task:CharacterTask.Idle}&&productWorld.Machines.Version==0&&productWorld.Characters.Next[porterId.Slot].Position==productPos,
        "Native product goal Wait is a real owned hold and no movement/stock mutation");
    if(custodyCompiled)
    {
        Assert(DryQaCarryHost.StartProductWalk(productWorld,porterId.Slot,productPos+new Vector3(40,0,0))==StartResult.Started&&
            productNpc.Running is {Row:DryQaCarryHost.WarehouseProductWalk,Source:TaskSource.Goal}&&TaskStart.OnAiWalk(productWorld.Characters,porterId.Slot)&&
            ModGoals.Holds(productWorld,porterId.Slot,DryQaCarryHost.WarehouseProductGoal)&&productWorld.Machines.Version==0,"Native held product goal issues only its owned walk, with no stock mutation.");
    }
    else Assert(DryQaCarryHost.StartProductWalk(productWorld,porterId.Slot,productPos+new Vector3(40,0,0))==StartResult.NotEligible,"Prospective-only engine cannot start product walk.");
    productDuty.Leave(productMind);productDuty.Step(productWorld,1);
    Assert(productProbe.Ends==1&&!ModGoals.Holds(productWorld,porterId.Slot,DryQaCarryHost.WarehouseProductGoal),"Native product claim correctly leaves");
    Assert(DryQaCarryHost.StartProductWalk(productWorld,porterId.Slot,productPos+new Vector3(40,0,0))==StartResult.NotEligible,"No owned product movement after native goal loss.");
    productWorld.Characters.Phase=TablePhase.Outside;
}
var shortRemaining=DryCarryPlanner.AuditRoute(new PathResult([new(0,0,0),new(60,0,0)]),new(0,0,0),new(60,0,0),_=>true);
Assert(shortRemaining.WholeLengthBelow100&&shortRemaining.RemainingLengthCouldQualify&&shortRemaining.Length==60&&
    !DryCarryPlanner.ExactDryRoute(new PathResult([new(0,0,0),new(60,0,0)]),new(0,0,0),new(60,0,0),_=>true),
    "Diagnostic only: a short complete remainder is distinguished but does not weaken existing route gate.");
var unsafeRemaining=DryCarryPlanner.AuditRoute(new PathResult([new(0,0,0),new(60,0,0)]),new(0,0,0),new(60,0,0),p=>p.X!=8);
Assert(!unsafeRemaining.RemainingLengthCouldQualify&&unsafeRemaining.SurfaceReject=="segment:1:1",
    "Route detail must identify the first unsafe interpolated point.");
using(var genericWorld=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0)))
{
    var mineActor=new CharacterId(11,0);var portActor=new CharacterId(12,0);
    const string inputRecord="1515-gamedata.base";
    var source2=new Machine{Site="townwork:generic-source",Status=2,Data=source.Data,Output=new(new(inputRecord,10))};
    var target2=new Machine{Site="townwork:generic-target",Status=2,Data=target.Data,
        Inputs=[new(new(inputRecord,10,2))],Output=new(new("580-gamedata.base",10))};
    genericWorld.Machines.Add(source2);genericWorld.Machines.Add(target2);
    var scope=new NativeLotScope(genericWorld,"generic-town",9,source2.Site,target2.Site,mineActor,"native-miner-role",portActor,"native-porter-role");
    var bag2=new Inventory(8,10);
    genericWorld.Characters.Phase=TablePhase.Commit;
    Assert(PreparedNativeConsumerLot.Prepare(scope with{Porter=mineActor},source2,target2,bag2,true) is null&&
        PreparedNativeConsumerLot.Prepare(scope,source2,target2,bag2,false) is null,"Separate exact authorized roles and owner certificate required.");
    target2.Inputs[0].Level=.5f;
    Assert(PreparedNativeConsumerLot.Prepare(scope,source2,target2,bag2,true) is null,"Fractional native level cannot pass dry lot.");
    target2.Inputs[0].Level=0;
    var candidate=PreparedNativeConsumerLot.Prepare(scope,source2,target2,bag2,true)??throw new InvalidOperationException("Native generic dry lot shape rejected");
    Assert(candidate.Record==inputRecord&&candidate.ObserveProduced(scope,mineActor,false),"Virgin edge must derive record from same native recipe.");
    genericWorld.Characters.Phase=TablePhase.Outside;genericWorld.RunTick(publish:false,views:false);genericWorld.Characters.Phase=TablePhase.Commit;
    source2.Output.Count=1;
    Assert(candidate.ObserveProduced(scope,mineActor,true),"Adjacent native production certificate required.");
    var expected=new NativeLotCut(genericWorld.Tick,genericWorld.Machines.Version,1,0,0,0);
    var receipt=candidate.Take(scope,portActor,expected,factory,true);
    Assert(receipt.Committed&&receipt.Unit is {} exactProduct&&ReferenceEquals(bag2.Items.Single(),exactProduct)&&source2.Output.Count==0&&
        target2.Inputs[0].Count==0,"Exact distinct porter takes one actual native canonical token, not assignment to miner.");
    genericWorld.Characters.Phase=TablePhase.Outside;genericWorld.RunTick(publish:false,views:false);genericWorld.Characters.Phase=TablePhase.Commit;
    var targetCut=receipt.After with{Tick=genericWorld.Tick};
    var placedNative=candidate.Put(scope,portActor,targetCut,receipt.Unit!,true,true);
    Assert(placedNative.Committed&&source2.Output.Count==0&&bag2.Items.Count==0&&target2.Inputs[0].Count==1&&target2.Inputs[0].Level==0&&
        !candidate.Put(scope,portActor,placedNative.After,receipt.Unit!,true,true).Committed,
        "One exact native whole ingredient conserved, duplicate native lot forbidden.");
    genericWorld.Characters.Phase=TablePhase.Outside;
}
Console.WriteLine($"PASS {n} native-source checks, including positive synthetic native Wait→held→Walk and terminal next-tick barrier. No loaded-map outing or game launch.");

sealed class GoalLifecycleProbe : ITickSystem,IChooserOwner,IModGoal
{
    internal int Starts,Ends;
    public void Register(ChooserRegistry chooser)=>chooser.Goal(DryCarryGoal,this);
    public float Desire(in ModGoalAsk ask)=>1;
    public bool Start(World w,in ModGoalStart ask){Starts++;return DryQaCarryHost.StartOwnedWait(w,ask.Slot);}
    public void End(World w,int slot,CharacterId id,TaskType type,ModGoalEnd why)=>Ends++;
}
sealed class ProductGoalLifecycleProbe : ITickSystem,IChooserOwner,IModGoal
{
    internal int Starts,Ends;
    public void Register(ChooserRegistry chooser)=>chooser.Goal(DryQaCarryHost.WarehouseProductGoal,this);
    public float Desire(in ModGoalAsk ask)=>1;
    public bool Start(World w,in ModGoalStart ask){Starts++;return DryQaCarryHost.StartProductWait(w,ask.Slot);}
    public void End(World w,int slot,CharacterId id,TaskType type,ModGoalEnd why)=>Ends++;
}