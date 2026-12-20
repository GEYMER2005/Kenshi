using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_sleep_night")
       c.AddSystem("spec4-native-sleep-wake",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   sealed record Sighting(ulong Stable,int Owner,long Tick,double Hours,string Job);
   Dictionary<CharacterId,Sighting> sleeping=new();
   int complete;
   long start,next;
   bool done;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<700||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
       w.SystemOf<PopulationSystem>()?.Data is not {} p)return;
     // Sampling only: no forced sleep/wake, time set, job, lease or pay.
     start=start==0?w.Tick:start;next=w.Tick+60;
     foreach(var group in w.Squads.All)
     {
       string? faction=p.FactionId(group.Faction);
       if(faction is null||group.Ai?.Contract is not null)continue;
       foreach(var id in group.Members)
       {
          if(!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
             w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false}} c||
             c.Faction!=group.Faction)continue;
          ulong stable=c.LastingId.Value;
          if(c.InSomething==HeldState.Bed&&CarrySystem.Asleep(w.Characters,slot))
          {
             if(sleeping.TryAdd(id,new(stable,group.Faction,w.Tick,w.GameHours,c.Running?.Row.ToString()??"none")))
                log(FormattableString.Invariant($"NATIVE_SLEEP_SEEN tick={w.Tick} actor={id} nativeStable={stable} owner={faction} bed=True nativeActivity={c.Running?.Row}"));
          }
          else if(sleeping.TryGetValue(id,out var was)&&was.Tick>=0&&was.Owner==group.Faction&&
                   w.Tick-was.Tick>=120&&c.InSomething==HeldState.None&&!CarrySystem.Asleep(w.Characters,slot)&&
                   c.Running is {} current)
          {
             sleeping[id]=was with {Tick=-1};complete++;
             log(FormattableString.Invariant($"NATIVE_WAKE_SEEN actor={id} nativeStable={stable} sleepObservedAt={was.Tick} wakeObservedAt={w.Tick} deltaHours={w.GameHours-was.Hours:F3} nextActualActivity={current.Row}"));
          }
       }
     }
     if(complete>=3||w.Tick-start>=26000)
     {
       done=true;
       log($"NATIVE_SLEEP_END awakeTransitions={complete} distinctObservedSleeping={sleeping.Count} noForcing=True workCycleUnproven=True");
     }
   }
 }
}