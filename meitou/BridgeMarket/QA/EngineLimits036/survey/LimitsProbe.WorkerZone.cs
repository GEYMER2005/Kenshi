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
      mode is "stock_near" or "stock_far" or "stock_far_cold")
     c.AddSystem("civic-worker-zone-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Id="1-zone18.35-INGAME", Stone="1515-gamedata.base";
   bool done,ordered,ready;
   long start, sampleAt;
   int attempts;
   void End(string s){log("SURVEY_ZONE_END "+s);done=true;}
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
     var b=w.Buildings.Find(Id); if(b is null){End("no verified building");return;}
     var zone=WorldLayout.ZoneOf(b.Position.X,b.Position.Z);
     bool? a=w.ActiveZones?.Contains(zone),l=w.LoadedZones?.Contains(zone),q=w.RequestedZones?.Contains(zone);
     var worker=w.LastingIds.Find(new(5287076364527075330UL));
     var m=w.Machines.Find(Id);
     CharacterCold? npc=null;
     if(!worker.IsNone&&w.Characters.TryResolveNext(worker,out var i))npc=w.Characters.Cold(i);
     bool live=npc is {IsPlayer:false};
     bool working=live&&npc!.Operating&&npc.Running is {Row:TaskType.OperateMachinery,Site:var ownSite}&&ownSite==Id&&m?.Operators==1;
     if(mode!="stock_far_cold"&&!ordered&&w.Tick>=3000&&a==true&&live)
     {
       ordered=true;
       var restore=Restore(w,1);
       var o=w.GiveOrder(worker,TaskType.OperateMachinery,site:Id);
       log($"SURVEY_ZONE_ORDER mode={mode} tick={w.Tick} result={restore} native={o}");
       return;
     }
     if(working&&!ready){ready=true;log($"SURVEY_ZONE_GO mode={mode} tick={w.Tick} frac={m?.Output?.Progress}");}
     bool valid=mode=="stock_near"?working&&a==true&&l==true:
         (mode=="stock_far_cold"||ready)&&a==false&&l==false&&q==false;
     if(start==0&&!valid)
     {if(w.Tick>=9000)End($"mode={mode} start_not_reached ready={ready} active={a} loaded={l} requested={q} workerLive={live}"); return;}
     if(start==0)start=w.Tick;
     if(w.Tick<sampleAt)return;
     sampleAt=w.Tick+600;
     bool stored=w.Platoons.All.Any(p=>p.Stored?.Members.Any(x=>x.Cold.LastingId.Value==5287076364527075330UL)==true);
     var sample=FormattableString.Invariant($"mode={mode} tick={w.Tick} hours={w.GameHours:F5} delta={w.Tick-start} a={a} l={l} q={q} workerLive={live} stored={stored} atMachine={working} job={npc?.Running?.Row} machine={m is not null} operators={m?.Operators} out={m?.Output?.Count} frac={m?.Output?.Progress} farEnabled={w.SystemOf<ProductionSystem>()?.UnloadedProduction} restoreCalls={attempts}");
     if(w.Tick-start>=3600)End(sample);else log("SURVEY_ZONE_SAMPLE "+sample);
   }
 }
}
