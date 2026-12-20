using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      mode is "restore_take" or "post_take")
     c.AddSystem("civic-stock-extraction-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Id="1-zone18.35-INGAME", Stone="1515-gamedata.base";
   bool done,take;
   long start, took;
   CharacterId courier=CharacterId.None;
   ulong stable;
   int attempts;
   void End(string s){log("SURVEY_RESTORE_END "+s);done=true;}
   static int Count(Inventory b)=>b.Items.Where(i=>i.Record==Stone).Sum(i=>i.Quantity)+(b.Backpack?.Contents?.Items.Where(i=>i.Record==Stone).Sum(i=>i.Quantity)??0);
   string Restore(World w, int expected)
   {
     if(w.Machines.Find(Id) is not null)return "SKIP_LIVE";
     if(w.Buildings.Find(Id) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Complete:true,Record:"1509-gamedata.base"} b||
       b.Owner==w.Player.Faction||w.SystemOf<ProductionSystem>() is not {} p||
       w.SystemOf<PopulationSystem>()?.Data is not {} pd)return "SCOPE";
     var g=SaveGame.Load(save);
     if(!g.Zones.TryGetValue(b.Zone,out var z)||z.BuildingList?.Instances.FirstOrDefault(x=>x.Id==Id) is not {} instance)return "NO_RECORD";
     var state=z.File.Records.SingleOrDefault(r=>r.RecordType==FcsRecordType.GamestateBuilding&&r.StringId==Id+"-S23");
     if(state?.Bools.GetValueOrDefault("meitou town built")!=true||
        state.Strings.GetValueOrDefault("owner faction ID")!=pd.FactionId(b.Owner))return "OWNER";
     var disk=z.File.Records.Where(r=>r.RecordType==FcsRecordType.InventoryState&&instance.States.Contains(r.StringId))
       .SelectMany(r=>SaveInventory.Read(z.File,r)).Where(i=>i.BaseId==Stone&&i.Section=="out").Sum(i=>i.Quantity);
     if(disk!=expected)return $"DISK_{disk}_EXPECTED_{expected}";
     if(p.Ensure(w,b) is not {Output:{Count:0} output} mine||output.Recipe.Item!=Stone)return "NOT_EMPTY_RECIPE";
     TownMachineSave.Restorer(g,pd.Items)(new TownBuilding(b.Id,b.Record,b.Name,b.Position,0,false,false,[]){Zone=b.Zone},mine);
     ++attempts;
     return $"RESTORED disk={disk} live={output.Count}";
   }
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.Buildings.Find(Id) is not {} b){End("no owned fixture");return;}
     if(start==0)
     {
       var players=Enumerable.Range(0,w.Characters.HighWater).Where(i=>w.Characters.Next[i].Alive&&w.Characters.Cold(i) is {IsPlayer:true,Inventory:{}}).
        Select(i=>(idx:i,qty:Count(w.Characters.Cold(i)!.Inventory!),d:Vector3.Distance(w.Characters.Next[i].Position,b.Position))).ToArray();
       if(players.Length!=2||players.Sum(x=>x.qty)!=(mode=="restore_take"?0:1)){End("not initial inventory");return;}
       var sel=players.Where(x=>x.qty==(mode=="restore_take"?0:1)).OrderBy(x=>x.d).First();
       courier=w.Characters.IdOf(sel.idx);stable=w.LastingIds.GetOrGive(courier).Value;start=w.Tick;
       var attempt=Restore(w,mode=="restore_take"?1:0);
       log($"SURVEY_RESTORE_START mode={mode} tick={w.Tick} stable={stable} carrier={sel.qty} dist={sel.d:F1} owner={b.Owner} result={attempt}");
       if(!attempt.StartsWith("RESTORED",StringComparison.Ordinal)){End(attempt);return;}
       if(mode=="restore_take")
       {
          var spot=new Vector2(b.Position.X+20,b.Position.Z);
          if(!WalkableSpots.Nearest(w.Walkability,spot,out var near,48) || WalkableSpots.GroundLevel(w.Walkability,near) is not {} y){End("no reachable approach");return;}
          var order=w.GiveOrder(courier,TaskType.MoveCusOrdered,point:new(near.X,y,near.Y));
          log($"SURVEY_RESTORE_MOVE native={order}");
       }
       return;
     }
     if(!w.Characters.TryResolveNext(courier,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag}||
        w.Machines.Find(Id) is not {Output:{} o} mine){End("lost courier or machine");return;}
     var gap=Vector3.Distance(w.Characters.Next[slot].Position,b.Position);
     if(mode=="post_take")
     {
       if(w.Tick-start>=600)End($"mode={mode} pass={Count(bag)==1&&o.Count==0&&attempts==1} stable={stable} bag={Count(bag)} output={o.Count} attempts={attempts} owner={b.Owner}");
       return;
     }
     if(!take&&gap<=45)
     {
       take=true;took=w.Tick;
       w.Defer(new TakeFromMachine(courier,Id,-2,Count:1){Tick=w.Tick+1});
       log($"SURVEY_RESTORE_TAKE tick={w.Tick} distance={gap:F1} carrier={Count(bag)} output={o.Count}");
     }
     if(take&&Count(bag)==1&&o.Count==0)
     {
       string second=Restore(w,1), third=Restore(w,1);
       End($"mode={mode} pass={o.Count==0&&attempts==1&&second=="SKIP_LIVE"&&third=="SKIP_LIVE"} tick={w.Tick} stable={stable} bag={Count(bag)} output={o.Count} second={second} third={third} attempts={attempts} owner={b.Owner}");return;
     }
     if(take&&w.Tick-took>=240||w.Tick-start>=5400)End($"mode={mode} pass=False tick={w.Tick} gap={gap:F1} attempted={take} bag={Count(bag)} output={o.Count}");
   }
 }
}
