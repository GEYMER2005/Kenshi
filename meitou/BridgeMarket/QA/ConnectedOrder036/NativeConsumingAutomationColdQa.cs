using System;
using System.IO;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_consuming_automation_cold")
       c.AddSystem("spec4-native-consuming-automation-cold",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Fed="2-zone18.35-INGAME",Empty="3-zone18.35-INGAME",Sku="584-gamedata.base",Building="62379-rebirth.mod";
   bool closed;
   public void SlowWorld(World w) {
      if(closed||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      if(w.Buildings.Find(Fed) is not {Record:Building} f||w.Buildings.Find(Empty) is not {Record:Building} e||
         w.Machines.Find(Fed) is not {Output:{} o,Inputs.Length:1} fm||w.Machines.Find(Empty) is not {Output:{} eo,Inputs.Length:1} em) {
         if(w.Tick<3000)return;
         closed=true;log("OFFAUTO_COLD_END pass=False physical paired native sites not resolved");return;
      }
      var native=SaveGame.Load(save);
      int Disk(string site) {
         if(!native.Zones.TryGetValue(f.Zone,out var z)||
           z.BuildingList?.Instances.Where(x=>x.Id==site&&x.Target==Building).Take(2).ToArray() is not {Length:1} fields)return -1;
         return z.File.Records.Where(x=>fields[0].States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
                 .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(x=>x.Section=="out"&&x.BaseId==Sku).Sum(x=>x.Quantity);
      }
      int df=Disk(Fed),de=Disk(Empty);
      float input=fm.Inputs[0].Count+fm.Inputs[0].Level,blank=em.Inputs[0].Count+em.Inputs[0].Level;
      bool pass=f.Zone==e.Zone&&f.Owner==e.Owner&&f.Owner==w.Player.Faction&&o.Recipe.Item==Sku&&eo.Recipe.Item==Sku&&
          df==1&&de==0&&o.Count==1&&eo.Count==0&&input<0.031f&&blank==0&&fm.Operators==0&&em.Operators==0;
      closed=true;log($"OFFAUTO_COLD_END pass={pass} nativeFed={o.Count} diskFed={df} nativeEmpty={eo.Count} diskEmpty={de} inputRemaining={input:R} blankInput={blank:R} noReplayOrHydration=True");
   }
 }
}
