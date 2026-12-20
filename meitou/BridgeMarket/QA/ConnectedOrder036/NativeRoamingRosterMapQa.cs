using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="freight_native_roster_map")
       c.AddSystem("spec4-native-roaming-roster",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string ControlWater="1914-gamedata.base";
   long first,next;
   bool done;
   readonly HashSet<ulong> bodies=new();
   int max;
   ItemInstance? sample;
   Vector3 pickup;
   string? sellerOwner;
   int mapMax;
   bool presented;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<1500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.SystemOf<PopulationSystem>()?.Data is not {} p)return;
     var who=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(who,out int player))return;
     var point=w.Characters.Next[player].Position;
     var real=w.Squads.All.Where(s=>s.Shop is not null&&w.Characters.IsAlive(s.Leader)&&w.Characters.TryResolveNext(s.Leader,out _))
        .Select(s=>(Squad:s,Position:w.Characters.Next[s.Leader.Slot].Position)).OrderBy(x=>Vector3.DistanceSquared(x.Position,point))
        .FirstOrDefault(x=>Vector3.DistanceSquared(x.Position,point)<=1000*1000);
     if(real.Squad?.Shop is {} shop&&p.FactionId(real.Squad.Faction)is {} owner)
     {
        var existing=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).Where(g=>g is not null).SelectMany(g=>g!.Items)
           .Where(x=>x.Record!=ControlWater&&x.Mark==StolenMark.None&&PlainGoodsIdentity.Eligible(x)&&p.Items.Info(x.Record)is not null)
           .OrderBy(x=>x.IsFood).ThenBy(x=>x.Record,StringComparer.Ordinal).FirstOrDefault();
        if(existing is not null&&!presented){sample=existing.Copy();pickup=real.Position;sellerOwner=owner;}
     }
     if(sample is not {} example||sellerOwner is not {} expectedOwner)
     {
        if(w.Tick>6200){done=true;log("FREIGHT_SCOUT_END no physical merchant found; did not spawn or buy");}
        return;
     }
     first=first==0?w.Tick:first;next=w.Tick+300;
     var map=NativeFreightRoster.MapScout(w,expectedOwner,new(pickup.X,pickup.Z),48000);
     mapMax=Math.Max(mapMax,map.Count);
     if(!presented&&map.Count>0)
     {
       presented=true;
       var q=map[0];
       log(FormattableString.Invariant($"FREIGHT_MAP_TARGET id={q.PlatoonId} x={q.Position.X:F0} z={q.Position.Y:F0} state={q.State} stored={q.StoredMembers} physicalSourceLocationRecorded=True"));
     }
     var offer=NativeFreightRoster.Read(w,expectedOwner,point,6500,example);
     foreach(var actor in offer.Eligible)bodies.Add(actor.StableLeader);
     max=Math.Max(max,offer.Eligible.Count);
     log($"FREIGHT_SCOUT_NATIVE tick={w.Tick} owner={expectedOwner} physicalSku={example.Record} nearby={offer.Nearby} nonroaming={offer.NotNativeRoaming} busy={offer.NotFree} unreadable={offer.NotResolved} eligible={offer.Eligible.Count} nativeTypes={string.Join(",",offer.Eligible.Select(x=>$"{x.PlatoonId}:{x.StableLeader}:{x.Members}"))}");
     if(w.Tick-first>=5400)
     {
        done=true;
        log($"FREIGHT_SCOUT_END stableExistingCandidates={bodies.Count} maximumConcurrentEligible={max} properUnloadedMapCandidates={mapMax} userMoney={w.Player.Money} onlyReadNoSpawn=True destinationNotYetAttested=True");
     }
   }
 }
}