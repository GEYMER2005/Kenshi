using System;
using System.IO;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_consuming_automation_census")
       c.AddSystem("spec4-native-consuming-automation-census",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   bool done;
   public void SlowWorld(World w) {
      if(done||w.Tick<700||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
         EconomicDefinitions.Scan(w) is not {} catalogue||w.SystemOf<ProductionSystem>() is not {} native)return;
      done=true;
      var defs=catalogue.Recipes.Where(r=>r.Valid&&r.Kind=="producer"&&r.Lane==EconomicDefinitions.WorkLane.Unattended&&
          r.Output is not null&&r.OutputCapacity is >0&&native.Data(r.Site) is {IsProducer:true,Unattended:true,Farm:null,Craft:null}).ToArray();
      var consuming=defs.Where(r=>r.Inputs.Any(x=>x.Rate>0)).ToArray();
      foreach(var r in consuming.Take(50))log($"AUTOMATION_CENSUS_CANDIDATE site={r.Site} output={r.Output} cap={r.OutputCapacity} inputs={string.Join(",",r.Inputs.Select(x=>$"{x.Item}:{x.Rate}"))}");
      log($"AUTOMATION_CENSUS_END actualLoadedDefinitions={catalogue.BuildingRecords} nativeUnattendedOutputDefs={defs.Length} withInput={consuming.Length} noWritesNotProduction=True");
   }
 }
}
