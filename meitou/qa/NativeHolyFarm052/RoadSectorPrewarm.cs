using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;

public sealed partial class NativeHolyFarm052
{
    sealed partial class RoadNavDiagnostic
    {
        // Exact adjacent road segment vertex from vanilla 399-Newwworld. This
        // changes native focus only, not the spectator's position.
        static readonly Vector3 Target=new(-33610.28f,1035.89f,-26713.60f);
        const int AttachBudget=4500, ReleaseBudget=3200, RequestBudget=2700;
        long armedRoad, dispatchRoad, activeRoad, returnNeeded, dispatchReturn;
        CharacterId roadActor=CharacterId.None;
        Vector3 roadAnchor, returnPoint;
        bool prewarmSent, targetReadyBefore;
        int planAccepted;
        int baseRequested,baseSlots;

        void NeedRoadReturn(World w,string reason)
        {
            if(returnNeeded!=0)return;
            returnNeeded=w.Tick;
            Row("RETURN_REQUIRED",new{tick=w.Tick,reason,activeRoad,planAccepted});
        }
        void LostRoadPlayer(World w)
        {
            if(armedRoad==0||closed)return;
            prewarm?.CancelUnsent();
            if(prewarmSent)NeedRoadReturn(w,"exact lone stationary anchor no longer attested");
            if(w.Tick-Math.Max(armedRoad,returnNeeded)>=ReleaseBudget)
            {
                closed=true;
                Row("PREWARM_RESULT",new{tick=w.Tick,activated=activeRoad!=0,returnVerified=false,
                    planned=planAccepted,reason="exact original anchor lost; no substitute actor",walked=false});
            }
        }

        bool PrewarmStep(World w,Vector3 player,CharacterId selected)
        {
            if(prewarm is not {} relay)return true;
            var source=WorldLayout.ZoneOf(player.X,player.Z);
            var target=WorldLayout.ZoneOf(Target.X,Target.Z);
            bool LocalZone(ZoneCoordinate z)=>w.ActiveZones?.Contains(z)==true&&
                w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true;
            bool pending=w.Walkability.AwaitsMesh(Target.X,Target.Z);
            var population=w.SystemOf<PopulationSystem>();
            var focus=population?.Focus;
            bool onTarget=focus is {} f&&Finite(f)&&Vector3.DistanceSquared(f,Target)<=4;
            void Observe(string name,string? reason=null)=>Row(name,new {tick=w.Tick,reason,sourceZone=source.ToString(),
                targetZone=target.ToString(),player=Pt(player),target=Pt(Target),distance=Vector3.Distance(player,Target),
                focus=focus.HasValue?Pt(focus.Value):null,active=w.ActiveZones?.Contains(target),
                loaded=w.LoadedZones?.Contains(target),requested=w.RequestedZones?.Contains(target),meshPending=pending,
                zones=w.ActiveZones?.Count,requestedZones=w.RequestedZones?.Count,slots=w.Characters.HighWater,
                targetReadyBefore,dispatchRoad,activeRoad,returnNeeded,dispatchReturn,nativeFocusOnly=true,walked=false});

            if(source.ToString()!="24.25"||target.ToString()!="24.26"||!LocalZone(source)||
               Vector3.DistanceSquared(player,Target)>1200*1200||w.Players.Seats[0].Held is not null)
            {LostRoadPlayer(w);return false;}
            if(armedRoad==0)
            {
                armedRoad=w.Tick;
                roadActor=selected;
                roadAnchor=player;
                baseRequested=w.RequestedZones?.Count??0;
                baseSlots=w.Characters.HighWater;
                targetReadyBefore=LocalZone(target)&&!pending;
                Observe("PREWARM_BASELINE");
                if(targetReadyBefore)return true; // no command and no activation attributed to us
                relay.CanRequestFarm(true);
                Observe("PREWARM_READY");
                return false;
            }
            if(roadActor!=selected||Vector3.DistanceSquared(player,roadAnchor)>16)
            {LostRoadPlayer(w);return false;}
            if(targetReadyBefore)return true;

            if(!prewarmSent)
            {
                if(w.Tick-armedRoad>RequestBudget)
                {
                    relay.CancelUnsent();closed=true;
                    Observe("PREWARM_NOT_SUBMITTED","operator did not submit the exact bounded native request");
                    return false;
                }
                if(!relay.TakeFarm())return false;
                if(LocalZone(target)&&!pending)
                {
                    relay.Refuse();targetReadyBefore=true;
                    Observe("PREWARM_SKIPPED","goal became ready before this command");
                    return true;
                }
                prewarmSent=true;dispatchRoad=w.Tick;
                w.Defer(new FocusCommand(Target){Seat=0,Tick=w.Tick+1});
                Observe("PREWARM_QUEUED");
                return false;
            }
            if(returnNeeded!=0)
            {
                if(dispatchReturn==0&&relay.ReturnPending&&relay.TakeReturn())
                {
                    returnPoint=player;dispatchReturn=w.Tick;
                    w.Defer(new FocusCommand(returnPoint){Seat=0,Tick=w.Tick+1});
                    Observe("PREWARM_RETURN_QUEUED");
                }
                bool restored=dispatchReturn!=0&&focus is {} actual&&Finite(actual)&&
                    Vector3.DistanceSquared(actual,returnPoint)<=4;
                if(restored||w.Tick-returnNeeded>=ReleaseBudget)
                {
                    closed=true;
                    Observe("PREWARM_RETURN_READBACK",restored?"native focus returned to exact anchor":"native return not verified");
                    Row("PREWARM_RESULT",new{tick=w.Tick,activated=activeRoad!=0,returnVerified=restored,
                        planned=planAccepted,walked=false,unloadedNotTested=true});
                }
                return false;
            }
            if((w.RequestedZones?.Count??0)-baseRequested>32||w.Characters.HighWater-baseSlots>256)
            {NeedRoadReturn(w,"observed adjacent streaming exceeded bounded budget");return false;}
            if(!onTarget||!LocalZone(target)||pending)
            {
                Observe("PREWARM_WAIT");
                if(activeRoad!=0)NeedRoadReturn(w,"native adjacent focus/coverage readiness interrupted");
                else if(w.Tick-dispatchRoad>=AttachBudget)NeedRoadReturn(w,"bounded adjacent activation or nav-ready test expired");
                return false;
            }
            if(activeRoad==0)
            {
                activeRoad=w.Tick;
                Observe("PREWARM_ACTIVE");
            }
            return true;
        }
    }
}
