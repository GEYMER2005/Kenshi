using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Content;
using Meitou.Data.World;
using Meitou.Simulation;

public sealed partial class NativeHolyFarm052
{
    /// This probe emits native planning/arrival evidence only; runner separately
    /// owns normal selected-player movement. No native order or mesh request here.
    sealed class SouthRoad(Action<string> log,Vector3[] points,bool continuation=false)
    {
        const string Road="399-Newwworld";
        const int First=15, Last=40;
        const float Arrival=60;
        int index=continuation?27:First;
        internal bool CaptureCombat {get;set;}
        internal (World World,CharacterId Actor,long Tick,Vector3 Floor)? Interrupted {get;private set;}
        internal SouthRoad Branch()=>new(log,points,true);
        Vector3? plannedFloor;
        internal bool CanVerifyAbsence=>!closed&&!approved&&index>27;
        internal bool Closed=>closed;
        internal int ConfirmedThrough=>index-1;
        bool approved,closed;
        long lastTick,lastLog,startTick;
        CharacterId only=CharacterId.None;
        Vector3 lastPlayer, previousTarget;

        internal static SouthRoad? Open(Action<string> log,string game)
        {
            try
            {
                var world=WorldLevelData.LoadBaseGame(GameInstall.Open(game),false);
                var roads=world.Roads().Where(r=>r.StringId==Road).Take(2).ToArray();
                if(roads is not [{Start:3053,End:3303} road]||road.Points.Count!=Last+1||
                   road.Points.Skip(First).Any(p=>!Finite(p))||
                   !Close(road.Points[First],new(-34726.23f,0,-30405.81f),1)||
                   !Close(road.Points[Last],new(-34000.38f,0,-41144.37f),1))return null;
                return new(log,road.Points.ToArray());
            }
            catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException)
            {log("HOLY_FARM052_SOUTH_REFUSED "+e.GetType().Name);return null;}
        }

        static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
        static Vector2 Flat(Vector3 v)=>new(v.X,v.Z);
        static bool Close(Vector3 a,Vector3 b,float radius)=>Vector2.DistanceSquared(Flat(a),Flat(b))<=radius*radius;
        static object Pt(Vector3 v)=>new{x=v.X,y=v.Y,z=v.Z};
        void Row<T>(string phase,T data)=>log((continuation?"HOLY_FARM052_POST_COMBAT_":"HOLY_FARM052_SOUTH_")+phase+" "+Json(data));
        void End(World w,string reason)
        {
            closed=true;
            Row("END",new{tick=w.Tick,road=Road,index,reason,pass=false,writes=false});
        }
        internal void Tick(World w,CharacterId playerId,Vector3 at,ZoneCoordinate farm)
        {
            if(closed)return;
            if(only.IsNone)
            {
                only=playerId;previousTarget=at;lastPlayer=at;startTick=w.Tick;
                Row("BEGIN",new{tick=w.Tick,road=Road,start=3053,end=3303,first=index,last=Last,actor=only.ToString(),player=Pt(at)});
            }
            if(CaptureCombat&&!continuation&&approved&&index==26&&plannedFloor is {} exactFloor&&only==playerId&&
               w.Characters.TryResolveNext(only,out int interruptedSlot)&&w.Characters.IsAlive(only)&&
               w.Characters.Cold(interruptedSlot) is {IsPlayer:true,InCombat:true,Fleeing:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false}}&&w.Players.Seats[0].Selection.Distinct().ToArray() is [{ } selectedActor]&&
               selectedActor==only&&Close(at,exactFloor,60))
            {
                Interrupted=(w,only,w.Tick,exactFloor);
                Row("COMBAT_STOP",new{tick=w.Tick,road=Road,index,actor=only.ToString(),floor=Pt(exactFloor),
                    confirmedThrough=25,didNotAdvance=true,writes=false});
                End(w,"sole selected player changed, ineligible or route budget expired");
                return;
            }
            if(only!=playerId||w.Tick-startTick>(continuation?48000:95000)||
               !w.Characters.TryResolveNext(only,out int slot)||!w.Characters.IsAlive(only)||
               w.Characters.Cold(slot) is not {IsPlayer:true,InCombat:false,Fleeing:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false}} person||
               !person.Carrying.IsNone||!person.CarriedBy.IsNone||
               w.Players.Seats[0].Selection.Distinct().ToArray() is not [{ } selected]||selected!=only)
            {End(w,"sole selected player changed, ineligible or route budget expired");return;}
            var walk=w.Walkability;
            bool Ready(Vector3 v)
            {
                var zone=WorldLayout.ZoneOf(v.X,v.Z);
                return w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
                    w.RequestedZones?.Contains(zone)==true&&!walk.AwaitsMesh(v.X,v.Z)&&
                    walk.IsOnSurface(v.X,v.Z,v.Y)&&walk.InteriorNear(v,1) is null;
            }
            bool Settled()=>lastTick!=0&&Vector3.DistanceSquared(lastPlayer,at)<=9;
            bool still=Settled();
            lastPlayer=at;lastTick=w.Tick;
            bool far=w.ActiveZones?.Contains(farm)==false&&w.LoadedZones?.Contains(farm)==false&&
                w.RequestedZones?.Contains(farm)==false&&!Close(at,new(-36326.484f,0,-29869.574f),1500);
            if(!continuation&&!approved&&far&&still&&Ready(at))
            {
                closed=true;
                Row("ABSENT",new{tick=w.Tick,road=Road,lastConfirmed=index-1,actor=only.ToString(),
                    player=Pt(at),active=false,loaded=false,requested=false,arrived=true,writes=false});
                return;
            }
            if(index>Last){if(!continuation)End(w,"all bounded authored vertices reached without stationary full absence");return;}
            var target=points[index];
            var dest=WorldLayout.ZoneOf(target.X,target.Z);
            var active=w.ActiveZones?.Contains(dest);
            var loaded=w.LoadedZones?.Contains(dest);
            var requested=w.RequestedZones?.Contains(dest);
            bool pending=walk.AwaitsMesh(target.X,target.Z);
            Vector3? floor=null;
            if(active==true&&loaded==true&&requested==true&&!pending)
            {
                float terrain=walk.TerrainHeight(target.X,target.Z);
                if(float.IsFinite(terrain)&&walk.FloorNear(target.X,target.Z,terrain,18) is {} f&&
                   Finite(f)&&Close(f,target,2)&&MathF.Abs(f.Y-terrain)<=16&&Ready(f))floor=f;
            }

            if(approved)
            {
                if(floor is null||!Ready(at))
                {End(w,"native readiness/surface lost before arrival on attested edge");return;}
                if(Close(at,target,Arrival)&&still&&(!continuation||PostCombatTicket.NoOrder(w,person)))
                {
                    Row("ARRIVED",new{tick=w.Tick,road=Road,index,actor=only.ToString(),player=Pt(at),
                        target=Pt(target),task=person.Running?.Row.ToString(),writes=false});
                    previousTarget=target;index++;approved=false;
                    lastLog=0;
                }
                return;
            }
            if(continuation&&!PostCombatTicket.NoOrder(w,person))
            {
                End(w,"native order is not empty at exact continuation anchor");
                return;
            }
            if(!Close(at,previousTarget,Arrival))
            {End(w,"player left attested anchor before a new edge was approved");return;}
            if(!still||floor is null||!Ready(at))
            {
                if(w.Tick>=lastLog)
                {
                    lastLog=w.Tick+300;
                    Row("PENDING",new{tick=w.Tick,road=Road,index,zone=dest.ToString(),active,loaded,requested,
                        pending,player=Pt(at),target=Pt(target),playerReady=Ready(at),floorReady=floor is not null,
                        stationary=still,writes=false});
                }
                return;
            }
            // Ask only about fully materialized nav. No partial/provisional acceptance.
            if(w.Tick<lastLog)return;
            lastLog=w.Tick+300;
            var path=walk.FindPath(at,floor.Value);
            bool finite=path.Points.Count is >0 and <=96&&path.Points.All(Finite);
            float? residual=finite?Vector3.Distance(path.Points[^1],floor.Value):null;
            bool readyPts=finite&&path.Points.All(v=>{
                var z=WorldLayout.ZoneOf(v.X,v.Z);
                return w.LoadedZones?.Contains(z)==true&&w.ActiveZones?.Contains(z)==true&&
                    w.RequestedZones?.Contains(z)==true&&!walk.AwaitsMesh(v.X,v.Z);
            });
            float metres=0;
            if(finite)
            {
                var prior=at;
                foreach(var node in path.Points){metres+=Vector3.Distance(prior,node);prior=node;}
            }
            approved=path.Found&&!path.Unreachable&&!path.IsProvisional&&path.Exact>=path.Points.Count&&
                readyPts&&residual<=15&&float.IsFinite(metres)&&metres<=2400;
            plannedFloor=approved?floor:null;
            Row(approved?"EDGE_READY":"PATH_UNATTESTED",new{tick=w.Tick,road=Road,index,actor=only.ToString(),
                player=Pt(at),target=Pt(target),floor=Pt(floor.Value),zone=dest.ToString(),active,loaded,requested,
                path.Found,path.Unreachable,path.IsProvisional,path.Exact,pathPoints=path.Points.Count,
                readyPts,residual,span=metres,writes=false});
        }
    }
}
