using System;
using System.Linq;
using System.Diagnostics;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Navigation;
using Meitou.Simulation.Population;

namespace LebProducerDiscovery052;

// Only detached native route queries. No TaskStart.Walk, movement order,
// position mutation or token. Actual live held actor must remain stationary.
internal sealed class ProspectiveRoutes(Action<string> log):IDisposable
{
    delegate Vector3 MarkerRead(AiSystem ai,World w,TownBuilding b,Vector3 from);
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? Bind<T>(Type owner,string name,BindingFlags flags,Type ret,params Type[] args) where T:Delegate
    {
        var m=owner.GetMethod(name,flags,null,args,null);
        if(m is null||m.DeclaringType!=owner||m.ReturnType!=ret)return null;
        try{return m.CreateDelegate<T>();}
        catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly MarkerRead? marker=Bind<MarkerRead>(typeof(AiSystem),"WorkMarker",BindingFlags.Instance|BindingFlags.NonPublic,
        typeof(Vector3),typeof(World),typeof(TownBuilding),typeof(Vector3));
    static readonly AtWork? contact=Bind<AtWork>(typeof(AiSystem),"AtWorkplace",BindingFlags.Instance|BindingFlags.NonPublic,
        typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    static readonly Func<GameDatabase,GameRecord,UseNode[]?>? nodes=Bind<Func<GameDatabase,GameRecord,UseNode[]?>>(
        typeof(FixtureRegistry),"UseNodes",BindingFlags.Static|BindingFlags.NonPublic,typeof(UseNode[]),typeof(GameDatabase),typeof(GameRecord));
    static readonly Func<GameDatabase,GameRecord,string[]?>? ids=Bind<Func<GameDatabase,GameRecord,string[]?>>(
        typeof(FixtureRegistry),"UseNodeIds",BindingFlags.Static|BindingFlags.NonPublic,typeof(string[]),typeof(GameDatabase),typeof(GameRecord));
    static Func<PathResult,bool>? BindDeadEnd()
    {
        var getter=typeof(PathResult).GetProperty("IsDeadEnd",BindingFlags.Instance|BindingFlags.NonPublic)?.GetMethod;
        if(getter is null||getter.DeclaringType!=typeof(PathResult)||getter.ReturnType!=typeof(bool)||getter.IsStatic)return null;
        try{return getter.CreateDelegate<Func<PathResult,bool>>();}catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly Func<PathResult,bool>? deadEnd=BindDeadEnd();
    static NavmeshWalkability? Nav(IWalkability walk)
    {
        if(walk is NavmeshWalkability direct)return direct;
        var type=walk.GetType();
        if(type.FullName!="Meitou.Simulation.Navigation.NavAdapter"||type.Assembly!=typeof(AiSystem).Assembly)return null;
        var m=type.GetProperty("Navmesh",BindingFlags.Instance|BindingFlags.NonPublic);
        return m?.PropertyType==typeof(NavmeshWalkability)&&m.SetMethod is null?m.GetValue(walk) as NavmeshWalkability:null;
    }
    internal enum Stage { None,AwaitDonor,AwaitRecipient,Complete,Refused }
    internal Stage State{get;private set;}
    internal string Reason{get;private set;}="not-started";
    PathService? paths;
    CharacterId actor;
    TownBuilding? source,destination;
    IWalkability? walk;NavmeshWalkability? nav;object? mesh;int doors;
    Vector3 origin,donorPoint,recipientPoint;
    NativeNodeSelection.Selected? donorNode,recipientNode;
    long sent,request; readonly Stopwatch queryClock=new(); float pathLength; string queryFailure="native-path-incomplete"; TownSite? town;
    public void Dispose(){paths?.Dispose();paths=null;}
    bool Stop(string why){Reason=why;State=Stage.Refused;Dispose();return false;}
    bool Exterior(World w,Vector3 at)
    {
        if(!ApproachGate.Finite(at))return false;
        var z=WorldLayout.ZoneOf(at.X,at.Z);
        return z.ToString()=="44.11"&&town is not null&&w.SystemOf<PopulationSystem>()?.Data is {} pop&&pop.TownAt(at)==town.Index&&at.Y>WorldWater.Height&&w.Walkability.TerrainHeight(at.X,at.Z)>WorldWater.Height&&w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&
            !w.Walkability.AwaitsMesh(at.X,at.Z)&&string.IsNullOrEmpty(w.Walkability.InteriorNear(at,4));
    }
    bool Surface(World w,Vector3 at)=>Exterior(w,at)&&w.Walkability.IsWalkable(at.X,at.Z,at.Y)&&w.Walkability.IsOnSurface(at.X,at.Z,at.Y);
    bool Stand(World w,Vector3 p)=>Surface(w,p)&&w.Walkability.TryStand(p.X,p.Z,p.Y,out var y)&&MathF.Abs(y-p.Y)<=1;
    static readonly JsonSerializerOptions Trace=new(){NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals,IncludeFields=true};
    NativeNodeSelection.Selected? Select(World w,GameDatabase db,AiSystem ai,TownBuilding b,CharacterHot actor,Vector3 from,bool report,bool preview=false)
    {
        if(marker is null||contact is null||nodes is null||ids is null||db.Find(b.BuildingId) is not {} record)return null;
        var authored=nodes(db,record)??[];var names=ids(db,record)??[];
        if(authored.Length!=names.Length||authored.Length is <1 or >64)return null;
        var original=marker(ai,w,b,from);var turn=SimRotation.AroundY(b.Yaw);
        var candidates=authored.Select((n,i)=>{
            var raw=b.Position+Vector3.Transform(n.At,turn);
            bool exterior=Exterior(w,raw),walkable=ApproachGate.Finite(raw)&&w.Walkability.IsWalkable(raw.X,raw.Z),
                onSurface=ApproachGate.Finite(raw)&&w.Walkability.IsOnSurface(raw.X,raw.Z,raw.Y);
            Vector3? floor=ApproachGate.Finite(raw)?w.Walkability.FloorNear(raw.X,raw.Z,raw.Y,8):null;
            bool floorExterior=false,floorWalkable=false,floorSurface=false,stood=false,atWork=false;
            float standDelta=float.NaN;Vector3? selected=null;
            if(floor is {} p&&ApproachGate.Finite(p))
            {
                floorExterior=Exterior(w,p);floorWalkable=w.Walkability.IsWalkable(p.X,p.Z);
                floorSurface=w.Walkability.IsOnSurface(p.X,p.Z,p.Y);stood=w.Walkability.TryStand(p.X,p.Z,p.Y,out var y);standDelta=MathF.Abs(y-p.Y);
                // Detached actual native marker recomputation selects the candidate itself;
                // native actor remains at original live position.
                var copy=actor;copy.Position=p;copy.Velocity=Vector3.Zero;copy.Task=(byte)CharacterTask.Idle;
                selected=marker(ai,w,b,p);atWork=contact(ai,w,in copy,b);
            }
            return new NativeNodeSelection.Node(i,names[i],raw,floor,selected,exterior,walkable,onSurface,
                floorExterior,floorWalkable,floorSurface,stood,standDelta,atWork);
        }).ToArray();
        var inspection=NativeNodeSelection.Inspect(b.Position,original,from,candidates,true);
        var result=inspection.Selected;
        if(report)log((preview?"PORTERCITYWAIT052_PREVIEW ":"PORTERCITYWAIT052_NODE_DETAIL ")+JsonSerializer.Serialize(new{tick=w.Tick,site=b.Key,record=b.BuildingId,from,original,candidates,
            chosen=result?.Node.Index,originalIndex=inspection.OriginalIndex,globalReject=inspection.GlobalReject,rejections=inspection.Candidates.Select(q=>new{q.Index,q.Id,flags=(int)q.Flags,reason=q.Flags.ToString(),q.Snap,q.OriginDistance,q.NativeMarkerDelta}),alternate=result?.Alternative,snap=result?.Snap,readOnly=true},Trace));
        return result;
    }
    // Before the one native offer, only a local actual idle actor may qualify.
    // No path or native job is started here. The exact same candidate selection
    // and unchanged 500/600 caps are re-proven after actual chooser Hold.
    internal bool Preview(World w,CharacterId who,int slot,CharacterCold cold,TownBuilding donor,TownBuilding recipient,TownSite exactTown,bool report)
    {
        town=exactTown;
        if(!w.Characters.TryResolveNext(who,out int actual)||actual!=slot||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle||
           w.SystemOf<AiSystem>() is not {} ai||w.SystemOf<PopulationSystem>()?.Data.Db is not {} db||
           Nav(w.Walkability) is null||!Stand(w,w.Characters.Next[slot].Position))return false;
        var at=w.Characters.Next[slot].Position;
        var first=Select(w,db,ai,donor,w.Characters.Next[slot],at,report,true);
        if(first is null)return false;
        return Select(w,db,ai,recipient,w.Characters.Next[slot],first.Node.Floor!.Value,report,true) is not null;
    }
    // Exact per-field stamp checks are recorded for every refusal and bounded pending sample.
    bool Submit(World w,CharacterCold c,Vector3 from,Vector3 to)
    {
        if(paths is null)return false;
        request=paths.Submit(actor,PathService.NpcOwner,from,to,CombatSteering.Radius(c),WaterCost.Of(c),c.RoadPreference);
        sent=w.Tick;queryClock.Restart();queryFailure="native-path-incomplete";
        log("PORTERCITYWAIT052_SUBMIT "+JsonSerializer.Serialize(new{tick=w.Tick,request,actor=actor.ToString(),leg=State==Stage.AwaitDonor?2:1,from,to,pending=paths.Pending,submitted=paths.Submitted,skipped=paths.Skipped},Trace));return true;
    }
    bool NativePath(World w,Vector3 from,Vector3 to,out bool pending)
    {
        pending=false;var answers=paths!.Drain();
        // A worker enqueues before it decrements Pending. Redrain after zero closes that race.
        if(answers.Count==0&&paths.Pending==0)answers=paths.Drain();
        if(answers.Count==0){if(paths.Pending!=1){queryFailure="native-request-no-answer-or-pending";return false;}pending=true;return true;}
        if(answers is not [var answer]||answer.Id!=request||answer.Character!=actor||deadEnd is null){queryFailure="native-path-answer-id-or-actor-mismatch";return false;}
        var p=answer.Path;
        bool ok=CityRouteGate.Exact(new(p.Found,p.Unreachable,p.IsProvisional,deadEnd(p),p.Exact,p.Points),from,to,q=>Surface(w,q),out pathLength);
        log("PORTERCITYWAIT052_PATH_DETAIL "+JsonSerializer.Serialize(new{tick=w.Tick,actor=actor.ToString(),leg=State==Stage.AwaitDonor?1:2,from,to,points=p.Points,found=p.Found,unreachable=p.Unreachable,provisional=p.IsProvisional,deadEnd=deadEnd(p),exact=p.Exact,length=pathLength,request,sent,age=w.Tick-sent,wallMs=queryClock.Elapsed.TotalMilliseconds,withinCity=ok,town=town?.InstanceId,radius=town?.Town.Radius,endpointMax=CityRouteGate.EndpointMax,routeMax=CityRouteGate.RouteMax,readOnly=true},Trace));
        return ok;
    }
    internal bool Pulse(World w,CharacterId who,int slot,CharacterCold cold,TownBuilding donor,TownBuilding recipient,TownSite exactTown,long expiry)
    {
        if(State is Stage.Complete or Stage.Refused)return State==Stage.Complete;
        if(!ReferenceEquals(town,exactTown))return Stop("exact-town-identity-changed");
        if(w.Tick>=expiry||!ModGoals.Holds(w,slot,PorterDualCityWait.Goal)||!w.Characters.TryResolveNext(who,out int actual)||actual!=slot||
           w.SystemOf<AiSystem>() is not {} ai||w.SystemOf<PopulationSystem>()?.Data.Db is not {} db||
           cold.Running is not {Row:PorterDualCityWait.Goal,Source:TaskSource.Goal}||
           w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle)return Stop("native-held-idle-or-expiry");
        var at=w.Characters.Next[slot].Position;
        if(!Stand(w,at))return Stop("actual-actor-nav-surface-lost");
        if(State==Stage.None)
        {
            if(Nav(w.Walkability) is not {} n)return Stop("native-nav-unavailable");
            var first=Select(w,db,ai,donor,w.Characters.Next[slot],at,true);
            if(first is null)return Stop("no-authoritative-donor-node-floor");
            var second=Select(w,db,ai,recipient,w.Characters.Next[slot],first.Node.Floor!.Value,true);
            if(second is null)return Stop("no-authoritative-recipient-node-floor");
            actor=who;source=donor;destination=recipient;origin=at;donorPoint=first.Node.Floor!.Value;recipientPoint=second.Node.Floor!.Value;
            donorNode=first;recipientNode=second;walk=w.Walkability;nav=n;mesh=n.World;doors=n.Doors.Version;
            log(FormattableString.Invariant($"PORTERCITYWAIT052_NODE tick={w.Tick} actor={actor} site={donor.Key} original={first.OriginalIndex} chosen={first.Node.Index} snap={first.Snap:R} alternate={first.Alternative} detachedNativeContact=True readOnly=True"));
            log(FormattableString.Invariant($"PORTERCITYWAIT052_NODE tick={w.Tick} actor={actor} site={recipient.Key} original={second.OriginalIndex} chosen={second.Node.Index} snap={second.Snap:R} alternate={second.Alternative} detachedNativeContact=True readOnly=True"));
            paths=new PathService(w.Walkability,synchronous:false);Submit(w,cold,origin,donorPoint);
            State=Stage.AwaitDonor;return true;
        }
        var actualNav=Nav(w.Walkability);float drift=Vector3.Distance(at,origin);long age=w.Tick-sent;double wallMs=queryClock.Elapsed.TotalMilliseconds;
        bool sameActor=who==actor,sameSource=ReferenceEquals(source,donor),sameDestination=ReferenceEquals(destination,recipient),
             sameWalk=ReferenceEquals(w.Walkability,walk),sameNav=nav is not null&&ReferenceEquals(actualNav,nav),
             sameMesh=nav is not null&&ReferenceEquals(nav.World,mesh),sameDoors=nav is not null&&nav.Doors.Version==doors;
        var reject=QueryWaitGate.Check(sameActor,sameSource,sameDestination,sameWalk,sameNav,sameMesh,sameDoors,drift,age,wallMs,
            request,paths!.Submitted,paths.Skipped,paths.Pending);
        if(reject!=QueryWaitGate.Reject.None||age is 1 or 30 or 31 or 60 or 90 or 120 or 150 or 180)
            log("PORTERCITYWAIT052_PENDING "+JsonSerializer.Serialize(new{tick=w.Tick,request,age,wallMs,actor=actor.ToString(),sameActor,sameSource,sameDestination,sameWalk,sameNav,sameMesh,sameDoors,drift,pending=paths.Pending,submitted=paths.Submitted,skipped=paths.Skipped,reject=(int)reject,reason=reject.ToString()},Trace));
        if(reject!=QueryWaitGate.Reject.None)return Stop("native-city-path-wait-"+reject);
        // Re-evaluate the exact native node and prospective stance at each result;
        // never switch endpoints after submitting a route.
        if(Select(w,db,ai,donor,w.Characters.Next[slot],at,false) is not {} one||Select(w,db,ai,recipient,w.Characters.Next[slot],donorPoint,false) is not {} two||
            one!=donorNode||two!=recipientNode)return Stop("native-node-or-floor-changed");
        if(State==Stage.AwaitDonor)
        {
            if(!NativePath(w,origin,donorPoint,out bool wait))return Stop("donor-"+queryFailure);
            if(wait)return true;
            log($"PORTERCITYWAIT052_LEG tick={w.Tick} actor={actor} leg=1 complete=True exact=True walked=False");
            Submit(w,cold,donorPoint,recipientPoint);State=Stage.AwaitRecipient;return true;
        }
        if(State==Stage.AwaitRecipient)
        {
            if(!NativePath(w,donorPoint,recipientPoint,out bool wait))return Stop("recipient-"+queryFailure);
            if(wait)return true;
            log($"PORTERCITYWAIT052_LEG tick={w.Tick} actor={actor} leg=2 complete=True exact=True walked=False");
            State=Stage.Complete;Reason="native-authored-node-two-leg-plan-only";Dispose();return true;
        }
        return Stop("unknown-phase");
    }
}
