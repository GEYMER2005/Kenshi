using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;

public sealed partial class NativeHolyFarm052
{
    // One operator-commanded focus and one return; no recurring queue or direct zone writes.
    sealed class FocusRelay(string first="farm",string label="farm")
    {
        // 0 waiting, 1 farm eligible, 2 farm queued, 3 native request sent,
        // 4 return queued, 5 done/failed. Mutated atomically from console/simulation threads.
        int phase;
        internal bool FarmReady=>Volatile.Read(ref phase)==1;
        internal void CanRequestFarm(bool valid)
        {
            if(valid)Interlocked.CompareExchange(ref phase,1,0);
            else Interlocked.CompareExchange(ref phase,0,1);
        }
        internal void CancelUnsent()
        {
            int n;
            do{n=Volatile.Read(ref phase);if(n>=3)return;}while(Interlocked.CompareExchange(ref phase,5,n)!=n);
        }
        internal bool TakeFarm()=>Interlocked.CompareExchange(ref phase,3,2)==2;
        internal void Refuse()=>Interlocked.Exchange(ref phase,5);
        internal bool ReturnPending=>Volatile.Read(ref phase)==4;
        internal bool TakeReturn()=>Interlocked.CompareExchange(ref phase,5,4)==4;
        internal string Request(ConsoleCommandContext c)
        {
            if(c.Arguments.Count!=1)return "REFUSED: expected exact focus action or return.";
            return c.Arguments[0] switch{
                var action when action==first&&Interlocked.CompareExchange(ref phase,2,1)==1=>
                    $"ACCEPTED: isolated native {label} focus pending simulation gate.",
                "return" when Interlocked.CompareExchange(ref phase,4,3)==3=>
                    "ACCEPTED: isolated native return focus pending simulation gate.",
                _=>"REFUSED: exact QA focus phase not eligible."
            };
        }
    }

    sealed partial class Offscreen
    {
        Vector3 relayPlayer;
        Vector3? stillPrevious;
        int stillSamples;
        bool sentNativeFocus;
        long nativeDispatchTick;

        bool DispatchFocusRequest(World w,TownBuilding field,Vector3 player,bool absent,bool weatherEligible)
        {
            if(focusRelay is not {} lease)return false;
            if(stillPrevious is {} previous&&Vector3.DistanceSquared(previous,player)<=9)
                stillSamples++;
            else stillSamples=0;
            stillPrevious=player;
            bool valid=absent&&weatherEligible&&stillSamples>=2&&w.Players.Seats[0].Held is null&&
                w.Tick-absenceStarted<=(waitForRain?WetWaitTicks:RequestTicks)&&boundMachine is not null&&ReferenceEquals(boundField,field);
            lease.CanRequestFarm(valid);
            if(!lease.TakeFarm())return lease.FarmReady;
            if(!valid){lease.Refuse();End("operator focus request lacked an exact absent stationary baseline or qualifying native weather",w.Tick);return false;}
            // The authored field height provides a finite native position; keep this
            // exact field/zone, no arbitrary coordinates accepted from console.
            w.Defer(new FocusCommand(field.Position){Seat=0,Tick=w.Tick+1});
            relayPlayer=player;
            sentNativeFocus=true;
            nativeDispatchTick=w.Tick;
            Row("NATIVE_FOCUS_QUEUED",new{tick=w.Tick,dispatch=w.Tick+1,source=Key,target=Pt(field.Position),player=Pt(player),
                absentBaseline=absenceStarted,waitForRain,wet=w.Weather?.At(field.Position.X,field.Position.Z)?.Wetness});
            return true;
        }

        void DispatchFocusReturn(World w)
        {
            if(focusRelay is not {ReturnPending:true} lease||!lease.TakeReturn())return;
            var c=w.Characters;
            if(!sentNativeFocus||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder is not null||
               w.Players.Seats[0].Held is not null||c.Phase!=TablePhase.SlowWorld||
               !c.TryResolveNext(observer,out int i)||!c.IsAlive(observer)||c.Cold(i) is not {IsPlayer:true,Medical:{Dead:false}}||
               Enumerable.Range(0,c.HighWater).Count(j=>c.Cold(j) is {IsPlayer:true,Medical:{Dead:false}})!=1||
               !Finite(c.Next[i].Position)||Vector3.DistanceSquared(c.Next[i].Position,relayPlayer)>40*40)
            {
                Row("NATIVE_RETURN_REFUSED",new{tick=w.Tick,reason="exact original stationary observer/scope not verified"});
                return;
            }
            var player=c.Next[i].Position;
            // Keep normal remote release verification even for an operator's early return.
            if(returnRequested==0)returnRequested=w.Tick;
            w.Defer(new FocusCommand(player){Seat=0,Tick=w.Tick+1});
            Row("NATIVE_RETURN_QUEUED",new{tick=w.Tick,dispatch=w.Tick+1,player=Pt(player)});
        }
    }
}
