using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed partial class NativeHolyFarm052
{
    // One operator confirmation, separate native plan instance, never an old route reset.
    sealed class PostCombatTicket(Action<string> log)
    {
        int phase,calmSamples;
        long firstCalm,lastCalm,firstAbsent,lastAbsent;
        Vector3 anchor,absentAnchor;
        long initialAbsentWheat,initialAbsentHarvest;
        SouthRoad? branch;
        bool closed;
        internal static bool NoOrder(World w,CharacterCold player)=>
            player.AmIdle&&player.Running is null&&!player.Ordered&&!player.OrderMove&&
            !player.OrderWins&&player.FollowOrder.IsNone&&player.OrderQueue is {Count:0,Front:null}&&
            w.Commands.Count==0;
        internal string Request(ConsoleCommandContext c)=>
            c.Arguments.Count==1&&c.Arguments[0]=="begin"&&Interlocked.CompareExchange(ref phase,2,1)==1?
            "ACCEPTED: isolated one-shot continuation awaiting exact native readback.":
            "REFUSED: no eligible unused native continuation ticket.";
        void Row<T>(string phaseName,T value)=>log("HOLY_FARM052_POST_COMBAT_"+phaseName+" "+Json(value));
        void End(World w,string reason)
        {
            if(closed)return;
            closed=true;Interlocked.Exchange(ref phase,3);
            Row("TERMINAL",new{tick=w.Tick,reason,priorEdge26DidNotAdvance=true,qualified=false,writes=false});
        }
        internal void Tick(World w,SouthRoad old,CharacterId actor,Vector3 at,TownBuilding field,Machine machine,
            bool? active,bool? loaded,bool? requested)
        {
            if(closed||old.Interrupted is not {} receipt)return;
            if(!ReferenceEquals(receipt.World,w)||receipt.Actor!=actor||w.Tick<=receipt.Tick||
               !w.Characters.TryResolveNext(actor,out var i)||!w.Characters.IsAlive(actor)||
               w.Characters.Cold(i) is not {IsPlayer:true,Fleeing:false,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false}} p||
               !p.Carrying.IsNone||!p.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,i)||w.Players.Seats[0].Held is not null||
               w.Players.Seats[0].Selection.Distinct().ToArray() is not [{ } selected]||selected!=actor)
            {if(w.Tick>receipt.Tick)End(w,"exact live actor/world/selection not retained");return;}
            var walk=w.Walkability;
            var z=WorldLayout.ZoneOf(at.X,at.Z);
            bool outdoors=w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&
                !walk.AwaitsMesh(at.X,at.Z)&&walk.IsOnSurface(at.X,at.Z,at.Y)&&walk.InteriorNear(at,1) is null;
            if(branch is null)
            {
                if(w.Tick-receipt.Tick>1600){End(w,"new native anchor did not qualify within combat recovery scope");return;}
                bool eligible=outdoors&&!p.InCombat&&NoOrder(w,p)&&
                    Vector2.DistanceSquared(new(at.X,at.Z),new(receipt.Floor.X,receipt.Floor.Z))<=3600&&
                    MathF.Abs(at.Y-receipt.Floor.Y)<=18;
                if(!eligible||lastCalm!=0&&(w.Tick-lastCalm>60||Vector3.DistanceSquared(at,anchor)>9))
                {
                    firstCalm=lastCalm=0;calmSamples=0;
                    if(Interlocked.CompareExchange(ref phase,0,1)==2)End(w,"accepted ticket lost exact anchor before dispatch");
                    return;
                }
                if(firstCalm==0){anchor=at;firstCalm=w.Tick;}
                lastCalm=w.Tick;calmSamples++;
                if(calmSamples<3||w.Tick-firstCalm<60)return;
                if(Interlocked.CompareExchange(ref phase,1,0)==0)
                    Row("TICKET_READY",new{tick=w.Tick,stopTick=receipt.Tick,actor=actor.ToString(),priorEdge26DidNotAdvance=true,writes=false});
                if(Interlocked.CompareExchange(ref phase,3,2)!=2)return;
                if(w.Characters.HighWater<=64||w.Characters.IdOf(64).ToString()!="64.0"||
                   !w.Characters.IsAlive(w.Characters.IdOf(64))||w.Characters.Cold(64) is not {IsPlayer:false,Medical:{Dead:false}})
                {End(w,"known encountered native wolf casualty or no longer independently resolvable");return;}
                branch=old.Branch();
                Row("DECLARED",new{tick=w.Tick,stopTick=receipt.Tick,calmFrom=firstCalm,actor=actor.ToString(),
                    anchor=new{at.X,at.Y,at.Z},firstAuthorizedEdge=27,priorEdge26DidNotAdvance=true,
                    wheat=machine.Output!.Count,field=field.Key,writes=false});
            }
            if(p.InCombat||!outdoors){End(w,"second combat or exact active outdoor surface lost");return;}
            if(branch.Closed){End(w,"independent branch path or actor failed");return;}
            bool absent=active==false&&loaded==false&&requested==false&&
                Vector2.DistanceSquared(new(at.X,at.Z),new(field.Position.X,field.Position.Z))>1500*1500;
            if(firstAbsent!=0||absent&&branch.CanVerifyAbsence&&NoOrder(w,p))
            {
                var wheat=machine.Output!.Count;
                var harvest=machine.Farm!.Harvested;
                if(firstAbsent==0)
                {
                    firstAbsent=w.Tick;absentAnchor=at;initialAbsentWheat=wheat;initialAbsentHarvest=harvest;
                    Row("ABSENCE_START",new{tick=w.Tick,actor=actor.ToString(),confirmedThrough=branch.ConfirmedThrough,
                        wheat,harvest,active,loaded,requested,writes=false});
                }
                else if(!absent||!NoOrder(w,p)||Vector3.DistanceSquared(absentAnchor,at)>9||
                    w.Tick-lastAbsent>60||wheat!=initialAbsentWheat||harvest!=initialAbsentHarvest)
                {End(w,"absence/identity/stationarity or physical wheat continuity failed");return;}
                lastAbsent=w.Tick;
                if(w.Tick-firstAbsent>=300)
                {
                    closed=true;
                    Row("ABSENCE_PROVED",new{tick=w.Tick,firstAbsent,actor=actor.ToString(),confirmedThrough=branch.ConfirmedThrough,
                        wheat,harvest,active,loaded,requested,priorEdge26DidNotAdvance=true,
                        unchangedPhysicalStock=true,fullyUnloadedProduction=false,writes=false});
                }
                return;
            }
            if(branch.ConfirmedThrough>=40){End(w,"authored route exhausted without native absence");return;}
            branch.Tick(w,actor,at,field.Zone);
        }
    }
}
