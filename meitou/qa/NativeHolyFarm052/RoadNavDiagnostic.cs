using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;

public sealed partial class NativeHolyFarm052
{
    /// Planning only, no orders/focus changes or calls to build/request a mesh.
    sealed partial class RoadNavDiagnostic(Action<string> log,FocusRelay? prewarm):ITickSystem,IWorldReady
    {
        static readonly Vector2 Anchor=new(-33754,-27719), Goal=new(-33610,-26714);
        // Local planning probes, not previously travelled points. Every candidate
        // must independently resolve a native outdoor surface and both path legs.
        static readonly (string Tag,Vector2 Point)[] Detours=[
            ("west-near",new(-33855,-27470)),("east-near",new(-33645,-27470)),
            ("west-mid",new(-33860,-27215)),("east-mid",new(-33500,-27215)),
            ("west-far",new(-33770,-27050)),("east-far",new(-33490,-27050))
        ];
        bool enabled,closed;
        long next;
        int visits;
        Vector3? last;
        CharacterId actor=CharacterId.None;
        static Vector2 Flat(Vector3 v)=>new(v.X,v.Z);
        static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
        static object Pt(Vector3 v)=>new{x=v.X,y=v.Y,z=v.Z};
        static object Xz(Vector2 v)=>new{x=v.X,z=v.Y};
        void Row<T>(string phase,T data)=>log("HOLY_FARM052_ROAD_NAV_"+phase+" "+Json(data));
        public void Ready(World w,bool fromSave)=>enabled=!fromSave&&w.Start.SaveFolder is null;

        sealed record Leg(bool Ready,bool Found,bool Unreachable,bool Provisional,int ExactPoints,int Points,
            float? Residual,float? Span,bool Accepted);

        public void SlowWorld(World w)
        {
            if(!enabled||closed||w.Tick<next||w.Start.SaveFolder is not null||w.Settings.Server is not null||
               w.Players.Seats.Count!=1||w.Characters.Phase!=TablePhase.SlowWorld)return;
            next=w.Tick+300;
            var c=w.Characters;
            if(Enumerable.Range(0,c.HighWater).Where(i=>c.Cold(i) is {IsPlayer:true,Medical:{Dead:false}})
                 .Take(2).ToArray() is not [int slot]||
                c.Cold(slot) is not {IsPlayer:true,InCombat:false,Fleeing:false,IsImprisoned:false,
                    Medical:{Dead:false,Incapacitated:false}} person||
                !person.Carrying.IsNone||!person.CarriedBy.IsNone||!c.IsAlive(c.IdOf(slot))||
                w.Players.Seats[0].Selection.Distinct().ToArray() is not [{ } selected]||selected!=c.IdOf(slot))
            {last=null;if(prewarm is not null)LostRoadPlayer(w);return;}
            var player=c.Next[slot].Position;
            if(!Finite(player)||Vector2.DistanceSquared(Flat(player),Anchor)>60*60)
            {last=null;if(prewarm is not null)LostRoadPlayer(w);return;}
            bool still=actor==selected&&last is {} old&&Vector3.DistanceSquared(old,player)<=9;
            last=player;actor=selected;
            if(!still)return;
            if(prewarm is not null&&!PrewarmStep(w,player,selected))return;
            visits++;
            next=w.Tick+600;
            var walk=w.Walkability;
            bool ZoneReady(Vector3 v)
            {
                var zone=WorldLayout.ZoneOf(v.X,v.Z);
                return w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
                   w.RequestedZones?.Contains(zone)==true;
            }
            bool Ready(Vector3 v)=>Finite(v)&&ZoneReady(v)&&!walk.AwaitsMesh(v.X,v.Z)&&
                walk.IsOnSurface(v.X,v.Z,v.Y)&&walk.InteriorNear(v,1f) is null;
            object ZoneState(Vector2 q)
            {
                var zone=WorldLayout.ZoneOf(q.X,q.Y);
                return new{zone=zone.ToString(),active=w.ActiveZones?.Contains(zone),loaded=w.LoadedZones?.Contains(zone),
                    requested=w.RequestedZones?.Contains(zone),meshPending=walk.AwaitsMesh(q.X,q.Y)};
            }
            Vector3? Floor(Vector2 q)
            {
                if(walk.AwaitsMesh(q.X,q.Y))return null;
                float terrain=walk.TerrainHeight(q.X,q.Y);
                if(!float.IsFinite(terrain)||walk.FloorNear(q.X,q.Y,terrain,18f) is not {} v||
                    MathF.Abs(v.Y-terrain)>16||Vector2.DistanceSquared(Flat(v),q)>2*2||!Ready(v))return null;
                return v;
            }
            Leg Probe(Vector3? start,Vector3? goal)
            {
                if(start is not {} a||goal is not {} b||!Ready(a)||!Ready(b))
                    return new(false,false,false,false,0,0,null,null,false);
                var native=walk.FindPath(a,b);
                var points=native.Points;
                bool finite=points.Count is >0 and <=96&&points.All(Finite);
                float? residual=finite?Vector3.Distance(points[^1],b):null;
                float? span=null;
                if(finite)
                {
                    float d=0;
                    var prev=a;
                    foreach(var point in points){d+=Vector3.Distance(point,prev);prev=point;}
                    if(float.IsFinite(d))span=d;
                }
                bool accept=native.Found&&!native.Unreachable&&!native.IsProvisional&&native.Exact>=points.Count&&
                    residual<=15&&span<=2800;
                return new(true,native.Found,native.Unreachable,native.IsProvisional,native.Exact,
                        points.Count,residual,span,accept);
            }

            var goal=Floor(Goal);
            var direct=Probe(player,goal);
            Row("START",new{visit=visits,tick=w.Tick,actor=actor.ToString(),player=Pt(player),playerReady=Ready(player),
                nativeTask=person.Running?.Row.ToString(),goal=Xz(Goal),goalFloor=goal.HasValue?Pt(goal.Value):null,
                playerZone=ZoneState(Flat(player)),goalZone=ZoneState(Goal),direct});
            int accepted=0;
            foreach(var (label,xz) in Detours)
            {
                var via=Floor(xz);
                var first=Probe(player,via);
                var second=first.Accepted?Probe(via,goal):null;
                bool both=first.Accepted&&second?.Accepted==true;
                if(both)accepted++;
                Row("OPTION",new{visit=visits,tick=w.Tick,tag=label,via=Xz(xz),floor=via.HasValue?Pt(via.Value):null,
                    viaZone=ZoneState(xz),first,second,attestedPlan=both,walked=false});
            }
            if(accepted>0||visits>=3)
            {
                if(prewarm is not null&&prewarmSent)
                {
                    planAccepted=accepted;
                    NeedRoadReturn(w,"bounded native path survey completed");
                }
                else closed=true;
                Row("END",new{visits,tick=w.Tick,accepted,directOnly=direct.Accepted&&accepted==0,
                    reason=accepted>0?"native two-leg planning candidate exists":"no exact ready two-leg native route witnessed",
                    addsOrders=false,walked=false,unloadedNotTested=true});
            }
        }
    }
}
