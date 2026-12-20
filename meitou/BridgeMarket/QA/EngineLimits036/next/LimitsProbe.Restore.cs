using System.Collections.Generic;
using System;
using System.IO;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="town_stock_restore")
     c.AddSystem("civic-stock-restoration-probe",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Id="1-zone18.35-INGAME", Stone="1515-gamedata.base";
   bool attempted,done;
   long start;
   void End(string s){log("QANEXT_RESTORE_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     var site=w.Buildings.Find(Id);
     if(attempted)
     {
       if(w.Tick-start<600)return;
       var m=w.Machines.Find(Id);
       End($"tick={w.Tick} owner={site?.Owner} output={m?.Output?.Count} fraction={m?.Output?.Progress} operators={m?.Operators} noSecondRestore=True");
       return;
     }
     if(site is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Complete:true,Record:"1509-gamedata.base"}||
       site.Owner==w.Player.Faction||w.Machines.Find(Id) is not null||
       w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<PopulationSystem>()?.Data is not {} pd)
       {End("scope or prior-lazy-registration mismatch");return;}
     var g=SaveGame.Load(save);
     if(!g.Zones.TryGetValue(site.Zone,out var z)||z.BuildingList?.Instances.FirstOrDefault(b=>b.Id==Id) is not {} instance)
       {End("no unique save fixture");return;}
     var state=z.File.Records.SingleOrDefault(r=>r.RecordType==FcsRecordType.GamestateBuilding&&r.StringId==Id+"-S23");
     if(state?.Bools.GetValueOrDefault("meitou town built")!=true||
        state.Strings.GetValueOrDefault("owner faction ID")!=pd.FactionId(site.Owner))
       {End("saved town owner did not match");return;}
     var units=z.File.Records.Where(r=>r.RecordType==FcsRecordType.InventoryState&&instance.States.Contains(r.StringId))
       .SelectMany(r=>SaveInventory.Read(z.File,r)).Where(i=>i.BaseId==Stone&&i.Section=="out").Sum(i=>i.Quantity);
     if(units!=1){End($"saved output must be exact, was {units}");return;}
     attempted=true;start=w.Tick;
     if(p.Ensure(w,site) is not {Output:{Count:0} output} mine||output.Recipe.Item!=Stone){End("new machine was not empty native quarry");return;}
     var key=new TownBuilding(site.Id,site.Record,site.Name,site.Position,0,false,false,[]){Zone=site.Zone};
     TownMachineSave.Restorer(g,pd.Items)(key,mine);
     log($"QANEXT_RESTORE_START tick={w.Tick} owner={site.Owner} item={Stone} diskUnits={units} oldRuntimeCount=0 output={output.Count} fraction={output.Progress} operators={mine.Operators} usingNativeRestorer=True");
   }
 }
}
