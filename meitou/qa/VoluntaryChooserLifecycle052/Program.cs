using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

const string Owner="living-economy-bridge";
const string Mod="VoluntaryRoleSafety052";
string Id(int id)=>$"{id}-{Mod}.mod";
var type=(TaskType)38011;
if(args.Length!=1||!File.Exists(args[0]))throw new ArgumentException("Exact private FCS file required");
var load=new LoadOrder();load.Entries.Add(new(Mod+".mod",args[0]));var db=GameDatabase.Load(load);var aiData=new AiDatabase(db);
Run("positive",aiData.Package(Id(10))!,[] ,true);
Run("own-list-conflict",aiData.Package(Id(10))!,aiData.OwnGoals(Id(13),null,true),false);
Run("package-conflict",aiData.Package(Id(11))!,[],false);
Run("own-faction-same-record",aiData.Package(Id(10))!,aiData.OwnGoals(null,Id(14),true),false);
Run("disabled",aiData.Package(Id(10))!,[],false,enabled:false);
Console.WriteLine("PASS native stock chooser selected callback, held, native end and conflicts; synthetic detached world only.");

void Run(string name,AiPackage package,IReadOnlyList<AiGoal> own,bool expected,bool enabled=true)
{
    var ext=new SimulationExtensions();ext.GoalTypes[type]=new(Owner,"offline voluntary lifecycle");ext.TaskOwners[type]=Owner;
    var data=PopulationData.Create(db,[]);
    var ai=new AiSystem(data,new AiSettings{ThinkEveryTicks=1,PackageEveryTicks=60}){Extensions=ext};
    var host=new Probe(db,ext,type,Id(1),Owner);
    var factory=new SystemFactory(Owner,"offline-vanilla-voluntary-chooser",SystemAnchor.End,_=>host);
    // Test only: mirror stock loader's registration provenance, not native goal selection.
    typeof(SimulationExtensions).GetMethod("Made",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,[host,factory]);
    using var world=new World(new WorldSettings{StartHours=12,PublishSnapshots=false},new OpenGroundWalkability((_,_)=>0),[ai,host]);
    var board=new Blackboard([new SlottedPackage(0,package)]);board.Update();
    var squad=new Squad{Id=17,TemplateId="private synthetic squad",Faction=1,Ai=board};
    var mind=new AiMind{Squad=squad,RaceGoals=own};
    var cold=new CharacterCold{Ai=mind,IsPlayer=false,Faction=1,SquadId=17};
    var pos=new Vector3(100,0,100);
    var actor=world.Characters.Spawn(new CharacterHot{Alive=true,Task=(byte)CharacterTask.Idle,Position=pos},cold,world.Tick);
    squad.Members.Add(actor);squad.Leader=actor;world.Squads.Add(squad);host.Actor=actor;host.Enabled=enabled;
    for(int t=0;t<45;t++)
    {
        world.RunTick(publish:false,views:false);
        if(host.Held>=2)host.Enabled=false; // withdraw offer, let native selector end itself; no task/orders or manual Goal setter.
        if(host.Ends>0)break;
    }
    if(expected&&!(host.Positives>0&&host.Starts==1&&host.Held>=2&&host.LaterHeld&&host.Ends==1&&!ModGoals.Holds(world,actor.Slot,type)))throw new Exception("positive failed "+host.Report+" goal="+cold.Ai?.Goal?.Task.Id+" board="+squad.Ai?.Current?.Id);
    if(!expected&&!(host.Questions>0&&host.Positives==0&&host.Starts==0&&host.Held==0&&host.Ends==0))throw new Exception("negative failed "+host.Report);
    if(world.Machines.Version!=0||cold.Jobs.Count!=0||cold.OrderQueue.Count!=0||world.Characters.Next[actor.Slot].Position!=pos||world.Characters.Next[actor.Slot].Task!=(byte)CharacterTask.Idle||!world.Characters.IsAlive(actor))throw new Exception("unexpected mutation");
    Console.WriteLine($"PASS {name}: {host.Report} tick={world.Tick} stockVersion={world.Machines.Version} npcOrders={cold.OrderQueue.Count} jobs={cold.Jobs.Count} unchangedPosition={world.Characters.Next[actor.Slot].Position==pos}");
}

sealed class Probe(GameDatabase db,SimulationExtensions ext,TaskType type,string record,string owner):ITickSystem,IChooserOwner,IModGoal
{
    public CharacterId Actor; public bool Enabled=true;
    private bool _offer;
    public int Questions,Positives,Starts,Held,Ends;
    private long _startTick=-1; public bool LaterHeld;
    public string Report=>$"asks={Questions} positive={Positives} starts={Starts} held={Held} ends={Ends}";
    public void Register(ChooserRegistry chooser)=>chooser.Goal(type,this);
    bool Cut(World w)
    {
        if(!Enabled||!RoleSafety.Owned(db,ext,type,record,owner)||!w.Characters.TryResolveNext(Actor,out int at)||w.Characters.Cold(at) is not {Ai:{} mind} cold||cold.IsPlayer||cold.InCombat||
            !cold.Carrying.IsNone||cold.OrderQueue.Count!=0||cold.Jobs.Count!=0||w.Characters.Next[at].Task!=(byte)CharacterTask.Idle||mind.Squad.Ai is not {Current:{}} board)return false;
        var role=AiSystem.RoleOf(w,mind.Squad,Actor,cold);
        return RoleSafety.Admitted(board.RelaxWithLeader.Of(w,role)??board.Roles[(int)role],mind.RaceGoals,type,record,w.Hour);
    }
    public void Schedule(World w)=>_offer=Cut(w);
    public float Desire(in ModGoalAsk ask)
    {
        Interlocked.Increment(ref Questions);
        bool pass=_offer&&ask.Id==Actor&&ask.Type==type&&ask.Targeting==TaskTargetType.Specific&&!ask.PlayerSide&&!ask.InCombat&&ask.Self.Task==(byte)CharacterTask.Idle;
        if(pass)Interlocked.Increment(ref Positives);
        return pass?1:0;
    }
    public bool Start(World w,in ModGoalStart ask)
    {
        if(!Cut(w)||ask.Id!=Actor||ask.Type!=type||!RoleSafety.Selected(w.Characters.Cold(ask.Slot)?.Ai?.Goal,type,record,ask.Targeting,w.Hour))return false;
        Starts++;_startTick=w.Tick;Console.WriteLine($"NATIVE_START tick={w.Tick} actor={ask.Id}");return true;
    }
    public void SlowWorld(World w){if(ModGoals.Holds(w,Actor.Slot,type)){Held++;LaterHeld|=w.Tick>_startTick;Console.WriteLine($"NATIVE_HELD tick={w.Tick} actor={Actor}");}}
    public void End(World w,int slot,CharacterId id,TaskType t,ModGoalEnd why){if(id!=Actor||t!=type)throw new Exception("foreign end");Ends++;Console.WriteLine($"NATIVE_END tick={w.Tick} actor={id} reason={why}");}
}
