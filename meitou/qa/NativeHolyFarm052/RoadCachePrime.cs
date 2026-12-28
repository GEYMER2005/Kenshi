using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;

public sealed partial class NativeHolyFarm052
{
    /// Confirms ordinary player-driven native nav materialization only.
    sealed class RoadCachePrime(Action<string> log):ITickSystem,IWorldReady
    {
        static readonly Vector2 Anchor=new(-33610.28f,-26713.60f);
        bool enabled,closed;
        long next,held;
        CharacterId actor=CharacterId.None;
        public void Ready(World w,bool fromSave)=>enabled=!fromSave&&w.Start.SaveFolder is null;
        static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
        static object Pt(Vector3 p)=>new{x=p.X,y=p.Y,z=p.Z};
        public void SlowWorld(World w)
        {
            if(!enabled||closed||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                w.Start.SaveFolder is not null||w.Characters.Phase!=TablePhase.SlowWorld)return;
            next=w.Tick+60;
            var c=w.Characters;
            if(Enumerable.Range(0,c.HighWater).Where(i=>c.Cold(i) is {IsPlayer:true,Medical:{Dead:false}})
                 .Take(2).ToArray() is not [int slot]||
                c.Cold(slot) is not {IsPlayer:true,InCombat:false,Fleeing:false,IsImprisoned:false,
                    Medical:{Dead:false,Incapacitated:false}} person||
                !person.Carrying.IsNone||!person.CarriedBy.IsNone||!c.IsAlive(c.IdOf(slot))||
                w.Players.Seats[0].Selection.Distinct().ToArray() is not [{ } selected]||selected!=c.IdOf(slot))return;
            var player=c.Next[slot].Position;
            if(!float.IsFinite(player.X)||!float.IsFinite(player.Y)||!float.IsFinite(player.Z)||
                Vector2.DistanceSquared(Flat(player),Anchor)>20*20)return;

            var zone=WorldLayout.ZoneOf(player.X,player.Z);
            if(zone.ToString()!="24.26")return;
            if(held==0){actor=selected;held=w.Tick;}
            if(selected!=actor)return;
            var active=w.ActiveZones?.Contains(zone);
            var loaded=w.LoadedZones?.Contains(zone);
            var requested=w.RequestedZones?.Contains(zone);
            bool pending=w.Walkability.AwaitsMesh(player.X,player.Z);
            bool surface=!pending&&w.Walkability.IsOnSurface(player.X,player.Z,player.Y)&&
                w.Walkability.InteriorNear(player,1f) is null;
            bool ready=active==true&&loaded==true&&requested==true&&!pending&&surface;
            if(ready||w.Tick%600<60)
                log("HOLY_FARM052_ROAD_PRIME_"+(ready?"READY ":"WAIT ")+Json(new{tick=w.Tick,held,
                    zone=zone.ToString(),active,loaded,requested,pending,surface,player=Pt(player),actor=actor.ToString(),
                    writes=false,walked=false}));
            if(ready)closed=true;
        }
    }
}
