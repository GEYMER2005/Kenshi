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
      mode=="post_visits")
     c.AddSystem("civic-stock-visit-probe",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Id="1-zone18.35-INGAME", Stone="1515-gamedata.base";
   bool done;
   int stage;
   int attempts;
   void End(string s){log("SURVEY_VISIT_END "+s);done=true;}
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
     if(w.Buildings.Find(Id) is not {} b){End("no exact site");return;}
     var courier=w.LastingIds.Find(new(5287076364527075332UL));
     if(!w.Characters.TryResolveNext(courier,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag}){if(w.Tick>2000)End("no same lawful courier");return;}
     var zone=WorldLayout.ZoneOf(b.Position.X,b.Position.Z);
     bool a=w.ActiveZones?.Contains(zone)==true,l=w.LoadedZones?.Contains(zone)==true,q=w.RequestedZones?.Contains(zone)==true;
     if(stage%2==0?!(a&&l&&q):(a||l||q))return;
     string call=stage%2==0?Restore(w,0):"FAR_NO_RESTORE";
     var m=w.Machines.Find(Id);
     int qty=Count(bag);int? output=m?.Output?.Count;
     if(qty!=1||(stage%2==0&&output!=0)||output>0){End($"pass=False stage={stage} qty={qty} out={output} call={call}");return;}
     log($"SURVEY_VISIT_STAGE id={stage} tick={w.Tick} active={a} loaded={l} requested={q} qty={qty} out={output} restore={call} calls={attempts} owner={b.Owner}");
     if(stage==4)End($"pass=True visits=2 stable=5287076364527075332 qty={qty} out={output} calls={attempts}");
     ++stage;
   }
 }
}
