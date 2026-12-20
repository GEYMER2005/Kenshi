using System;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var item=Environment.GetEnvironmentVariable("LEB_QA_PROCUREMENT_ITEM");
   var site=Environment.GetEnvironmentVariable("LEB_QA_PROCUREMENT_SITE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      !string.IsNullOrWhiteSpace(item)&&!string.IsNullOrWhiteSpace(site)&&
      long.TryParse(Environment.GetEnvironmentVariable("LEB_QA_PROCUREMENT_BALANCE"),out var wallet)&&wallet>=0&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_procure_cold")
       c.AddSystem("spec4-procurement-cold-observation",_=>new Probe(c.Log,save,item,site,wallet),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string item,string site,long wallet):ITickSystem
 {
   bool done;
   long Count(Inventory g)=>g.All().Where(x=>x.Record==item).Sum(x=>(long)x.Quantity);
   public void SlowWorld(World w)
   {
     if(done||w.Tick<240||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(actor,out var i)||actor.IsNone||
        w.Characters.Cold(i) is not {IsPlayer:true,Inventory:{} bag})return;
     var building=w.Buildings.Find(site);
     if(building is not {Complete:true,Destroyed:false}||building.Owner!=w.Player.Faction||
        w.Machines.Find(site) is not {Data.IsStorage:true,Storage:{}} m||m.Storage is not {} stock)
     {if(w.Tick>3500){done=true;log("PROCURE_COLD_END exact native receiving storage unavailable, no mutation");}return;}
     bool pass=Count(stock)==2&&Count(bag)==0&&w.Player.Money==wallet;
     done=true;log($"PROCURE_COLD_END pass={pass} sameNativeSite={site} item={item} stored={Count(stock)} carrier={Count(bag)} buyerCats={w.Player.Money}; observation only");
   }
 }
}
