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
}
Console.WriteLine($"PASS {n} native-source checks: unit settlement, World refusal, exact route gate, native refinery rate, and real Commit/chooser registration/disabled cuts. No game/goal execution.");