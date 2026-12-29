using System;
using System.Linq;
using System.Reflection;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Navigation;
using Meitou.Simulation.Population;

namespace LebProducerDiscovery052;

// Exact typed native read-only evidence. Does not select a different marker,
// set a door, mutate actor, request movement, or change any original gate.
internal static class ApproachDiagnostics
{
    delegate float Range(AiSystem ai,TownBuilding b);
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? Bind<T>(Type owner,string name,BindingFlags flags,Type ret,params Type[] args) where T:Delegate
    {
        var m=owner.GetMethod(name,flags,null,args,null);
        if(m is null||m.DeclaringType!=owner||m.ReturnType!=ret)return null;
        try{return m.CreateDelegate<T>();}
        catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly Func<GameDatabase,GameRecord,UseNode[]?>? Nodes=Bind<Func<GameDatabase,GameRecord,UseNode[]?>>(
        typeof(FixtureRegistry),"UseNodes",BindingFlags.Static|BindingFlags.NonPublic,typeof(UseNode[]),typeof(GameDatabase),typeof(GameRecord));
    static readonly Func<GameDatabase,GameRecord,string[]?>? Ids=Bind<Func<GameDatabase,GameRecord,string[]?>>(
        typeof(FixtureRegistry),"UseNodeIds",BindingFlags.Static|BindingFlags.NonPublic,typeof(string[]),typeof(GameDatabase),typeof(GameRecord));
    static readonly Range? WorkRange=Bind<Range>(typeof(AiSystem),"WorkRangeOf",BindingFlags.Instance|BindingFlags.NonPublic,typeof(float),typeof(TownBuilding));
    static readonly AtWork? Contact=Bind<AtWork>(typeof(AiSystem),"AtWorkplace",BindingFlags.Instance|BindingFlags.NonPublic,
        typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    static object Vec(Vector3 v)=>new{v.X,v.Y,v.Z};
    static readonly JsonSerializerOptions Trace=new(){NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals};
    static object Surface(World w,Vector3 at)
    {
        if(!ApproachGate.Finite(at))return new{at=Vec(at),finite=false};
        var z=WorldLayout.ZoneOf(at.X,at.Z);bool stand=w.Walkability.TryStand(at.X,at.Z,at.Y,out var y);
        return new{at=Vec(at),finite=true,zone=z.ToString(),active=w.ActiveZones?.Contains(z),loaded=w.LoadedZones?.Contains(z),
            requested=w.RequestedZones?.Contains(z),awaitMesh=w.Walkability.AwaitsMesh(at.X,at.Z),
            interior=w.Walkability.InteriorNear(at,4),walkable=w.Walkability.IsWalkable(at.X,at.Z),
            onSurface=w.Walkability.IsOnSurface(at.X,at.Z,at.Y),tryStand=stand,standY=stand?(float?)y:null,standDelta=stand?(float?)MathF.Abs(y-at.Y):null};
    }
    internal static string Describe(World w,AiSystem ai,LockSystem locks,CharacterId who,int slot,CharacterCold cold,TownBuilding b,
        Vector3 raw,Vector3? qualified,NavmeshWalkability? nav,bool originalInitialGateQualified)
    {
        var actor=w.Characters.Next[slot];
        var db=w.SystemOf<PopulationSystem>()?.Data.Db;
        UseNode[]? nodes=null;string[]? ids=null;
        bool decoded=Nodes is not null&&Ids is not null&&db?.Find(b.BuildingId) is {} record;
        if(decoded&&db!.Find(b.BuildingId) is {} native){nodes=Nodes!(db,native)??[];ids=Ids!(db,native)??[];}
        bool stable=decoded&&nodes!.Length==ids!.Length&&nodes.Length<=64;
        var turn=SimRotation.AroundY(b.Yaw);
        var all=stable?nodes!.Select((n,i)=>(n,i,at:b.Position+Vector3.Transform(n.At,turn))).ToArray():[];
        var matched=all.Where(n=>ApproachGate.Finite(raw)&&ApproachGate.Finite(n.at)&&Vector3.Distance(raw,n.at)<.01f).Select(n=>n.i).ToArray();
        Vector3? floor=ApproachGate.Finite(raw)?w.Walkability.FloorNear(raw.X,raw.Z,raw.Y,8):null;
        float? snap=floor is {} f&&ApproachGate.Finite(f)?Vector3.Distance(raw,f):null;
        float? distance=floor is {} g&&ApproachGate.Finite(g)?Vector3.Distance(actor.Position,g):null;
        bool? prospective=null,canLeave=null;
        if(floor is {} p&&ApproachGate.Finite(p))
        {
            var copy=actor;copy.Position=p;copy.Velocity=Vector3.Zero;copy.Task=(byte)CharacterTask.Idle;
            prospective=Contact?.Invoke(ai,w,in copy,b);canLeave=locks.CanLeave(w,slot,new(p.X,p.Z));
        }
        bool center=ApproachGate.Finite(raw)&&Vector3.Distance(raw,b.Position)<.01f;
        return "PORTERAPPROACH052_DETAIL "+JsonSerializer.Serialize(new{tick=w.Tick,actor=who.ToString(),site=b.Key,record=b.BuildingId,
            actualTask=((CharacterTask)actor.Task).ToString(),idle=actor.Task==(byte)CharacterTask.Idle,
            runningRow=cold.Running?.Row.ToString(),runningSource=cold.Running?.Source.ToString(),runningTick=cold.Running?.Tick,
            chooserGoal=cold.Ai?.Goal?.Task.Type.ToString(),nativeHeld=ModGoals.Holds(w,slot,PorterDualApproach.Goal),
            ownIdleProvenance=cold.Running is {Row:PorterDualApproach.Goal,Source:TaskSource.Goal}&&actor.Task==(byte)CharacterTask.Idle,
            actualPosition=Vec(actor.Position),actualVelocity=Vec(actor.Velocity),actorSurface=Surface(w,actor.Position),
            nativeNavType=w.Walkability.GetType().FullName,nativeNavAvailable=nav is not null,nativeMeshAvailable=nav?.World is not null,doors=nav?.Doors.Version,
            center=Vec(b.Position),raw=Vec(raw),rawFinite=ApproachGate.Finite(raw),rawIsCenter=center,
            nativeRange=WorkRange?.Invoke(ai,b),nativeNodeDecoderVerified=stable,nodeCount=stable?nodes!.Length:(int?)null,nodeIndices=matched,
            nodeDetails=all.Select(n=>new{index=n.i,id=ids![n.i],local=Vec(n.n.At),world=Vec(n.at),surface=Surface(w,n.at)}),
            rawSurface=Surface(w,raw),floor=floor.HasValue?Surface(w,floor.Value):null,floorOffset=snap,actorDistanceToFloor=distance,
            nativeActualContact=Contact?.Invoke(ai,w,in actor,b),hypotheticalDetachedContact=prospective,nativeCanLeaveClassifier=canLeave,
            originalWorkPointQualified=qualified.HasValue,originalInitialGateQualified,originalGateUnchanged=true,diagnosticOnly=true},Trace);
    }
}
