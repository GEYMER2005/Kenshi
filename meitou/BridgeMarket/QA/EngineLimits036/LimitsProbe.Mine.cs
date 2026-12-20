using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
using Meitou.Data.World;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Items;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      mode is "build_full" or "build_short" or "build_reload")
      c.AddSystem("isolated-limit-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string well="111688-zone20.32-INGAME", farm="111689-zone20.32-INGAME";
   readonly ZoneCoordinate zone=WorldLayout.ZoneOf(-52701,1890);
   long first,lastTrace;
   string? build;
   CharacterId builder=CharacterId.None;
   static long Count(Inventory inv,string sku)=>inv.Items.Where(i=>i.Record==sku).Sum(i=>(long)i.Quantity)+(inv.Backpack?.Contents?.Items.Where(i=>i.Record==sku).Sum(i=>(long)i.Quantity)??0);
   bool tried,done;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     bool? a=w.ActiveZones?.Contains(zone),l=w.LoadedZones?.Contains(zone),q=w.RequestedZones?.Contains(zone);
     if(mode=="build_reload")
     {
       const string built="111691-zone20.32-INGAME";
       if(w.Buildings.Find(built) is not {} savedSite){if(w.Tick>=1800){log("LIMIT_BUILD_BLOCK saved recorded id not resolved");done=true;}return;}
       log(FormattableString.Invariant($"LIMIT_BUILD START reload=True tick={w.Tick} hours={w.GameHours:F5} owner={savedSite.Owner} site={savedSite.Id} complete={savedSite.Complete} progress={savedSite.Progress} mats={string.Join(",",savedSite.Materials.Select(m=>$"{m.Item}:{m.Delivered}/{m.Required}"))}"));
       done=true;return;
     }
     if(mode is "build_full" or "build_short")
     {
       if(w.SystemOf<ConstructionSystem>() is not {} construction)return;
       if(!tried)
       {
         tried=true; var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
         if(!w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag}){log("LIMIT_BUILD_BLOCK actor");done=true;return;}
         var mats=Count(bag,"580-gamedata.base");var iron=Count(bag,"42159-gamedata.base");
         if(mats!=(mode=="build_full"?3:2)||iron!=0){log($"LIMIT_BUILD_BLOCK inventory gate mats={mats} iron={iron} mode={mode}");done=true;return;}
         builder=actor;
         var pos=w.Characters.Next[slot].Position;
         var here=new Vector2(pos.X,pos.Z);
         int walkable=0,free=0,denied=0;
         foreach(var distance in new[]{65f,115f,180f,260f,400f,580f,780f})
         foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
         {
           if(build is not null)continue;
           if(!WalkableSpots.Nearest(w.Walkability,here+axis*distance,out var near,20) ||
              WalkableSpots.GroundLevel(w.Walkability,near) is not {} y)continue;
           ++walkable;
           if(w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<40*40))continue;
           ++free;
           var result=construction.PlaceSites(w,[new PlannedBuilding("1509-gamedata.base",new(near.X,y,near.Y),Quaternion.Identity)],false)[0];
           if(result is null){++denied;continue;}
           build=result.Id;
           var order=w.GiveOrder(builder,TaskType.Build,site:build);
           log($"LIMIT_BUILD ORDER mode={mode} actor={builder} nativeOrder={order} preloadedMats={mats} preloadedIron={iron}");
           log($"LIMIT_BUILD START tick={w.Tick} owner={result.Owner} playerFaction={w.Player.Faction} site={result.Id} complete={result.Complete} progress={result.Progress} materials={string.Join(",",result.Materials.Select(m=>$"{m.Item}:{m.Delivered}/{m.Required}"))}");
         }
         if(build is null){log($"LIMIT_BUILD_BLOCK walkable={walkable} free={free} nativeRefused={denied} actor={actor} position={pos}");done=true;}
         first=w.Tick;return;
       }
       if(w.Tick-first>=3600&&build is not null&&w.Buildings.Find(build) is {} site){
         if(w.Characters.TryResolveNext(builder,out var slot)&&w.Characters.Cold(slot)?.Inventory is {} bag)log($"LIMIT_BUILD BAG mats={Count(bag,"580-gamedata.base")} iron={Count(bag,"42159-gamedata.base")}");
         log($"LIMIT_BUILD END tick={w.Tick} owner={site.Owner} site={site.Id} complete={site.Complete} progress={site.Progress} materials={string.Join(",",site.Materials.Select(m=>$"{m.Delivered}/{m.Required}"))}");done=true;
       }
       return;
     }
     if(w.Tick-lastTrace>=1200){lastTrace=w.Tick;log(FormattableString.Invariant($"LIMIT_TRACE mode={mode} tick={w.Tick} hours={w.GameHours:F5} a={a} l={l} q={q} counts={w.ActiveZones?.Count}/{w.LoadedZones?.Count}/{w.RequestedZones?.Count}"));}
     if(first==0)
     {
       if(mode=="active"&&(a!=true||l!=true)||mode=="far"&&(a!=false||l!=false||q!=false))return;
       first=w.Tick;
     }
     if(w.Tick==first||w.Tick-first>=3600)
     {
       var wm=w.Machines.Find(well); var fm=w.Machines.Find(farm);
       log(FormattableString.Invariant($"LIMIT_ZONE mode={mode} tick={w.Tick} gameHours={w.GameHours:F5} active={a} loaded={l} requested={q} buildWell={w.Buildings.Find(well)?.Id??"absent"} machineWell={wm is not null} wellOut={wm?.Output?.Count} wellProgress={wm?.Output?.Progress} power={wm?.Power} workers={wm?.Operators} farEnabled={w.SystemOf<ProductionSystem>()?.UnloadedProduction} machineFarm={fm is not null} waterIn={fm?.Inputs.Where(x=>x.Takes("1914-gamedata.base")).Sum(x=>x.Count)}"));
       if(w.Tick!=first)done=true;
     }
   }
 }
}
