using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed partial class NativeHolyFarm052
{
    sealed partial class Offscreen
    {
        const int RemoteActiveTicks=24000, RequestTicks=6200, ReturnTicks=8600, ExtraZones=32, ExtraLiveSlots=256;
        const int WetWaitTicks=72000;
        const float ObservedWetThreshold=0.4f;
        int consecutiveWet;
        bool wetReady;
        Vector3? wetWaitStationary;
        long focusTick, remoteActive, returnRequested;
        int originalZones, originalLoaded, originalRequested, originalSlots;
        Vector3 stationary;
        Frame? lastRemote;
        bool remoteHarvest;
        void RemoteTick(World w,TownBuilding field,Machine machine,Vector3 player,float distance,
                        bool active,bool loaded,bool requested,Frame now,string farmPhase)
        {
            var population=w.SystemOf<PopulationSystem>();
            var focus=population?.Focus;
            int zones=w.ActiveZones!.Count,loadedZones=w.LoadedZones!.Count,requestedZones=w.RequestedZones!.Count;
            int slots=w.Characters.HighWater;
            bool absent=!active&&!loaded&&!requested&&distance>Near;
            var wet=w.Weather?.At(field.Position.X,field.Position.Z)?.Wetness;
            bool qualifyingRain=wet is float wx&&float.IsFinite(wx)&&wx>=ObservedWetThreshold;
            bool onFarm=focus is {} f&&Finite(f)&&Distance(f,field.Position)<=400;
            bool onPlayer=focus is {} g&&Finite(g)&&Distance(g,player)<=400;
            void Observe(string name,string? reason=null)=>Row(name,new {tick=w.Tick,field=Key,machine=machine.Site,reason,
                active,loaded,requested,zones,loadedZones,requestedZones,slots,player=Pt(player),distance,
                focus=focus.HasValue?Pt(focus.Value):null,wheat=now.Wheat,harvested=now.Harvested,farmPhase,
                wet,waitForRain,wetThreshold=waitForRain?ObservedWetThreshold:(float?)null,
                wetWaitTicks=waitForRain?WetWaitTicks:0,
                actors=now.Strict.Select(a=>new{actor=a.Actor.ToString(),a.Record,a.Squad,a.Platoon}),
                machine.Operators,machine.LastOperators,machine.OutputBlocked,machine.HasPower,
                baselineZones=originalZones,baselineLoaded=originalLoaded,baselineRequested=originalRequested,
                baselineSlots=originalSlots,nativeOffscreenFlag,writes=false});
            if(absenceStarted==0)
            {
                if(!absent)return;
                absenceStarted=w.Tick;
                originalZones=zones;originalLoaded=loadedZones;originalRequested=requestedZones;originalSlots=slots;
                Observe("BASELINE");
                return;
            }
            if(focusTick==0)
            {
                if(waitForRain)
                {
                    if(!absent&&!sentNativeFocus)
                    {End("native absence interrupted while awaiting natural wetness",w.Tick);return;}
                    if(wetWaitStationary is {} anchor&&(Distance(player,anchor)>40||MathF.Abs(player.Y-anchor.Y)>25))
                    {End("observer moved during fully-absent natural weather wait",w.Tick);return;}
                    if(!sentNativeFocus)
                    {
                        if(w.Tick-absenceStarted>WetWaitTicks)
                        {Observe("WET_TIMEOUT","no qualifying real rain within the bounded absence");End("native wetness wait expired",w.Tick);return;}
                        consecutiveWet=qualifyingRain?Math.Min(consecutiveWet+1,2):0;
                    }
                }
                if(focusRelay is not null)
                {
                    bool relayEligible=DispatchFocusRequest(w,field,player,absent,
                        !waitForRain||(qualifyingRain&&consecutiveWet>=2));
                    if(waitForRain&&!sentNativeFocus&&stillSamples>=2&&wetWaitStationary is null)
                        wetWaitStationary=player;
                    if(waitForRain&&relayEligible&&!wetReady){wetReady=true;Observe("WET_READY","same site naturally wet across consecutive absent frames");}
                    else if(waitForRain&&!qualifyingRain&&wetReady&&!sentNativeFocus)
                    {wetReady=false;Observe("WET_EXPIRED","wetness fell below witness threshold before focus dispatch");}
                }
                if(closed)return;
                if(!onFarm)
                {
                    if(!absent){End("source entered coverage before verified remote native focus",w.Tick);return;}
                    if(w.Tick>=nextLog){nextLog=w.Tick+300;Observe(waitForRain&&!sentNativeFocus?"WAIT_WET":"WAIT_FOCUS");}
                    if(waitForRain?sentNativeFocus&&w.Tick-nativeDispatchTick>RequestTicks:w.Tick-absenceStarted>RequestTicks)
                        End("native remote focus was never confirmed within request budget",w.Tick);
                    return;
                }
                if(focusRelay is not null&&!sentNativeFocus){End("native focus changed without exact relay dispatch",w.Tick);return;}
                focusTick=w.Tick;
                stationary=player;
                Observe("FOCUS_REQUEST");
            }
            if(distance<=Near||Distance(player,stationary)>40||MathF.Abs(player.Y-stationary.Y)>25)
            {End("player moved during remote focus experiment",w.Tick);return;}
            if(returnRequested!=0)
            {
                if(onPlayer&&absent)
                {
                    Observe("RELEASED");
                    Row("RESULT",new{tick=w.Tick,remoteActiveHarvest=remoteHarvest,releaseProved=true,
                        focusTick,remoteActive,returnRequested,field=Key,fullyUnloadedProduction=false,writes=false});
                    End(remoteHarvest?"real harvest while distant sector active; release witnessed":
                        "remote focus budget expired without qualified harvest; release witnessed",w.Tick);
                }
                else if(w.Tick-returnRequested>=ReturnTicks)End("camera return or native unload not witnessed",w.Tick);
                return;
            }
            void Return(string why)
            {
                returnRequested=w.Tick;
                Observe("RETURN_REQUIRED",why);
            }
            if(zones-originalZones>ExtraZones||loadedZones-originalLoaded>ExtraZones||
               requestedZones-originalRequested>ExtraZones||slots-originalSlots>ExtraLiveSlots)
            {Return("observed native streaming budget exceeded");return;}
            if(!onFarm){Return("native camera left the exact farm focus unexpectedly");return;}
            if(remoteActive==0)
            {
                if(!(active&&loaded&&requested))
                {
                    if(w.Tick-focusTick>=RequestTicks)Return("focus never materialized exact requested loaded active sector");
                    return;
                }
                remoteActive=w.Tick;
                lastRemote=now;
                Observe("ACTIVE");
                return;
            }
            if(!(active&&loaded&&requested))
            {Return("active/loaded/requested window interrupted");return;}
            var last=lastRemote!;
            lastRemote=now;
            if(now.Wheat>last.Wheat&&now.Harvested>last.Harvested&&now.Strong&&last.Strong&&
               now.Strict.Intersect(last.Strict).Any())
            {
                remoteHarvest=true;
                Row("HARVEST",new{tick0=last.Tick,tick=w.Tick,wheatBefore=last.Wheat,wheatAfter=now.Wheat,
                    harvestedBefore=last.Harvested,harvestedAfter=now.Harvested,
                    overlap=now.Strict.Intersect(last.Strict).Select(a=>a.Actor.ToString()),player=Pt(player)});
                Return("real native harvest during remote active window");
            }
            else if(w.Tick-remoteActive>=RemoteActiveTicks)
                Return("bounded remote active window ended without comparable native harvest");
            else if(w.Tick>=nextLog)
            {
                nextLog=w.Tick+300;
                Observe("SAMPLE");
            }
        }
    }
}
