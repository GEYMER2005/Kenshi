using System;
using System.Linq;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Text.Json;
using Meitou.Simulation.Locks;
using System.Numerics;
using System.Threading;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LebProducerDiscovery052;

// QA goal only: native chooser may start an already-idle resident's own standing
// act-out. No stock, movement, work slot, order, duty, door or chooser-score writes.
public sealed class PorterIdleCensus(Action<string> log):ITickSystem,IChooserOwner,IModGoal,IWorldReady
{
    public const TaskType Goal=(TaskType)37211;
    const string Mod="leb-native-city-porter-dual-idle-census-052-qa";
    const string Town="18205500-LEBCityPorterDual052QA-INGAME",TownRecord="18205501-LEBCityPorterDual052QA.mod",
        Owner="18205502-LEBCityPorterDual052QA.mod",Worker="18205505-LEBCityPorterDual052QA.mod",
        SquadRecord="18205506-LEBCityPorterDual052QA.mod",Package="18205507-LEBCityPorterDual052QA.mod",
        Home="44.11:18205508-LEBCityPorterDual052QA-INGAME",Donor="44.11:18205503-LEBCityPorterDual052QA-INGAME",
        Target="44.11:18205504-LEBCityPorterDual052QA-INGAME";
    const string Miner="18205510-LEBCityPorterDual052QA.mod",
        MinerSquad="18205511-LEBCityPorterDual052QA.mod",MinerPackage="18205512-LEBCityPorterDual052QA.mod",
        MinerHome="44.11:18205513-LEBCityPorterDual052QA-INGAME";
    sealed record Scene(PopulationData Pop,TownSite Town,int Owner,TownBuilding Donor,TownBuilding Target,TownBuilding Home,TownBuilding OtherHome,Machine Mine,Machine Mill);
    sealed record AskStamp(long Tick,CharacterId Actor,int Squad,int Town,int Owner,bool StrictIdle,bool PatrolCandidate,int Failures,CharacterTask Task,TaskType Row,string Goal,string Behaviour,string Source,string Held,string Priority,bool NativeHolds);
    World? world; bool enabled,finished,virgin,minerWitnessed,stockNoted;
    CharacterId miningWitness=CharacterId.None,porterWitness=CharacterId.None; long deadline,strictSchedule,strictSlow,aligned30,patrolSchedule,patrolSlow,sourceSamples,sceneFailures,minerFailures,uniqueFailures;
    int maxStock,emitted,unexpected; string? lastSchedule,lastSlow;
    AskStamp? published;
    readonly Dictionary<string,long> census=new(StringComparer.Ordinal);
    readonly ConcurrentDictionary<string,long> asks=new(StringComparer.Ordinal);
    long askTotal,askStrict,askPatrol,askNoExactStamp,askStateChanged;
    public void Register(ChooserRegistry chooser)=>chooser.Goal(Goal,this);
    bool Claimed(World w)=>SimulationExtensions.FactoryOf(this)?.Owner==Mod&&
        w.SystemOf<AiSystem>()?.Extensions is {} ext&&ext.GoalTypes.TryGetValue(Goal,out var row)&&row.Owner==Mod;
    void Note(string code,object v)=>log("PORTERIDLE052 "+code+" "+JsonSerializer.Serialize(v));
    public void Ready(World w,bool fromSave)
    {
        if(world is not null)return;world=w;
        enabled=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1&&Claimed(w);
        deadline=w.Tick+24000;
        if(enabled)Note("ARMED",new{tick=w.Tick,readOnly=true,nativeGoal=37211,desire=0,startsPermitted=false});
        else Note("REFUSED",new{tick=w.Tick,why="exact-native-owner-fresh-scope"});
    }
    static bool Surface(World w,Vector3 at)
    {
        if(!float.IsFinite(at.X)||!float.IsFinite(at.Y)||!float.IsFinite(at.Z))return false;
        var zone=WorldLayout.ZoneOf(at.X,at.Z);
        return zone.ToString()=="44.11"&&w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
            w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(at.X,at.Z)&&
            string.IsNullOrEmpty(w.Walkability.InteriorNear(at,1))&&w.Walkability.IsOnSurface(at.X,at.Z,at.Y)&&
            w.Walkability.TryStand(at.X,at.Z,at.Y,out var floor)&&MathF.Abs(floor-at.Y)<=1;
    }
    bool SceneScope(World w,out Scene scene)
    {
        scene=null!;
        if(!enabled||finished||!ReferenceEquals(world,w)||w.Settings.Server is not null||!string.IsNullOrEmpty(w.Start.SaveFolder)||
            w.Players.Seats.Count!=1||!Claimed(w)||w.Players.Seats[0].Selection.Take(2).ToArray() is not [var viewer]||
            !w.Characters.TryResolveNext(viewer,out int vi)||w.Characters.Cold(vi) is not {IsPlayer:true,RecordId:"1533661-rebirth.mod",Medical:{Dead:false},InCombat:false}||
            !Surface(w,w.Characters.Next[vi].Position)||w.SystemOf<PopulationSystem>()?.Data is not {} p||
            p.Sites.Where(t=>t.InstanceId==Town&&t.Town.Id==TownRecord).Take(2).ToArray() is not [var town]||
            p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=Owner||owner==w.Player.Faction||
            town.Buildings.Where(x=>x.Key==Donor&&x.BuildingId=="2073-gamedata.base").Take(2).ToArray() is not [var a]||
            town.Buildings.Where(x=>x.Key==Target&&x.BuildingId=="1863-gamedata.base").Take(2).ToArray() is not [var b]||
            town.Buildings.Where(x=>x.Key==Home&&x.CanHouse).Take(2).ToArray() is not [var home]||
            town.Buildings.Where(x=>x.Key==MinerHome&&x.CanHouse).Take(2).ToArray() is not [var otherHome]||
            ReferenceEquals(home,otherHome)||new[]{a,b,home,otherHome}.Any(q=>q.IsShop||w.Fixtures.IsDestroyed(q)||p.LevelOwnerOf(q,owner)!=owner)||
            ProductionSystem.TownWorkOf(w,a) is not {Site:"townwork:"+Donor,Output:{}} mine||
            ProductionSystem.TownWorkOf(w,b) is not {Site:"townwork:"+Target,Output:{}} mill||
            ReferenceEquals(mine,mill)||!Loaded(w,mine.Position)||!Loaded(w,mill.Position))return false;
        scene=new(p,town,owner,a,b,home,otherHome,mine,mill);return true;
    }
    // The miner has a different native package/actor/home; never gets an offer.
    static bool MiningResident(World w,Scene s,out CharacterId id,out bool working)
    {
        id=CharacterId.None;working=false;
        if(w.Squads.All.Where(x=>x.Town==s.Town.Index&&x.Faction==s.Owner&&x.TemplateId==MinerSquad&&x.Shop is null&&
                x.AssignedWork is null&&x.Ai?.Contract is null&&ReferenceEquals(x.HomeBuilding,s.OtherHome)&&x.Ai?.Current?.Id==MinerPackage).Take(2).ToArray() is not [var team]||
            team.Members.Take(2).ToArray() is not [var who]||team.Leader!=who||w.Squads.All.Sum(q=>q.Members.Count(m=>m==who))!=1||
            !w.Characters.IsAlive(who)||!w.Characters.TryResolveNext(who,out int i)||w.Characters.Cold(i) is not {IsPlayer:false,RecordId:Miner,
                Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false}} c||
            c.NpcClass.ToString()!="Civilian"||c.Faction!=s.Owner||c.SquadId!=team.Id||c.OrderQueue.Count!=0||c.Jobs.Count!=0||
            c.Guarding||!c.Carrying.IsNone||!c.CarriedBy.IsNone||AiSystem.RoleOf(w,team,who,c)!=AiRole.Leader)
            return false;
        id=who;working=c.Operating&&c.Ai?.Step==TaskType.OperateMachinery&&ReferenceEquals(c.Ai.WorkOperate,s.Donor)&&s.Mine.Operators==1;
        return true;
    }

    static bool Loaded(World w,Vector3 v)
    {
        var z=WorldLayout.ZoneOf(v.X,v.Z);
        return z.ToString()=="44.11"&&w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&
            w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(v.X,v.Z);
    }

    void Count(string key){census[key]=census.GetValueOrDefault(key)+1;}
    void Sample(World w,bool schedule)
    {
        if(!enabled||finished||!ReferenceEquals(world,w))return;
        if(schedule&&w.Tick>=deadline){Finish(w,"bounded-census-complete");return;}
        if(schedule)Volatile.Write(ref published,null);
        if(!SceneScope(w,out var s)){if(schedule)sceneFailures++;return;}
        int stock=s.Mine.Output!.Count;
        if(schedule)
        {
            if(!virgin){virgin=stock==0&&s.Mill.Inputs.Length==1&&s.Mill.Inputs[0].Count==0&&s.Mill.Inputs[0].Level==0&&s.Mill.Output!.Count==0;Note("VIRGIN",new{tick=w.Tick,virgin,stock});if(!virgin){Finish(w,"not-virgin-native-machine");return;}}
            if(!MiningResident(w,s,out var m,out bool working)){minerFailures++;return;}
            if(minerWitnessed&&m!=miningWitness){Finish(w,"miner-generation-changed");return;}
            if(working&&!minerWitnessed){minerWitnessed=true;miningWitness=m;Note("MINER",new{tick=w.Tick,actor=m.ToString(),nativeOperate=true});}
            if(stock>0&&minerWitnessed&&!stockNoted){stockNoted=true;Note("STOCK",new{tick=w.Tick,miner=m.ToString(),stock});}
            maxStock=Math.Max(maxStock,stock);
        }
        if(!stockNoted||stock<=0)return;
        var teams=w.Squads.All.Where(x=>x.TemplateId==SquadRecord&&x.Town==s.Town.Index&&x.Faction==s.Owner).Take(2).ToArray();
        if(teams is not [var team]||team.Members.Take(2).ToArray() is not [var who]||team.Leader!=who||
           !w.Characters.TryResolveNext(who,out int i)||w.Characters.Cold(i) is not {} c)
        {if(schedule)uniqueFailures++;return;}
        if(porterWitness.IsNone)porterWitness=who;
        if(porterWitness!=who){Finish(w,"porter-generation-changed");return;}
        var hot=w.Characters.Next[i];var task=(CharacterTask)hot.Task;
        bool identity=who!=miningWitness&&w.Characters.IsAlive(who)&&!c.IsPlayer&&c.RecordId==Worker&&c.NpcClass.ToString()=="Civilian"&&c.Age>=.9f&&
            c.SquadId==team.Id&&c.Faction==s.Owner&&w.Squads.All.Sum(q=>q.Members.Count(m=>m==who))==1;
        bool home=ReferenceEquals(team.HomeBuilding,s.Home),package=team.Ai?.Current?.Id==Package&&team.Ai.Town==s.Town.Index&&AiSystem.RoleOf(w,team,who,c)==AiRole.Leader,
            unassigned=team.Shop is null&&team.AssignedWork is null&&team.Ai?.Contract is null,
            free=c.SlaveOwner<0&&c.SlaveState==0&&!c.IsImprisoned,
            healthy=c.Medical is {Dead:false,Incapacitated:false},combatSafe=!c.InCombat&&!c.Fleeing,
            noOrders=c.OrderQueue.Count==0&&c.Jobs.Count==0&&!c.Guarding&&c.Carrying.IsNone&&c.CarriedBy.IsNone,
            inventory=c.Inventory is not null&&!c.Inventory.Searched(carriedBags:true).Any(x=>x.Record==s.Mine.Output!.Recipe.Item),
            surface=Surface(w,hot.Position),canLeaveBed=Repertoire.CanLeaveBed(w,c),nativeHolds=AiSystem.Holds(in hot,c),weighs=AiSystem.WeighsGoal(w,i,Goal),eligible=TaskStart.Eligible(w,c,Goal);
        bool strict=identity&&home&&package&&unassigned&&free&&healthy&&combatSafe&&noOrders&&inventory&&surface&&!c.Operating&&task==CharacterTask.Idle&&c.Running?.Source is not TaskSource.Order&&canLeaveBed;
        int failures=(identity?0:1)|(home?0:2)|(package?0:4)|(unassigned?0:8)|(free?0:16)|(healthy?0:32)|(combatSafe?0:64)|(noOrders?0:128)|(inventory?0:256)|(surface?0:512)|(c.Operating?1024:0)|(task==CharacterTask.Idle?0:2048)|(c.Running?.Source is TaskSource.Order?4096:0)|(canLeaveBed?0:8192);
        // Hypothetical later narrowly scoped non-safety patrol candidate: not a real admission or command.
        bool patrol=PatrolCensusGate.Plausible(identity&&home&&package&&unassigned&&free&&healthy&&combatSafe&&noOrders&&inventory&&surface,
            c.Medical is {Standing:true,MissingLeg:false,Bleeding:<=0,ReallyHungry:false}&&c.InSomething==HeldState.None&&canLeaveBed&&!c.Operating,
            nativeHolds,weighs,eligible,c.Ai?.Duty is null,c.Ai?.Goal?.Task is {Type:TaskType.PatrolTown,Priority:TaskPriority.Fluff or TaskPriority.NonUrgent},c.Ai?.Behaviour==AiBehaviour.PatrolTown,
            c.Running?.Source==TaskSource.Goal,c.Running?.Row==TaskType.PatrolTown,task is CharacterTask.GoTo or CharacterTask.Wander);
        if(schedule){sourceSamples++;if(strict){strictSchedule++;if(w.Tick%30==0)aligned30++;}if(patrol)patrolSchedule++;
            if(identity&&home&&package)Volatile.Write(ref published,new(w.Tick,who,team.Id,s.Town.Index,s.Owner,strict,patrol,failures,task,c.Running?.Row??TaskType.None,c.Ai?.Goal?.Task.Type.ToString()??"none",c.Ai?.Behaviour.ToString()??"none",c.Running?.Source.ToString()??"none",c.InSomething.ToString(),c.Ai?.Goal?.Task.Priority.ToString()??"none",nativeHolds));}
        else{if(strict)strictSlow++;if(patrol)patrolSlow++;}
        string signature=$"{task}|{c.Running?.Row}|{c.Running?.Source}|{c.Ai?.Goal?.Task.Type}|{c.Ai?.Behaviour}|{c.InSomething}|{failures}|patrol={patrol}|holds={nativeHolds}|weighs={weighs}";
        Count((schedule?"schedule:":"slow:")+signature);
        string? last=schedule?lastSchedule:lastSlow;
        if((last!=signature||w.Tick%900==0)&&emitted<400)
        {
            emitted++;Note("CENSUS",new{tick=w.Tick,phase=schedule?"Schedule":"SlowWorld",hour=w.Hour,actor=who.ToString(),stock,task=task.ToString(),
                runningRow=c.Running?.Row.ToString(),runningSource=c.Running?.Source.ToString(),runningTick=c.Running?.Tick,goal=c.Ai?.Goal?.Task.Type.ToString(),
                step=c.Ai?.Step.ToString(),priority=c.Ai?.Goal?.Task.Priority.ToString(),behaviour=c.Ai?.Behaviour.ToString(),duty=c.Ai?.Duty?.Task.Type.ToString(),held=c.InSomething.ToString(),
                identity,home,package,unassigned,free,healthy,combatSafe,noOrders,inventory,surface,canLeaveBed,nativeHolds,weighs,eligible,strict,patrol,failures,
                hungry=c.Medical?.Hunger,bleeding=c.Medical?.Bleeding,standing=c.Medical?.Standing,operating=c.Operating,
                at=new{hot.Position.X,hot.Position.Y,hot.Position.Z},homeDistance=Vector3.Distance(hot.Position,s.Home.Position),donorDistance=Vector3.Distance(hot.Position,s.Donor.Position),
                interior=w.Walkability.InteriorNear(hot.Position,1),meshPending=w.Walkability.AwaitsMesh(hot.Position.X,hot.Position.Z)});
        }
        if(schedule)lastSchedule=signature;else lastSlow=signature;
    }
    public void Schedule(World w)=>Sample(w,true);
    public void SlowWorld(World w)=>Sample(w,false);
    public float Desire(in ModGoalAsk ask)
    {
        if(Volatile.Read(ref finished)||ask.Type!=Goal||ask.Package!=Package||ask.Role!=AiRole.Leader||ask.PlayerSide)return 0;
        var stamp=Volatile.Read(ref published);
        Interlocked.Increment(ref askTotal);
        if(stamp is null||ask.Tick!=stamp.Tick||ask.Id!=stamp.Actor||ask.SquadId!=stamp.Squad||ask.Town!=stamp.Town||ask.Faction!=stamp.Owner)
        {Interlocked.Increment(ref askNoExactStamp);return 0;}
        bool sameTask=(CharacterTask)ask.Self.Task==stamp.Task&&ask.RunningRow==stamp.Row;
        if(!sameTask)Interlocked.Increment(ref askStateChanged);
        if(sameTask&&stamp.StrictIdle)Interlocked.Increment(ref askStrict);
        if(sameTask&&stamp.PatrolCandidate)Interlocked.Increment(ref askPatrol);
        string key=$"{(CharacterTask)ask.Self.Task}|{ask.RunningRow}|goal={stamp.Goal}|behaviour={stamp.Behaviour}|source={stamp.Source}|held={stamp.Held}|priority={stamp.Priority}|nativeHolds={stamp.NativeHolds}|sameTask={sameTask}|strict={stamp.StrictIdle}|patrol={stamp.PatrolCandidate}|failures={stamp.Failures}";
        asks.AddOrUpdate(key,1,(_,v)=>v+1);return 0;
    }
    public bool Start(World w,in ModGoalStart ask){Interlocked.Increment(ref unexpected);return false;}
    public void End(World w,int slot,CharacterId id,TaskType type,ModGoalEnd why){Interlocked.Increment(ref unexpected);}
    void Finish(World w,string reason)
    {
        finished=true;Volatile.Write(ref published,null);
        Note("END",new{tick=w.Tick,reason,readOnly=true,startsPermitted=false,unexpected,virgin,stockNoted,minerWitness=minerWitnessed,porter=porterWitness.ToString(),sourceSamples,maxStock,
          sceneFailures,minerFailures,uniqueFailures,strictSchedule,strictSlow,aligned30,patrolSchedule,patrolSlow,askTotal,askStrict,askPatrol,askNoExactStamp,askStateChanged,
          census=census.OrderByDescending(x=>x.Value).Select(x=>new{state=x.Key,count=x.Value}).ToArray(),asks=asks.OrderByDescending(x=>x.Value).Select(x=>new{state=x.Key,count=x.Value}).ToArray(),
          pass=reason=="bounded-census-complete"&&virgin&&stockNoted&&sourceSamples>0&&unexpected==0,admission=false,walked=false,custody=false});
    }
}
