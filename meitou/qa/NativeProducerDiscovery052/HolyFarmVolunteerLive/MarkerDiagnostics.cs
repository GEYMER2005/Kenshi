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

namespace LebProducerDiscovery052;

// Diagnostic-only typed native readers. No mutation, change of contact threshold,
// route selection or fallback promotion. Prospective contact uses a detached copy.
internal static class MarkerDiagnostics
{
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? Native<T>(Type owner,string name,BindingFlags flags,Type ret,params Type[] args) where T:Delegate
    {
        var m=owner.GetMethod(name,flags,null,args,null);
        if(m is null||m.DeclaringType!=owner||m.ReturnType!=ret)return null;
        try{return m.CreateDelegate<T>();}
        catch(ArgumentException){return null;}
        catch(MethodAccessException){return null;}
    }
    static readonly Func<GameDatabase,GameRecord,UseNode[]?>? Nodes=Native<Func<GameDatabase,GameRecord,UseNode[]?>>(
        typeof(FixtureRegistry),"UseNodes",BindingFlags.Static|BindingFlags.NonPublic,typeof(UseNode[]),typeof(GameDatabase),typeof(GameRecord));
    static readonly Func<GameDatabase,GameRecord,string[]?>? Ids=Native<Func<GameDatabase,GameRecord,string[]?>>(
        typeof(FixtureRegistry),"UseNodeIds",BindingFlags.Static|BindingFlags.NonPublic,typeof(string[]),typeof(GameDatabase),typeof(GameRecord));
    static readonly AtWork? Contact=Native<AtWork>(typeof(AiSystem),"AtWorkplace",BindingFlags.Instance|BindingFlags.NonPublic,
        typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    static object Vec(Vector3 v)=>new{v.X,v.Y,v.Z};
    static readonly JsonSerializerOptions Trace=new(){NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals};
    static object Surface(World w,Vector3 at)
    {
        if(!Finite(at))return new{at=Vec(at),finite=false};
        var z=WorldLayout.ZoneOf(at.X,at.Z);
        bool stand=w.Walkability.TryStand(at.X,at.Z,at.Y,out var y);
        return new{at=Vec(at),finite=true,zone=z.ToString(),active=w.ActiveZones?.Contains(z),loaded=w.LoadedZones?.Contains(z),
            requested=w.RequestedZones?.Contains(z),awaitMesh=w.Walkability.AwaitsMesh(at.X,at.Z),
            interior=w.Walkability.InteriorNear(at,1),walkable=w.Walkability.IsWalkable(at.X,at.Z),
            onSurface=w.Walkability.IsOnSurface(at.X,at.Z,at.Y),tryStand=stand,standY=stand?(float?)y:null,standDelta=stand?(float?)MathF.Abs(y-at.Y):null};
    }
    internal static string Describe(World w,GameDatabase db,AiSystem ai,TownBuilding b,CharacterId actor,int slot,
        Vector3 from,Vector3 raw,float reach,Vector3? qualified,bool actualFirstLegOrigin)
    {
        if(Nodes is null||Ids is null||Contact is null||db.Find(b.BuildingId) is not {} record)
            return "HOLYVOL_MARKER052 accessor-refused site="+b.Key;
        var nodes=Nodes(db,record)??[];var ids=Ids(db,record)??[];
        if(nodes.Length!=ids.Length||nodes.Length>64)return "HOLYVOL_MARKER052 native-node-identity-refused site="+b.Key;
        var turn=SimRotation.AroundY(b.Yaw);
        var all=nodes.Select((n,i)=>(n,i,at:b.Position+Vector3.Transform(n.At,turn))).ToArray();
        var matched=all.Where(n=>Finite(raw)&&Finite(n.at)&&Vector3.Distance(raw,n.at)<.01f).Select(n=>n.i).ToArray();
        bool center=Finite(raw)&&Vector3.Distance(raw,b.Position)<.01f;
        var interpretation=nodes.Length==0&&center?"native-authored-no-use-node-center":
            center&&matched.Length==0?"native-multi-node-center-fallback-or-unresolved":
            matched.Length==1?"native-use-node-coincides-with-marker": "ambiguous-native-marker";
        Vector3? floor=Finite(raw)?w.Walkability.FloorNear(raw.X,raw.Z,raw.Y,8):null;
        var current=w.Characters.Next[slot];
        bool actualContact=Contact(ai,w,in current,b);
        bool? prospective=null;
        if(floor is {} f&&Finite(f))
        {
            // Geometry-only hypothetical at a native FloorNear result, never write back into world.
            var detached=current;detached.Position=f;detached.Velocity=Vector3.Zero;
            prospective=Contact(ai,w,in detached,b);
        }
        return "HOLYVOL_MARKER052 "+JsonSerializer.Serialize(new{tick=w.Tick,actor=actor.ToString(),site=b.Key,record=b.BuildingId,
            center=Vec(b.Position),raw=Vec(raw),reach,from=Vec(from),nativeLegOrigin=actualFirstLegOrigin,
            centerDistance=Finite(raw)?(float?)Vector3.Distance(raw,b.Position):null,nodeCount=nodes.Length,
            markerNodeIndices=matched,interpretation,rawSurface=Surface(w,raw),
            nodeDetails=all.Select(n=>new{index=n.i,id=ids[n.i],local=Vec(n.n.At),world=Vec(n.at),surface=Surface(w,n.at)}),
            floor=floor.HasValue?Surface(w,floor.Value):null,floorOffset=floor.HasValue?(float?)Vector3.Distance(raw,floor.Value):null,
            actorActualNativeAtWorkplace=actualContact,hypotheticalDetachedFloorAtWorkplace=prospective,
            strictOriginalMarkerQualified=qualified.HasValue,routeGateUnchanged=true,readOnly=true},Trace);
    }
}
