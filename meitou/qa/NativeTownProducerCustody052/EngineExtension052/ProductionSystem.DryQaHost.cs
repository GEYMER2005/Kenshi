#if MEITOU_DRY_QA
using System.Text.Json;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Population;
using Meitou.Simulation.Saving;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace Meitou.Simulation;

// This guarded source file contains no registration/export or ready-to-load package.
// Source tests exercise actual World dispatch and unclaimed-goal refusals, not a loaded map goal win.
internal sealed partial class DryQaCarryHost : ITickSystem,IChooserOwner,IModGoal,IWorldReady,IDisposable
{
    internal const TaskType WaitRow=(TaskType)37203;
    internal const string GoalOwner="leb-private-dry-carry-052-qa";
    internal enum Mode { Disabled, Active, Diagnose, ActiveTwo, ControlTwo }
    private sealed record Offer(CharacterId Actor,long Published,float Desire);
    private Offer? _offer;
    private World? _world;
    private readonly Mode _mode;
    private readonly bool _physicalStageApproved;
    private ProductionSystem.DryCarryPlanner _planner=new();
    private ProductionSystem.DryTwoLotLedger? _two;
    private ItemInstance? _twoToken;
    private long _accumulated=-1,_refineryLastTick=-1;
    private int _twoWalkLot;
    private readonly int _controlTwoHorizon;
    private CharacterId _controlTwoActor=CharacterId.None;
    private long _controlTwoEmpty=-1;
    private bool _controlTwoMined,_workNoted,_twoTerminal;
    private (int Count,float Level,int Output) _refineryLast=(2,0,0);
    private bool Two=>_mode==Mode.ActiveTwo;
    private bool Active=>_mode is Mode.Active or Mode.ActiveTwo;
    private readonly bool _warehouseStage,_warehouseIndependentRaw;
    private bool _ready,_ended,_disposed,_fault,_controlArmed,_controlClosed;
    private readonly DryQaControlWindow _controlWindow=new();
    private readonly DryQaDiagnosticWindow _diagnostic=new();
    private readonly Action<string>? _log;
    private string? _lastState;
    private readonly DryQaChooserTrace _chooserTrace=new();
    private int _chooserNotes;
    private string ModeName=>_mode switch {Mode.Active=>"active", Mode.Diagnose=>"diagnose",Mode.ActiveTwo=>"active-two",Mode.ControlTwo=>"control-two", _=>"control"};
    private DryQaReceiptBarrier _receiptBarrier = new();
    internal ProductionSystem.DryUnitReceipt? TerminalReceipt => _receiptBarrier.Receipt;
    internal int CommitVisits { get; private set; }
    internal int PlannerPulses { get; private set; }
    internal int TwoQuarryVisits { get; private set; }
    internal int StartCalls { get; private set; }
    internal int EndCalls { get; private set; }
    internal ProductionSystem.DryCarryReport? Last { get; private set; }

    // Only private offline tests and a future reviewed host within the overlay assembly can create it.
    // The test authorization bit is not exported to code mods or to vanilla console commands.
    internal DryQaCarryHost(Mode mode=Mode.Disabled,bool physicalStageApproved=false,Action<string>? log=null,int controlTwoHorizon=0,bool warehouseStage=false,bool warehouseRouteStage=false,bool warehouseIndependentRaw=false,bool warehouseCustodyStage=false)
    { _mode=mode; _physicalStageApproved=physicalStageApproved; _log=log; _controlTwoHorizon=controlTwoHorizon; _warehouseStage=warehouseStage; _warehouseRouteStage=warehouseRouteStage; _warehouseIndependentRaw=warehouseIndependentRaw; _warehouseCustodyStage=warehouseCustodyStage; if(Two)_planner=new(twoProof:true); }

    internal bool WantsRegistration=>Active&&_physicalStageApproved;
    public void Register(ChooserRegistry chooser)
    {
        if(WantsRegistration){chooser.Goal(ProductionSystem.DryCarryGoal,this);RegisterWarehouseRoute(chooser);}
    }

    public void Ready(World world,bool fromSave)
    {
        if(_disposed||_world is not null){_ended=true;return;}
        _world=world;
        _ready=WantsRegistration&&!fromSave&&string.IsNullOrEmpty(world.Start.SaveFolder)&&
            world.Settings.Server is null&&world.Players.Seats.Count==1&&OwnedClaim(world);
        if(!fromSave&&string.IsNullOrEmpty(world.Start.SaveFolder)&&world.Settings.Server is null&&world.Players.Seats.Count==1&&
           _physicalStageApproved&&(!Active||_ready))
        {
            _controlArmed=_mode==Mode.Disabled;
            if(Two||_mode==Mode.ControlTwo)NoteTwo("ARMED",new{world.Tick,mode=ModeName,town=ProductionSystem.DryQaTown,owner=ProductionSystem.DryQaOwner,
                source=ProductionSystem.DryQaDonor,target=ProductionSystem.DryQaTarget,raw=ProductionSystem.DryQaRaw,product="580-gamedata.base",rate=2});
            else Note("ARMED",new{world.Tick,mode=ModeName,town=ProductionSystem.DryQaTown,owner=ProductionSystem.DryQaOwner,
                donor=ProductionSystem.DryQaDonor,target=ProductionSystem.DryQaTarget});
        }
    }

    internal static bool WarehouseRole(World w,CharacterId actor,CharacterCold c,bool porter)=>c.Jobs.Count==0&&WarehouseIdentityRole(w,actor,c,porter);
    internal static bool WarehouseIdentityRole(World w,CharacterId actor,CharacterCold c,bool porter)
    {
        string name=porter?"18205505-LEBWarehousePorter052QA.mod":ProductionSystem.DryQaWorker;
        string teamId=porter?"18205506-LEBWarehousePorter052QA.mod":ProductionSystem.DryQaSquad;
        string package=porter?"18205507-LEBWarehousePorter052QA.mod":"18205512-LEBWarehousePorter052QA.mod";
        string home=porter?"44.11:18205508-LEBWarehousePorter052QA-INGAME":"44.11:18205513-LEBWarehousePorter052QA-INGAME";
        return c.RecordId==name&&w.Squads.Find(c.SquadId) is {} team&&team.TemplateId==teamId&&
            team.Leader==actor&&team.Members.Count==1&&team.Members.Contains(actor)&&w.Squads.All.Sum(q=>q.Members.Count(m=>m==actor))==1&&
            team.Shop is null&&team.Ai?.Contract is null&&team.Ai?.Current?.Id==package&&team.HomeBuilding?.Key==home&&
            AiSystem.RoleOf(w,team,actor,c)==AiRole.Leader;
    }
#if MEITOU_DRY_PASSIVE_PORTER_QA
    internal const bool PassivePorterDutyCompiled=true;
#else
    internal const bool PassivePorterDutyCompiled=false;
#endif
    // Only the explicit route sibling may treat an injured registered porter as a passive identity.
    // All identity, owner, roster, medical death and grid checks remain in AdmitWarehouse.
    // LiveProductCut retains the independent full operational/medical gates before any route claim.
    internal static bool WarehousePassivePorterEligible(bool registered,bool routeSibling,bool exactActor,bool incapacitated)=>
        !incapacitated||(registered&&routeSibling&&exactActor);
    internal static bool WarehousePorterAdmitted(CharacterCold? pc,int owner,bool alive,bool nativeRole,bool registered,bool explicitIndependentRaw,bool exactBoundActor,bool passiveDuties=false)
    {
        if(!alive||!nativeRole||pc is not {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,Medical:{Dead:false} medical}||
           pc.NpcClass.ToString()!="Civilian"||pc.Faction!=owner)return false;
        // Identity-only after actual virgin grid registration. Independent raw mining/processing gives this actor no work/cargo authority.
        if(passiveDuties&&registered&&explicitIndependentRaw&&exactBoundActor)return true;
        return pc.Jobs.Count==0&&pc.OrderQueue.Count==0&&!pc.Guarding&&pc.Carrying.IsNone&&pc.CarriedBy.IsNone&&
            WarehousePassivePorterEligible(registered,explicitIndependentRaw,exactBoundActor,medical.Incapacitated);
    }
    internal static bool StrictProductPorterTask(CharacterCold? c)=>c is {Medical:{Dead:false,Incapacitated:false},InCombat:false,Fleeing:false,Jobs.Count:0}&&
        c.OrderQueue.Count==0&&!c.Guarding&&!c.Operating&&c.HaulSite is null&&c.HaulFetch is null&&c.Carrying.IsNone&&c.CarriedBy.IsNone;
    private string? _warehouseScopeState;
    private int _warehouseScopeNotes;
    private void WarehouseScopeTelemetry(World w,string reason)
    {
        // Include only the independently reserved actor's bounded queue provenance in transition identity.
        string signature=reason;
        if(!_warehousePorter.IsNone&&w.Characters.TryResolveNext(_warehousePorter,out int porterSlot)&&w.Characters.Cold(porterSlot) is {} resident)
            signature+=":"+resident.Jobs.Count+":"+resident.OrderQueue.Count+":"+string.Join(",",resident.OrderQueue.Take(4).Select(o=>o.Row+"/"+o.Owner.GetType().Name+"/"+o.Started));
        if(_warehouseScopeState==signature)return;
        _warehouseScopeState=signature;if(_warehouseScopeNotes>=64&&reason!="scope-refused")return;_warehouseScopeNotes++;
        try
        {
            var teams=w.Squads.All.Where(s=>(s.TemplateId=="18205506-LEBWarehousePorter052QA.mod"||s.TemplateId==ProductionSystem.DryQaSquad)).Take(4).ToArray();
            var rows=teams.Select(t=>new {t.TemplateId,t.Faction,t.Town,home=t.HomeBuilding?.Key,package=t.Ai?.Current?.Id,leader=t.Leader.ToString(),members=t.Members.Take(2).Select(a=>
            {
                if(!w.Characters.TryResolveNext(a,out int slot))return (object)new {actor=a.ToString(),resolved=false,alive=w.Characters.IsAlive(a)};
                var c=w.Characters.Cold(slot);
                if(c is null)return (object)new {actor=a.ToString(),resolved=true,cold=false};
                return (object)new {actor=a.ToString(),resolved=true,alive=w.Characters.IsAlive(a),c.RecordId,c.Faction,c.IsPlayer,c.Age,c.SlaveOwner,c.SlaveState,c.IsImprisoned,dead=c.Medical?.Dead,incapacitated=c.Medical?.Incapacitated,c.InCombat,c.Fleeing,orders=c.OrderQueue.Count,orderRows=c.OrderQueue.Take(4).Select(o=>new{row=o.Row.ToString(),owner=o.Owner.GetType().FullName,o.Started,o.Interrupts,site=o.Site,target=o.Target.ToString()}).ToArray(),jobs=c.Jobs.Count,nativeDuty=c.Ai?.Duty?.Task.Type.ToString(),runningSource=c.Running?.Source.ToString(),runningRow=c.Running?.Row.ToString(),c.Guarding,carrying=!c.Carrying.IsNone,carried=!c.CarriedBy.IsNone,role=WarehouseIdentityRole(w,a,c,t.TemplateId=="18205506-LEBWarehousePorter052QA.mod"),strictProductTask=StrictProductPorterTask(c)};
            }).ToArray()}).ToArray();
            _log?.Invoke("WAREHOUSE_SCOPE052 STATE "+JsonSerializer.Serialize(new{w.Tick,reason,registered=_warehousePassed,expectedMiner=_warehouseMiner.ToString(),expectedPorter=_warehousePorter.ToString(),teams=rows}));
        }
        catch(Exception ex) when(ex is not OutOfMemoryException){}
    }
    private long _warehouseAbsent=-1,_warehouseLast=-1,_warehouseRegistered=-1;
    private Machine? _warehouseMachine;
    private CharacterId _warehouseMiner=CharacterId.None,_warehousePorter=CharacterId.None;
    private bool _warehousePassed;
    internal bool AdmitWarehouse(World w)
    {
        if(!_warehouseStage)return true;
        if(_ended||_disposed||!ReferenceEquals(w,_world)||w.Characters.Phase!=TablePhase.Commit)return false;
        bool Refuse(string why){FinishTwo(w,"warehouse-"+why);return false;}
        if(!ProductionSystem.DryQaWarehouseFixture||!_physicalStageApproved||_mode is not(Mode.ActiveTwo or Mode.ControlTwo)||
           w.Start.FromSave||!string.IsNullOrEmpty(w.Start.SaveFolder)||w.Settings.Server is not null||w.Players.Seats.Count!=1)return Refuse("scope-refused");
        if(!ProductionSystem.DryCarryPlanner.Scope(w,out var cohort,out _,out _,out var source,out var refinery)||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ProductionSystem>() is not {} production||
           p.Sites.Where(t=>t.InstanceId==ProductionSystem.DryQaTown&&t.Town.Id==ProductionSystem.DryQaTownRecord).Take(2).ToArray() is not [var town]||
           p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=ProductionSystem.DryQaOwner||
           town.Buildings.Where(x=>x.Key==ProductionSystem.DryQaDepot&&x.BuildingId=="2940-gamedata.base").Take(2).ToArray() is not [var store]||
           store.CanHouse||store.HasInterior||store.IsShop||w.Fixtures.IsDestroyed(store)||p.LevelOwnerOf(store,owner)!=owner||
           w.Squads.All.Where(s=>s.Town==town.Index&&s.Faction==owner&&s.TemplateId=="18205506-LEBWarehousePorter052QA.mod").Take(2).ToArray() is not [var team]||
           team.Members.Take(2).ToArray() is not [var porter]||porter==cohort.Who||!w.Characters.TryResolveNext(porter,out int ps)||
           w.Characters.Cold(ps) is not {} pc||
           !WarehousePorterAdmitted(pc,owner,w.Characters.IsAlive(porter),WarehouseIdentityRole(w,porter,pc,true),_warehousePassed,_warehouseIndependentRaw&&WarehouseRouteCompiled,porter==_warehousePorter,PassivePorterDutyCompiled)||
           !WarehouseRole(w,cohort.Who,cohort.Cold,false))
        {
            WarehouseScopeTelemetry(w,"scope-refused");
            _warehouseAbsent=-1;_warehouseLast=-1;
            return _warehousePassed||w.Tick>1800?Refuse("exact-two-role-scope-unavailable"):false;
        }
        WarehouseScopeTelemetry(w,pc.Medical?.Incapacitated==true?"passive-exact-porter-incapacitated":!StrictProductPorterTask(pc)?"passive-exact-porter-temporary-native-duty":"exact-porter-available-by-basic-task-gates");
        var z=WorldLayout.ZoneOf(store.Position.X,store.Position.Z);
        if(w.ActiveZones?.Contains(z)!=true||w.LoadedZones?.Contains(z)!=true||w.RequestedZones?.Contains(z)!=true||w.Walkability.AwaitsMesh(store.Position.X,store.Position.Z))
        { _warehouseAbsent=-1;_warehouseLast=-1;return _warehousePassed||w.Tick>1800?Refuse("unloaded"):false; }
        if(w.Fixtures.All.Any(x=>x.Id==store.Key||x.Building==store.Key||x.RecordId==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4))return Refuse("alternate-fixture");
        var machine=ProductionSystem.TownWorkOf(w,store);
        var aliases=w.Machines.All.Where(x=>x.Site=="townwork:"+store.Key||x.Data.Id==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4).Take(2).ToArray();
        if(!_warehousePassed&&(source.Output?.Count!=0||refinery.Output?.Count!=0||refinery.Inputs is not [{Count:0,Level:0,StrayCount:0}]||refinery.Output.Progress!=0))return Refuse("not-virgin-production");
        if(_warehouseRegistered<0)
        {
            if(machine is not null||aliases.Length!=0)return Refuse("preexisting-machine");
            if(_warehouseLast+1!=w.Tick||_warehouseAbsent<0||_warehouseMiner!=cohort.Who||_warehousePorter!=porter){_warehouseAbsent=w.Tick;_warehouseMiner=cohort.Who;_warehousePorter=porter;NoteTwo("WAREHOUSE_ABSENCE",new{w.Tick,miner=cohort.Who.ToString(),porter=porter.ToString(),site=store.Key,aliases=0});}
            _warehouseLast=w.Tick;
            if(w.Tick-_warehouseAbsent<30)return false;
            _warehouseRegistered=w.Tick;_warehouseMachine=production.TownWork(w,store,owner);
            if(_warehouseMachine is null||!ReferenceEquals(ProductionSystem.TownWorkOf(w,store),_warehouseMachine)||
                w.Fixtures.All.Any(x=>x.Id==store.Key||x.Building==store.Key||x.RecordId==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4))return Refuse("registration-alias-or-null");
            NoteTwo("WAREHOUSE_REGISTER",new{w.Tick,site=store.Key,owner=ProductionSystem.DryQaOwner,miner=cohort.Who.ToString(),porter=porter.ToString(),kind="native-empty-registration-only"});
            return false;
        }
        if(cohort.Who!=_warehouseMiner||porter!=_warehousePorter||machine is not {Storage:{Width:6,Height:3,Items.Count:0} grid,Inputs:[],Output:null,Operators:0}||
           !ReferenceEquals(machine,_warehouseMachine)||aliases.Length!=1||!ReferenceEquals(aliases[0],machine)||
           production.OwnTownMachineOf(w,store.Key,owner)!=machine.Site||production.OwnTownMachineOf(w,store.Key,owner+1)!=null||
           !machine.Data.Accepts(refinery.Output!.Recipe.Item,FcsRecordType.Item)||MachineSave.StorageItems(grid).Any())return Refuse("native-grid-or-role-changed");
        if(w.Tick-_warehouseRegistered<15)return false;
        if(!_warehousePassed){_warehousePassed=true;NoteTwo("WAREHOUSE_GRID",new{w.Tick,site=store.Key,owner=ProductionSystem.DryQaOwner,miner=cohort.Who.ToString(),porter=porter.ToString(),units=0,serializedUnits=0,width=grid.Width,height=grid.Height,product=refinery.Output.Recipe.Item});}
        return true;
    }

    private bool OwnedClaim(World w)=>SimulationExtensions.FactoryOf(this)?.Owner==GoalOwner&&
        w.SystemOf<AiSystem>()?.Extensions is {} extensions&&
        extensions.GoalTypes.TryGetValue(ProductionSystem.DryCarryGoal,out var goal)&&goal.Owner==GoalOwner&&
        extensions.TaskOwners.GetValueOrDefault(ProductionSystem.DryCarryWalk)==GoalOwner&&
        extensions.TaskOwners.GetValueOrDefault(WaitRow)==GoalOwner&&WarehouseRouteClaims(extensions);

    internal void OnDryQaCommit(World world)
    {
        if(!Active||_disposed)return;
        CommitVisits++;
        if(!_ready||_ended||!ReferenceEquals(_world,world)||world.Characters.Phase!=TablePhase.Commit||
            world.SystemOf<ProductionSystem>() is not {} production||!OwnedClaim(world))return;
        if(Two)
        {
            if(world.Tick>36000){FinishTwo(world,"two-lot-time-bound");return;}
            if(_accumulated>=0){ObserveRefinery(world,production);return;}
            TwoQuarryVisits++;
            if(!ObserveQuarryForTwo(world))return;
        }
        PlannerPulses++;
        ProductionSystem.DryCarryReport result;
        try { result=_planner.Pulse(world,production); }
        catch(Exception ex) when(ex is not OutOfMemoryException)
        {
            FreezeFault(world,"planner-exception:"+ex.GetType().Name);
            return;
        }
        var stateActor=_planner.BoundActor;
        bool holds=!stateActor.IsNone&&world.Characters.TryResolveNext(stateActor,out int at)&&
            ModGoals.Holds(world,at,ProductionSystem.DryCarryGoal);
        if(!Two&&result.Step==ProductionSystem.DryCarryStep.Delivered&&!CompleteDeliveryFence(world,stateActor,result.Receipt))return;
        Last=result;
        string state=result.Step+":"+result.Reason+":"+holds+":"+TravelThreshold(result.Step,_planner.WalkFrames);
        if(_lastState!=state)
        {
            _lastState=state;
            int currentLot=(_two?.Delivered??0)+1;
            if(Two&&holds&&TravelThreshold(result.Step,_planner.WalkFrames)&&currentLot>_twoWalkLot)
            {
                _twoWalkLot=currentLot;
                NoteTwo("WALK",new{world.Tick,actor=stateActor.ToString(),lot=currentLot,holdingGoal=true,walkFrames=_planner.WalkFrames});
            }
            if(result.Step==ProductionSystem.DryCarryStep.Candidate&&_chooserNotes++<16||
               result.Step is ProductionSystem.DryCarryStep.Blocked or ProductionSystem.DryCarryStep.CustodyUncertain or ProductionSystem.DryCarryStep.Delivered)
                NoteChooser(world,stateActor,result);
            Note("STATE",new{world.Tick,mode=ModeName,step=result.Step.ToString(),reason=result.Reason,
                actor=stateActor.ToString(),holdingGoal=holds,walkFrames=_planner.WalkFrames,
                recertification=result.Reason.Contains("recertification",StringComparison.Ordinal)?_planner.StaleTrace:null});
        }
        // Return before the one-lot receipt/terminal handler: the two-lot mode has only one ownership path.
        if(Two)
        {
            if(!RouteTwoCommitResult(world,stateActor,result,holds))return;
            PublishOffer(world,result);return;
        }
        if(result.Receipt is {} r)
        {
            Note(result.Step==ProductionSystem.DryCarryStep.Delivered?"PUT":"PICKUP",
                new{world.Tick,mode=ModeName,actor=stateActor.ToString(),source=ProductionSystem.DryQaDonor,target=ProductionSystem.DryQaTarget,
                    raw=ProductionSystem.DryQaRaw,token="lot-1",before=r.Before,after=r.After});
        }
        if(result.Step is ProductionSystem.DryCarryStep.Delivered or ProductionSystem.DryCarryStep.Blocked or
           ProductionSystem.DryCarryStep.CustodyUncertain)
        {
            var previous=Interlocked.Exchange(ref _offer,null);
            _ended=true;
            if(previous is {} old&&world.Characters.TryResolveNext(old.Actor,out int s)&&
               ModGoals.Holds(world,s,ProductionSystem.DryCarryGoal))
                ModGoals.Done(world,s,ProductionSystem.DryCarryGoal);
            bool pass=result.Step==ProductionSystem.DryCarryStep.Delivered;
            Note("END",new{world.Tick,mode=ModeName,pass,outcome=result.Reason,actor=stateActor.ToString(),
                terminal=pass?"put-sealed":"blocked",save=false,npcOrders=0});
            return;
        }
        PublishOffer(world,result);
    }

    internal bool RouteTwoCommitResult(World world,CharacterId actor,ProductionSystem.DryCarryReport report,bool holds)
    {
        if(!Two||!_ready||_ended||!ReferenceEquals(world,_world)||world.Characters.Phase!=TablePhase.Commit)return false;
        if(report.Receipt is {} receipt)return RecordTwoReceipt(world,actor,report,receipt,holds);
        if(report.Step==ProductionSystem.DryCarryStep.Delivered)
        {
            FreezeFault(world,"missing-two-lot-native-receipt");
            FinishTwo(world,"missing-two-lot-native-receipt");return false;
        }
        if(report.Step is ProductionSystem.DryCarryStep.Blocked or ProductionSystem.DryCarryStep.CustodyUncertain)
        {FinishTwo(world,report.Reason);return false;}
        return true;
    }

    private void PublishOffer(World world,ProductionSystem.DryCarryReport result)
    {
        var actor=_planner.OfferedActor;
        var incumbent=!actor.IsNone&&world.Characters.TryResolveNext(actor,out int offeredSlot)
            ?world.Characters.Cold(offeredSlot)?.Ai:null;
        float desire=FairQuarryDesire(result.Step==ProductionSystem.DryCarryStep.Candidate,
            incumbent?.Goal?.Task.Type,incumbent?.WorkOperate?.Key==ProductionSystem.DryQaDonor,
            world.SystemOf<AiSystem>()?.Settings.Continuity);
        Volatile.Write(ref _offer,actor.IsNone?null:new(actor,world.Tick,desire));
    }

    private bool ObserveQuarryForTwo(World w)
    {
        if(_two is {Current:ProductionSystem.DryTwoLotLedger.Stage.Certified or ProductionSystem.DryTwoLotLedger.Stage.Held})
            return true;
        if(!ProductionSystem.DryCarryPlanner.Scope(w,out var cohort,out var donor,out _,out var mine,out var mill))
            return true; // Existing planner is still waiting or will fail closed under normal guards.
        var (actor,slot,cold,inventory)=cohort;
        int stock=mine.Output!.Count;
        int bag=inventory.Searched(carriedBags:false).Count(i=>i.Record==ProductionSystem.DryQaRaw);
        if(_two is null)
        {
            if(stock!=0){FinishTwo(w,"non-virgin-source");return false;}
            _two=new(w,actor);
        }
        var input=mill.Inputs[0];
        bool operating=mine.Operators==1&&cold.Ai?.WorkOperate?.Key==ProductionSystem.DryQaDonor&&
            cold.Ai.Step==TaskType.OperateMachinery&&cold.Operating&&ProductionSystem.DryCarryPlanner.ExactQuarryContact(w,slot,donor);
        if(!_two.Quarry(w,actor,w.Tick,stock,bag,input.Count,input.Level,mill.Output!.Progress,mill.Output.Count,
            mill.Operators==0&&input.StrayCount==0&&input.Rate==2,operating))
        {FinishTwo(w,_two.Delivered==1?"refinery-changed-or-unverified-second-edge":"unverified-first-edge");return false;}
        if(stock==1)NoteTwo("MINED",new{w.Tick,actor=actor.ToString(),lot=_two.Delivered+1,source=ProductionSystem.DryQaDonor,
            target=ProductionSystem.DryQaTarget,raw=ProductionSystem.DryQaRaw,stockBefore=0,stockAfter=1,targetCount=input.Count});
        return true;
    }

    private bool RecordTwoReceipt(World w,CharacterId actor,ProductionSystem.DryCarryReport report,
        ProductionSystem.DryUnitReceipt receipt,bool holds)
    {
        bool deposit=report.Step==ProductionSystem.DryCarryStep.Delivered;
        int lot=(_two?.Delivered??0)+1;
        var item=deposit?_twoToken:receipt.Token;
        if(item is null||_two is null||!_two.Receipt(w,actor,deposit?ProductionSystem.DryUnitLeg.Put:ProductionSystem.DryUnitLeg.Take,
            w.Tick,w.Machines.Version,receipt,item,holds&&_planner.WalkFrames>=2))
        {
            FreezeFault(w,"invalid-two-lot-native-receipt");
            FinishTwo(w,"invalid-two-lot-native-receipt");
            return false;
        }
        _twoToken=deposit?null:item;
        NoteTwo(deposit?"PUT":"PICKUP",new{w.Tick,actor=actor.ToString(),lot,token="lot-"+lot,
            source=ProductionSystem.DryQaDonor,target=ProductionSystem.DryQaTarget,raw=ProductionSystem.DryQaRaw,
            before=receipt.Before,after=receipt.After});
        if(!deposit)return true;
        var offer=Interlocked.Exchange(ref _offer,null);
        if(offer is {} old&&w.Characters.TryResolveNext(old.Actor,out int s)&&ModGoals.Holds(w,s,ProductionSystem.DryCarryGoal))
            ModGoals.Done(w,s,ProductionSystem.DryCarryGoal);
        if(_two.Delivered==1)
        {
            _planner.Dispose();_planner=new(1,actor,twoProof:true);_lastState=null;
        }
        else
        {
            _accumulated=w.Tick;
            NoteTwo("ACCUMULATED",new{w.Tick,actor=actor.ToString(),units=2,targetCount=2,targetLevel=0,output=0});
        }
        return false;
    }

    private void ObserveRefinery(World w,ProductionSystem production)
    {
        if(w.Tick-_accumulated>18000){FinishTwo(w,"refinery-not-operated-or-not-completed");return;}
        if(!ProductionSystem.DryCarryPlanner.ObserveExactRefinery(w,production,out var worker,out int count,
            out float level,out float progress,out int output,out bool operates))return;
        if(!operates)
        {
            if((count,level,output)!=_refineryLast)FinishTwo(w,"unattributed-refinery-change");
            return;
        }
        if(output==1&&!ImmediatelyBefore(_refineryLastTick,w.Tick))
        {FinishTwo(w,"refinery-output-without-adjacent-operated-frame");return;}
        if(_two is null||!_two.Work(w,worker,w.Tick,count,level,progress,output,true))
        {FinishTwo(w,"refinery-accounting-refused");return;}
        ObserveWarehouseOutputCut(w,worker,output);
        if(output==1||w.Tick%300==0||!_workNoted)
            NoteTwo("WORK",new{w.Tick,actor=worker.ToString(),site=ProductionSystem.DryQaTarget,raw=ProductionSystem.DryQaRaw,
                product="580-gamedata.base",count,level,progress,output,operators=1,nativeRow="OperateMachinery"});
        _workNoted=true;
        if(output==1)
        {
            NoteTwo("OUTPUT",new{w.Tick,actor=worker.ToString(),site=ProductionSystem.DryQaTarget,raw=ProductionSystem.DryQaRaw,
                product="580-gamedata.base",beforeTick=_refineryLastTick,countBefore=_refineryLast.Count,countAfter=count,levelBefore=_refineryLast.Level,
                levelAfter=level,outputBefore=_refineryLast.Output,outputAfter=output});
            if(_warehouseStage)NoteTwo("WAREHOUSE_OUTPUT",new{w.Tick,miner=worker.ToString(),porter=_warehousePorter.ToString(),site=ProductionSystem.DryQaDepot,units=0,serializedUnits=0,product=ProductionSystem.DryQaWarehouseFixture?"580-gamedata.base":"",transfers=0});
            FinishTwo(w,"native-refinery-output",true,output,count+level);
            BeginWarehouseRoute(w,worker);
        }
        _refineryLast=(count,level,output);_refineryLastTick=w.Tick;
    }

    internal static bool ImmediatelyBefore(long before,long after)=>before>=0&&after>before&&after-before==1;

    private void FinishTwo(World w,string outcome,bool pass=false,int output=0,float residual=0)
    {
        _ended=true;
        _twoTerminal=pass;
        var offer=Interlocked.Exchange(ref _offer,null);
        if(!_fault&&offer is {} old&&w.Characters.TryResolveNext(old.Actor,out int slot)&&ModGoals.Holds(w,slot,ProductionSystem.DryCarryGoal))
            ModGoals.Done(w,slot,ProductionSystem.DryCarryGoal);
        NoteTwo("END",new{w.Tick,pass,outcome,delivered=_two?.Delivered??0,output,residual,save=false,npcOrders=0});
    }
    private void NoteTwo(string code,object value)
    {
        if(_log is null)return;
        try{_log("DRY2_052 "+code+" "+JsonSerializer.Serialize(value));}
        catch(Exception ex) when(ex is not OutOfMemoryException){}
    }

    internal static bool TravelThreshold(ProductionSystem.DryCarryStep step,int frames)=>
        step==ProductionSystem.DryCarryStep.Travelling&&frames>=2;

    private CharacterId _diagnosticActor=CharacterId.None;
    private Func<World,Machine?>? _diagnosticMine;
    private readonly DryQaInterruptionWindow _interruptions=new();

    private void ReadInterruption(World w,bool fullScope)
    {
        if(_diagnosticActor.IsNone)return;
        CharacterCold? cold=null;
        if(w.Characters.TryResolveNext(_diagnosticActor,out int found)&&w.Characters.Cold(found) is
           {IsPlayer:false,RecordId:ProductionSystem.DryQaWorker} exact)cold=exact;
        var machine=_diagnosticMine?.Invoke(w);
        var progress=machine?.Output?.Progress;
        var task=cold is null?null:((CharacterTask)w.Characters.Next[found].Task).ToString();
        var state=new DryQaInterruptionWindow.State(fullScope,cold is not null,cold?.InCombat,cold?.Fleeing,
            cold?.Medical?.Dead,cold?.Medical?.Incapacitated,machine is not null,machine?.Operators,cold?.Ai?.WorkOperate?.Key,task);
        if(!_interruptions.Sample(w.Tick,state,progress,out bool plateau))return;
        Note("INTERRUPTION",new{w.Tick,mode=ModeName,actor=_diagnosticActor.ToString(),state,progress,plateau,readOnly=true});
    }

    internal void ReadDiagnostic(World w)
    {
        if(_mode!=Mode.Diagnose||!_physicalStageApproved||_ended||_disposed||
           !ReferenceEquals(w,_world)||w.Characters.Phase!=TablePhase.Commit||w.Start.FromSave||
           !string.IsNullOrEmpty(w.Start.SaveFolder)||w.Settings.Server is not null||w.Players.Seats.Count!=1)return;
        if(w.Tick>=18000)
        {
            _ended=true;
            Note("DIAGNOSTIC",new{w.Tick,mode=ModeName,outcome="no-qualified-virgin-edge",readOnly=true});
            return;
        }
        if(!ProductionSystem.DryCarryPlanner.Scope(w,out var cohort,out var donor,out var geometryTarget,out var mine,out var mill))
        {
            ReadInterruption(w,false);
            _diagnostic.Observe(CharacterId.None,-1);
            return;
        }
        var (actor,slot,cold,inventory)=cohort;
        int stock=mine.Output!.Count;
        if(_diagnosticActor.IsNone&&stock==0)
        {
            _diagnosticActor=actor;
            _diagnosticMine=world=>ProductionSystem.DryCarryPlanner.SameLoadedDiagnosticMine(world,donor,mine)?mine:null;
        }
        ReadInterruption(w,actor==_diagnosticActor);
        int edge=_diagnostic.Observe(actor,stock);
        if(edge==0)return;
        var input=mill.Inputs[0];
        bool pristine=input.Count==0&&input.Level==0&&input.StrayCount==0&&mill.Output!.Count==0&&mill.Operators==0;
        bool bagEmpty=!inventory.Searched(carriedBags:false).Any(i=>i.Record==ProductionSystem.DryQaRaw);
        int reject=ProductionSystem.DryCarryPlanner.QuarryEvidenceBits(edge==1,stock,mine.Operators,
            cold.Ai?.WorkOperate?.Key==ProductionSystem.DryQaDonor,cold.Ai?.Step==TaskType.OperateMachinery,cold.Operating,
            ProductionSystem.DryCarryPlanner.ExactQuarryContact(w,slot,donor),ProductionSystem.DryCarryPlanner.NativeNav(w.Walkability) is not null);
        _ended=true;
        if(edge==1&&reject==0&&pristine)
            Note("GEOMETRY",new{w.Tick,mode=ModeName,actor=actor.ToString(),readOnly=true,
                geometry=ProductionSystem.DryCarryPlanner.DiagnoseGeometry(w,slot,geometryTarget,bagEmpty)});
        Note("DIAGNOSTIC",new{w.Tick,mode=ModeName,outcome=edge==1?(reject==0&&pristine?"gate-pass-no-action":"gate-refused"):"stock-without-exact-virgin-edge",
            actor=actor.ToString(),stock,reject,operators=mine.Operators,lastOperators=mine.LastOperators,
            post=cold.Ai?.WorkOperate?.Key,row=cold.Ai?.Step.ToString(),operating=cold.Operating,
            task=((CharacterTask)w.Characters.Next[slot].Task).ToString(),walk=w.Walkability.GetType().Name,
            pristine,bagEmpty,readOnly=true});
    }

    internal void ReadControlTwo(World w)
    {
        if(_mode!=Mode.ControlTwo||!_physicalStageApproved||_ended||_disposed||
           !ReferenceEquals(w,_world)||w.Characters.Phase!=TablePhase.Commit||w.Start.FromSave||
           !string.IsNullOrEmpty(w.Start.SaveFolder)||w.Settings.Server is not null||w.Players.Seats.Count!=1||
           _controlTwoHorizon is <7000 or >36000)return;
        if(!ProductionSystem.DryCarryPlanner.Scope(w,out var cohort,out var donor,out _,out var mine,out var mill))
        {
            if(w.Tick>=_controlTwoHorizon||_controlTwoMined)FinishTwo(w,"control-scope-unavailable");
            return;
        }
        var (actor,slot,cold,inventory)=cohort;
        int stock=mine.Output!.Count;
        var input=mill.Inputs[0];
        if(input.Count!=0||input.Level!=0||input.StrayCount!=0||input.Rate!=2||mill.Output!.Count!=0||
           mill.Output.Progress!=0||mill.Operators!=0||inventory.Searched(carriedBags:false).Any(i=>i.Record==ProductionSystem.DryQaRaw)||
           !_controlTwoActor.IsNone&&actor!=_controlTwoActor)
        {FinishTwo(w,"control-custody-changed");return;}
        if(!_controlTwoMined)
        {
            if(stock==0){_controlTwoActor=actor;_controlTwoEmpty=w.Tick;}
            else if(stock==1&&actor==_controlTwoActor&&_controlTwoEmpty>=0&&w.Tick==_controlTwoEmpty+1&&mine.Operators==1&&
                cold.Ai?.WorkOperate?.Key==ProductionSystem.DryQaDonor&&cold.Ai.Step==TaskType.OperateMachinery&&
                cold.Operating&&ProductionSystem.DryCarryPlanner.ExactQuarryContact(w,slot,donor))
            {
                _controlTwoMined=true;
                NoteTwo("MINED",new{w.Tick,actor=actor.ToString(),lot=1,source=ProductionSystem.DryQaDonor,
                    target=ProductionSystem.DryQaTarget,raw=ProductionSystem.DryQaRaw,stockBefore=0,stockAfter=1,targetCount=0});
            }
            else{FinishTwo(w,"control-mine-unattributed");return;}
        }
        else if(stock<1){FinishTwo(w,"control-source-depleted");return;}
        if(w.Tick>=_controlTwoHorizon)
        {
            if(!_controlTwoMined){FinishTwo(w,"control-no-native-production");return;}
            if(_warehouseStage)NoteTwo("WAREHOUSE_CONTROL",new{w.Tick,miner=actor.ToString(),porter=_warehousePorter.ToString(),site=ProductionSystem.DryQaDepot,units=0,serializedUnits=0,transfers=0});
            _ended=true;
            NoteTwo("CONTROL",new{w.Tick,actor=actor.ToString(),source=ProductionSystem.DryQaDonor,target=ProductionSystem.DryQaTarget,
                raw=ProductionSystem.DryQaRaw,product="580-gamedata.base",quarryStock=stock,targetCount=0,targetLevel=0,output=0,npcOrders=0});
        }
    }

    internal void ReadControl(World w)
    {
        if(!_controlArmed||_controlClosed||_disposed||!ReferenceEquals(w,_world)||
           w.Characters.Phase!=TablePhase.Commit)return;
        if(!ProductionSystem.DryCarryPlanner.Scope(w,out var cohort,out var donor,out _,out var mine,out var mill))
        {
            _controlClosed=_controlWindow.Sample(w.Tick,CharacterId.None,0,false,false)<0;
            return;
        }
        var (actor,slot,cold,inventory)=cohort;
        const string raw=ProductionSystem.DryQaRaw;
        int stock=mine.Output!.Count;
        int bag=inventory.Searched(carriedBags:false).Count(i=>i.Record==raw);
        var input=mill.Inputs[0];
        bool operating=mine.Operators==1&&cold.Ai?.WorkOperate?.Key==ProductionSystem.DryQaDonor&&
            cold.Ai.Step==TaskType.OperateMachinery&&cold.Operating&&ProductionSystem.DryCarryPlanner.ExactQuarryContact(w,slot,donor);
        bool pristine=bag==0&&input.Count==0&&input.Level==0&&input.StrayCount==0&&mill.Output!.Count==0&&mill.Operators==0;
        int result=_controlWindow.Sample(w.Tick,actor,stock,operating,pristine);
        _controlClosed=result!=0;
        if(result==1)Note("CONTROL",new{w.Tick,mode=ModeName,actor=actor.ToString(),source=ProductionSystem.DryQaDonor,
            target=ProductionSystem.DryQaTarget,raw,bag,refineryInput=input.Count,refineryOutput=mill.Output!.Count,
            quarryStock=stock,orders=cold.OrderQueue.Count});
    }

    private void Note(string code,object value)
    {
        if(_log is null)return;
        try { _log("DRY_CARRY052 "+code+" "+JsonSerializer.Serialize(value)); }
        catch(Exception ex) when(ex is not OutOfMemoryException) { /* telemetry cannot reopen the fence */ }
    }

    internal bool CompleteDeliveryFence(World world,CharacterId actor,ProductionSystem.DryUnitReceipt? receipt)
    {
        if(!_ready||_ended||!ReferenceEquals(world,_world)||world.Characters.Phase!=TablePhase.Commit)return false;
        if(!actor.IsNone&&receipt is {} accepted&&TrySealTerminal(world,accepted))return true;
        FreezeFault(world,"invalid-delivered-receipt");
        return false;
    }
    private void FreezeFault(World world,string reason)
    {
        _fault=true;_ended=true;Interlocked.Exchange(ref _offer,null);
        Last=new(ProductionSystem.DryCarryStep.CustodyUncertain,reason);
        if(!Two)Note("END",new{world.Tick,mode=ModeName,pass=false,outcome=reason,actor=_planner.BoundActor.ToString(),
            terminal="fault-frozen",save=false,npcOrders=0});
    }

    internal bool FaultBlocksRemainder(World world)=>_fault&&ReferenceEquals(_world,world);
    private void NoteChooser(World w,CharacterId actor,ProductionSystem.DryCarryReport report)
    {
        CharacterCold? cold=null;
        object? point=null;
        if(!actor.IsNone&&w.Characters.TryResolveNext(actor,out int slot))
        {
            cold=w.Characters.Cold(slot);
            var p=w.Characters.Next[slot].Position;
            if(float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z))point=new{p.X,p.Y,p.Z};
        }
        Note("CHOOSER",new{w.Tick,mode=ModeName,actor=actor.ToString(),step=report.Step.ToString(),reason=report.Reason,
            counts=_chooserTrace.Snapshot(),goal=cold?.Ai?.Goal is {} g?(int?)g.Task.Type:null,
            priority=cold?.Ai?.Goal?.Task.Priority.ToString(),behaviour=cold?.Ai?.Behaviour.ToString(),
            nativeRow=cold?.Ai?.Step.ToString(),position=point,stale=_planner.StaleTrace});
    }

    public float Desire(in ModGoalAsk ask)
    {
        if(ask.Type==WarehouseProductGoal)return WarehouseRouteDesire(ask);
        if(!Active||Volatile.Read(ref _offer) is not {} token||ask.Type!=ProductionSystem.DryCarryGoal||
           ask.Id!=token.Actor)return 0;
        bool positive=ask.Role==AiRole.Leader&&!ask.PlayerSide&&!ask.IsAnimal&&!ask.InCombat&&
            ask.Carrying.IsNone&&ask.Tick>=token.Published&&ask.Tick-token.Published<=1;
        _chooserTrace.Ask(positive);
        return positive?token.Desire:0f;
    }

    // Native row 189 and the private sibling have the same tier and authored weight.
    // Budget one stock continuity factor plus a bounded margin; no forced replan or priority tier change.
    internal static float FairQuarryDesire(bool candidate,TaskType? incumbent,bool exactPost,float? continuity)=>
        candidate&&incumbent==TaskType.AutoLabouringMines&&exactPost&&continuity==1.25f?1.251f:1f;

    public bool Start(World world,in ModGoalStart ask)
    {
        if(ask.Type==WarehouseProductGoal)return WarehouseRouteStart(world,ask);
        StartCalls++;
        if(!_ready||_ended||!ReferenceEquals(world,_world)||!OwnedClaim(world))
            return _chooserTrace.Start(0);
        if(ask.Type!=ProductionSystem.DryCarryGoal||Volatile.Read(ref _offer) is not {} offer||ask.Id!=offer.Actor)
            return _chooserTrace.Start(1);
        if(!_planner.CanStartGoal(world,ask.Id,ask.Slot))return _chooserTrace.Start(2);
        if(world.Characters.Cold(ask.Slot) is not {} c||!TaskStart.Eligible(world,c,WaitRow))
            return _chooserTrace.Start(3);
        if(world.Characters.Next[ask.Slot].Task!=(byte)CharacterTask.Idle)
            return _chooserTrace.Start(4);
        // Advertise a native act-out, do not set Duty by hand. Only the engine records the successful hold.
        return _chooserTrace.Start(StartOwnedWait(world,ask.Slot)?6:5);
    }
    internal static bool StartOwnedWait(World world,int slot) =>
        TaskStart.Start(world,slot,new TaskRequest(CharacterTask.Idle,WaitRow,TaskSource.Goal))==StartResult.Started;

    internal static StartResult StartHeldWalk(World world,int slot,System.Numerics.Vector3 approach) =>
        ModGoals.Holds(world,slot,ProductionSystem.DryCarryGoal)
            ? TaskStart.Walk(world,slot,approach,0,ProductionSystem.DryCarryWalk,TaskSource.Goal)
            : StartResult.NotEligible;

    internal bool TrySealTerminal(World world, ProductionSystem.DryUnitReceipt receipt)=>
        _ready&&Active&&_physicalStageApproved&&ReferenceEquals(_world,world)&&
        OwnedClaim(world)&&_receiptBarrier.Seal(world,receipt);
    internal bool BlockNextTick(World world) =>
        Active&&_physicalStageApproved&&ReferenceEquals(_world,world)&&(_fault||(_twoTerminal&&!WarehouseRoutePending)||_receiptBarrier.BarsNextTick(world));

    public void End(World world,int slot,CharacterId id,TaskType type,ModGoalEnd why)
    {
        if(type==WarehouseProductGoal){WarehouseRouteEnd(world,slot,id,why);return;}
        if(type!=ProductionSystem.DryCarryGoal||!ReferenceEquals(world,_world)||
           Volatile.Read(ref _offer) is not {} own||own.Actor!=id)return;
        EndCalls++;Interlocked.Exchange(ref _offer,null);_ended=true;
        Last=_planner.Cancel("owned-goal-ended:"+why);
        if(Two)FinishTwo(world,"owned-goal-ended:"+why);
        // Never stop somebody else's task, drop a native item, refund, retry, or remount.
    }

    public void Dispose()
    {
        if(_disposed)return;
        _disposed=true;Interlocked.Exchange(ref _offer,null);
        _planner.Dispose();DisposeWarehouseRoute();
    }
}

internal sealed class DryQaChooserTrace
{
    private int _asked,_positive;
    private readonly int[] _start=new int[7];
    internal void Ask(bool positive)
    {
        Interlocked.Increment(ref _asked);
        if(positive)Interlocked.Increment(ref _positive);
    }
    internal bool Start(int reason)
    {
        Interlocked.Increment(ref _start[reason]);
        return reason==6;
    }
    internal (int Asked,int Positive,int[] Starts) Read()
    {
        var starts=new int[_start.Length];
        for(int i=0;i<starts.Length;i++)starts[i]=Volatile.Read(ref _start[i]);
        return (Volatile.Read(ref _asked),Volatile.Read(ref _positive),starts);
    }
    internal object Snapshot()
    {
        var (asked,positive,s)=Read();
        return new{asked,positive,startCalls=s.Sum(),notOwned=s[0],notOffered=s[1],candidateRejected=s[2],
            waitIneligible=s[3],notIdle=s[4],nativeRefused=s[5],started=s[6]};
    }
}

internal sealed class DryQaInterruptionWindow
{
    internal sealed record State(bool FullScope,bool ActorAvailable,bool? Combat,bool? Fleeing,bool? Dead,bool? Incapacitated,
        bool MineAvailable,int? Operators,string? Post,string? Task);
    private State? _last;
    private float? _progress;
    private long _changedAt;
    private bool _plateau;
    private int _emitted;
    internal bool Sample(long tick,State state,float? progress,out bool plateau)
    {
        if(progress!=_progress){_progress=progress;_changedAt=tick;}
        plateau=progress.HasValue&&tick-_changedAt>=300;
        if(_last==state&&plateau==_plateau)return false;
        _last=state;_plateau=plateau;
        return ++_emitted<=64;
    }
}

internal sealed class DryQaDiagnosticWindow
{
    private CharacterId _virgin=CharacterId.None;
    internal int Observe(CharacterId actor,int stock)
    {
        if(actor.IsNone)return 0; // Planner retains the exact virgin actor through scope gaps.
        if(stock==0){if(!_virgin.IsNone&&actor!=_virgin)return -1;_virgin=actor;return 0;}
        return stock==1&&actor==_virgin?1:-1;
    }
}

internal sealed class DryQaControlWindow
{
    private CharacterId _actor=CharacterId.None;
    private long _empty=-1,_produced=-1;
    // 0: observe only; -1: failed permanently; 1: complete.
    internal int Sample(long tick,CharacterId actor,int stock,bool operating,bool pristine)
    {
        if(actor.IsNone||!pristine)
        {
            _empty=-1;
            return _produced>=0?-1:0;
        }
        if(_produced>=0)
            return actor!=_actor||stock<1?-1:tick-_produced>=1200?1:0;
        if(stock==1&&operating&&actor==_actor&&_empty>=0&&tick==_empty+1)
        {
            _produced=tick;
            return 0;
        }
        if(stock!=0)return -1;
        _actor=actor;_empty=tick;
        return 0;
    }
}

internal sealed class DryQaReceiptBarrier
{
    private World? _world;
    internal ProductionSystem.DryUnitReceipt? Receipt {get;private set;}
    internal static bool Qualifies(ProductionSystem.DryUnitReceipt r,long tick,long version)=>
        r is {Reason:ProductionSystem.DryUnitReason.Committed,Token:null}&&
        r.Before.Tick==tick&&r.After.Tick==tick&&r.Before.Version>=0&&r.Before.Version<long.MaxValue&&
        r.After.Version==r.Before.Version+1&&r.After.Version==version&&
        r.Before.Source>=0&&r.Before.Source==r.After.Source&&r.Before.Bag==1&&r.After.Bag==0&&
        r.Before.Target==0&&r.After.Target==1;
    internal bool Seal(World world,ProductionSystem.DryUnitReceipt receipt)
    {
        if(Receipt is not null||world.Characters.Phase!=TablePhase.Commit||
           !Qualifies(receipt,world.Tick,world.Machines.Version))return false;
        _world=world;Receipt=receipt;return true;
    }
    internal bool BarsNextTick(World world)=>Receipt is not null&&ReferenceEquals(world,_world);
}

public sealed partial class World
{
    private bool DryQaBlocksNextTick() => SystemOf<DryQaCarryHost>()?.BlockNextTick(this) == true;
    private bool DryQaFaultBlocksRemainder() => SystemOf<DryQaCarryHost>()?.FaultBlocksRemainder(this) == true;
    private void ApplyDryQaOptionalCommit()
    {
        if(SystemOf<DryQaCarryHost>() is not {} host)return;
        if(host.RunWarehouseRoute(this))return;
        if(!host.AdmitWarehouse(this))return;
        host.ReadDiagnostic(this);
        host.ReadControl(this);
        host.ReadControlTwo(this);
        host.OnDryQaCommit(this);
    }
    private void DisposeDryQaOptionalHost() => SystemOf<DryQaCarryHost>()?.Dispose();
}
#endif
