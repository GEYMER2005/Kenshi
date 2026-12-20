using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Data.Gameplay.Ai;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      mode is "active" or "far" or "build" or "hire_control" or "hire_move")
      c.AddSystem("isolated-limit-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string well="111688-zone20.32-INGAME", farm="111689-zone20.32-INGAME";
   readonly ZoneCoordinate zone=WorldLayout.ZoneOf(-52701,1890);
   long first;
   string? build;
   bool tried,done;
   CharacterId candidate=CharacterId.None;
   Vector3 hiredStart,hiredEnd;
   int hiredFaction;
   long nextPick=600;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     bool? a=w.ActiveZones?.Contains(zone),l=w.LoadedZones?.Contains(zone),q=w.RequestedZones?.Contains(zone);
     if(mode is "hire_move" or "hire_control")
     {
       if(!tried)
       {
         if(w.Tick<nextPick)return;
         nextPick=w.Tick+300;
         var lead=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
         if(!w.Characters.TryResolveNext(lead,out int selected)){log("LIMIT_HIRE_BLOCK no observer");done=true;return;}
         var player=w.Characters.Next[selected].Position;
         var available=w.Squads.All.Where(x=>x.Shop is null).SelectMany(x=>x.Members.Where(id=>id!=x.Leader)).Distinct().ToArray();
         int ready=0,nearby=0,walkable=0;
         foreach(var id in available)
         {
           if(!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
              w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false} cold)continue;
           ++ready;
           var start=w.Characters.Next[slot].Position;
           if(Vector3.Distance(start,player)>750)continue;
           ++nearby;
           var proposed=new Vector2(start.X+35,start.Z+32);
           if(!WalkableSpots.Nearest(w.Walkability,proposed,out var actual,15)||
              WalkableSpots.GroundLevel(w.Walkability,actual) is not {} y)continue;
           ++walkable;
           candidate=id;hiredStart=start;hiredEnd=new(actual.X,y,actual.Y);hiredFaction=cold.Faction;break;
         }
         if(candidate==CharacterId.None){if(w.Tick>=3600){log($"LIMIT_HIRE_BLOCK no eligible loaded ordinary non-leader; squads={w.Squads.All.Count()} considered={available.Length} livingNonPlayer={ready} close={nearby} reachableTarget={walkable}");done=true;}return;}
         tried=true;
         var release= mode=="hire_move"?w.GiveOrder(candidate,TaskType.MoveCusOrdered,point:hiredEnd).ToString():"none";
         var stable=w.LastingIds.GetOrGive(candidate).Value;first=w.Tick;
         log(FormattableString.Invariant($"LIMIT_HIRE START mode={mode} tick={first} candidate={candidate} stable={stable} faction={hiredFaction} player=False initialDistance={Vector3.Distance(hiredStart,hiredEnd):F2} order={release}"));
         return;
       }
       if(w.Tick-first>=300)
       {
         if(w.Characters.TryResolveNext(candidate,out var slot)&&w.Characters.Cold(slot) is {} end)
           log(FormattableString.Invariant($"LIMIT_HIRE END mode={mode} tick={w.Tick} candidate={candidate} faction={end.Faction} player={end.IsPlayer} distance={Vector3.Distance(w.Characters.Next[slot].Position,hiredEnd):F2}"));
         else log("LIMIT_HIRE_BLOCK actor not loaded");
         done=true;
       }
       return;
     }
     if(mode=="build")
     {
       if(w.SystemOf<ConstructionSystem>() is not {} construction)return;
       if(!tried)
       {
         tried=true; var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
         if(!w.Characters.TryResolveNext(actor,out var slot)){log("LIMIT_BUILD_BLOCK actor");done=true;return;}
         var pos=w.Characters.Next[slot].Position;
         var here=new Vector2(pos.X,pos.Z);
         foreach(var distance in new[]{85f,120f,160f})
         foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
         {
           if(build is not null)continue;
           if(!WalkableSpots.Nearest(w.Walkability,here+axis*distance,out var near,20) ||
              WalkableSpots.GroundLevel(w.Walkability,near) is not {} y ||
              w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<40*40))continue;
           var result=construction.PlaceSites(w,[new PlannedBuilding("1924-gamedata.base",new(near.X,y,near.Y),Quaternion.Identity)],false)[0];
           if(result is null)continue;
           build=result.Id;
           log($"LIMIT_BUILD START tick={w.Tick} owner={result.Owner} playerFaction={w.Player.Faction} site={result.Id} complete={result.Complete} progress={result.Progress} materials={string.Join(",",result.Materials.Select(m=>$"{m.Delivered}/{m.Required}"))}");
         }
         if(build is null){log("LIMIT_BUILD_BLOCK no placements accepted");done=true;}
         first=w.Tick;return;
       }
       if(w.Tick-first>=1200&&build is not null&&w.Buildings.Find(build) is {} site){
         log($"LIMIT_BUILD END tick={w.Tick} owner={site.Owner} site={site.Id} complete={site.Complete} progress={site.Progress} materials={string.Join(",",site.Materials.Select(m=>$"{m.Delivered}/{m.Required}"))}");done=true;
       }
       return;
     }
     if(first==0)
     {
       if(mode=="active"&&(a!=true||l!=true)||mode=="far"&&(a!=false||l!=false||q!=false))return;
       first=w.Tick;
     }
     if(w.Tick==first||w.Tick-first>=1200)
     {
       var wm=w.Machines.Find(well); var fm=w.Machines.Find(farm);
       log(FormattableString.Invariant($"LIMIT_ZONE mode={mode} tick={w.Tick} gameHours={w.GameHours:F5} active={a} loaded={l} requested={q} buildWell={w.Buildings.Find(well)?.Id??"absent"} machineWell={wm is not null} wellOut={wm?.Output?.Count} machineFarm={fm is not null} waterIn={fm?.Inputs.Where(x=>x.Takes("1914-gamedata.base")).Sum(x=>x.Count)}"));
       if(w.Tick!=first)done=true;
     }
   }
 }
}
