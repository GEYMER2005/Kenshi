#if MEITOU_DRY_QA
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;

namespace Meitou.Simulation;

// This guarded source file contains no registration/export or ready-to-load package.
// Source tests exercise actual World dispatch and unclaimed-goal refusals, not a loaded map goal win.
internal sealed class DryQaCarryHost : ITickSystem,IChooserOwner,IModGoal,IWorldReady,IDisposable
{
    internal const TaskType WaitRow=(TaskType)37203;
    internal const string GoalOwner="leb-private-dry-carry-052-qa";
    internal enum Mode { Disabled, Active }
    private sealed record Offer(CharacterId Actor,long Published);
    private Offer? _offer;
    private World? _world;
    private readonly Mode _mode;
    private readonly bool _physicalStageApproved;
    private readonly ProductionSystem.DryCarryPlanner _planner=new();
    private bool _ready,_ended,_disposed;
    internal int CommitVisits { get; private set; }
    internal int PlannerPulses { get; private set; }
    internal int StartCalls { get; private set; }
    internal int EndCalls { get; private set; }
    internal ProductionSystem.DryCarryReport? Last { get; private set; }

    // Only private offline tests and a future reviewed host within the overlay assembly can create it.
    // The test authorization bit is not exported to code mods or to vanilla console commands.
    internal DryQaCarryHost(Mode mode=Mode.Disabled,bool physicalStageApproved=false)
    { _mode=mode; _physicalStageApproved=physicalStageApproved; }

    internal bool WantsRegistration=>_mode==Mode.Active&&_physicalStageApproved;
    public void Register(ChooserRegistry chooser)
    {
        if(WantsRegistration)chooser.Goal(ProductionSystem.DryCarryGoal,this);
    }

    public void Ready(World world,bool fromSave)
    {
        if(_disposed||_world is not null){_ended=true;return;}
        _world=world;
        _ready=WantsRegistration&&!fromSave&&string.IsNullOrEmpty(world.Start.SaveFolder)&&
            world.Settings.Server is null&&world.Players.Seats.Count==1&&OwnedClaim(world);
    }

    private bool OwnedClaim(World w)=>SimulationExtensions.FactoryOf(this)?.Owner==GoalOwner&&
        w.SystemOf<AiSystem>()?.Extensions is {} extensions&&
        extensions.GoalTypes.TryGetValue(ProductionSystem.DryCarryGoal,out var goal)&&goal.Owner==GoalOwner&&
        extensions.TaskOwners.GetValueOrDefault(ProductionSystem.DryCarryWalk)==GoalOwner&&
        extensions.TaskOwners.GetValueOrDefault(WaitRow)==GoalOwner;

    internal void OnDryQaCommit(World world)
    {
        if(_mode==Mode.Disabled||_disposed)return;
        CommitVisits++;
        if(!_ready||_ended||!ReferenceEquals(_world,world)||world.Characters.Phase!=TablePhase.Commit||
            world.SystemOf<ProductionSystem>() is not {} production||!OwnedClaim(world))return;
        PlannerPulses++;
        var result=_planner.Pulse(world,production);
        Last=result;
        if(result.Step is ProductionSystem.DryCarryStep.Delivered or ProductionSystem.DryCarryStep.Blocked or
           ProductionSystem.DryCarryStep.CustodyUncertain)
        {
            var previous=Interlocked.Exchange(ref _offer,null);
            _ended=true;
            if(previous is {} old&&world.Characters.TryResolveNext(old.Actor,out int s)&&
               ModGoals.Holds(world,s,ProductionSystem.DryCarryGoal))
                ModGoals.Done(world,s,ProductionSystem.DryCarryGoal);
            return;
        }
        var actor=_planner.OfferedActor;
        Volatile.Write(ref _offer,actor.IsNone?null:new(actor,world.Tick));
    }

    public float Desire(in ModGoalAsk ask) =>
        _mode==Mode.Active&&Volatile.Read(ref _offer) is {} token&&ask.Type==ProductionSystem.DryCarryGoal&&
        ask.Id==token.Actor&&ask.Role==AiRole.Leader&&!ask.PlayerSide&&!ask.IsAnimal&&!ask.InCombat&&
        ask.Carrying.IsNone&&ask.Tick>=token.Published&&ask.Tick-token.Published<=1?1f:0f;

    public bool Start(World world,in ModGoalStart ask)
    {
        StartCalls++;
        if(!_ready||_ended||!ReferenceEquals(world,_world)||!OwnedClaim(world)||
            ask.Type!=ProductionSystem.DryCarryGoal||
            Volatile.Read(ref _offer) is not {} offer||ask.Id!=offer.Actor||
            !_planner.CanStartGoal(world,ask.Id,ask.Slot)||
            world.Characters.Cold(ask.Slot) is not {} c||!TaskStart.Eligible(world,c,WaitRow)||
            world.Characters.Next[ask.Slot].Task!=(byte)CharacterTask.Idle)
            return false;
        // Advertise a native act-out, do not set Duty by hand. Only the engine records the successful hold.
        // This wait row owns no inventory or movement, and yields to existing orders normally.
        return TaskStart.Start(world,ask.Slot,new TaskRequest(CharacterTask.Idle,WaitRow,TaskSource.Goal))==StartResult.Started;
    }

    public void End(World world,int slot,CharacterId id,TaskType type,ModGoalEnd why)
    {
        if(type!=ProductionSystem.DryCarryGoal||!ReferenceEquals(world,_world)||
           Volatile.Read(ref _offer) is not {} own||own.Actor!=id)return;
        EndCalls++;Interlocked.Exchange(ref _offer,null);_ended=true;
        Last=_planner.Cancel("owned-goal-ended:"+why);
        // Never stop somebody else's task, drop a native item, refund, retry, or remount.
    }

    public void Dispose()
    {
        if(_disposed)return;
        _disposed=true;Interlocked.Exchange(ref _offer,null);
        _planner.Dispose();
    }
}

public sealed partial class World
{
    private void ApplyDryQaOptionalCommit() => SystemOf<DryQaCarryHost>()?.OnDryQaCommit(this);
    private void DisposeDryQaOptionalHost() => SystemOf<DryQaCarryHost>()?.Dispose();
}
#endif
