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
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_medical_cold"&&
      ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_CRAFT_EXPECTED_ACTOR"),out var actor)&&actor!=0&&
      int.TryParse(Environment.GetEnvironmentVariable("BRIDGE_CRAFT_EXPECTED_QTY"),out var qty)&&qty>0)
       c.AddSystem("spec4-native-medical-cold",_=>new Probe(c.Log,save,actor,qty),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,ulong actor,int qty):IItemCreatedObserver
 {
   const string Sku="515-gamedata.base"; int created; bool complete;
   bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&
     string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
   public void Created(World w,in ItemCreated native) {
      if(Scope(w)&&native.Kind==ItemCreatedKind.Crafted&&native.Item.Record==Sku)created+=native.Item.Quantity;
   }
   public void SlowWorld(World w) {
      if(complete||w.Tick<1000||!Scope(w))return;
      var id=w.LastingIds.Find(new(actor));
      if(!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag}) {
        if(w.Tick<3000)return;
        complete=true;log("MEDICAL_COLD_END pass=False missing exact native actor");return;
      }
      var count=bag.All().Where(x=>x.Record==Sku).Sum(x=>x.Quantity);
      if(w.Tick<1800&&count==qty&&created==0)return;
      complete=true;log($"MEDICAL_COLD_END pass={count==qty&&created==0} sku={Sku} observed={count} expected={qty} repeatedNativeCraft={created} noMutation=True");
   }
 }
}
