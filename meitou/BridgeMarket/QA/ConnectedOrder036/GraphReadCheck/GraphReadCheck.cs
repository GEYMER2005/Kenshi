using System;
using System.IO;
using System.Linq;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Modding;
using Meitou.Simulation;
public sealed class GraphReadCheck : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var m=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&m is ("graph_base" or "graph_workshop"))
     ctx.AddSystem("read-only-graph-acceptance",_=>new Check(ctx.Log,p,m),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):ITickSystem {
   bool done;
   public void SlowWorld(World w) {
     if(done||w.Tick<120||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save)return;
     var s=EconomicDefinitions.Scan(w);
     if(s is null)return;
     done=true;
     var med=s.Recipes.Where(r=>r.BuildingRecord=="2267-gamedata.base"&&r.Output=="515-gamedata.base").ToArray();
     bool exactMed=med.Length==1&&med[0].Capability==EconomicDefinitions.DefinitionCapability.NativeCraftQueue&&
       med[0].Inputs.Count==2&&med[0].Inputs.Select(x=>x.NativeSlot).SequenceEqual(new int?[]{0,1})&&
       med[0].Inputs.Select(x=>x.Item).OrderBy(x=>x).SequenceEqual(new[]{"1965-gamedata.base","584-gamedata.base"});
     bool noStoreProcess=s.Recipes.Where(x=>x.Kind=="storage").All(x=>x.Capability==EconomicDefinitions.DefinitionCapability.InspectOnly);
     var autop=s.Recipes.Where(x=>x.Capability==EconomicDefinitions.DefinitionCapability.NativeAutomaticProduction).ToArray();
     var bills=s.Construction.Where(x=>x.Capability==EconomicDefinitions.DefinitionCapability.ExactConstructionBill).ToArray();
     log($"GRAPH_RESULT mode={mode} records={s.BuildingRecords} nativeCraft={s.Recipes.Count(x=>x.Capability==EconomicDefinitions.DefinitionCapability.NativeCraftQueue)} auto={autop.Length} bills={bills.Length} med={exactMed} overcountedStorage={!noStoreProcess} changes=none");
     log("GRAPH_AUTO "+string.Join(",",autop.Select(x=>$"{x.BuildingRecord}:{x.Output}:{x.Inputs.Count}:{x.NativePowerOutput}")));
     log("GRAPH_MED "+string.Join("|",med.Select(r=>$"{r.BuildingRecord}:{r.Output}:{r.Valid}:{r.Capability}:{r.NativeCraftSections}:{string.Join(",",r.Inputs.Select(i=>i.Item+":"+i.Rate))}")));

     var synthetic=new EconomicDefinitions.Input[]{new("verified-item-1",1,"per-item",0,10),new("verified-item-2",1,"per-item",1,10)};
     bool zeroRateRejected=!EconomicDefinitions.CraftShapeEligible(true,true,0,2,2,synthetic);
     var incomplete=new[]{synthetic[0],synthetic[1] with {Capacity=null}};
     bool incompleteSlotRejected=!EconomicDefinitions.CraftShapeEligible(true,true,1,2,2,incomplete);
     bool completeShapeAccepted=EconomicDefinitions.CraftShapeEligible(true,true,1,2,2,synthetic);
     log($"GRAPH_SHAPE zeroRateRejected={zeroRateRejected} incompleteSlotRejected={incompleteSlotRejected} completeShapeAccepted={completeShapeAccepted} unitTestNotGameplay=True");
     log($"GRAPH_END pass={exactMed&&noStoreProcess&&autop.Length>0&&bills.Length>0&&zeroRateRejected&&incompleteSlotRejected&&completeShapeAccepted}");
   }
 }
}
