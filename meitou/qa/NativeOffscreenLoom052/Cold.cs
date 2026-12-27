using System;
using System.IO;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;
namespace LivingEconomyBridge.Qa;

internal sealed class Cold(Action<string> log,string save,string fed,string blank):ITickSystem,IWorldReady
 {
   const string Sku="584-gamedata.base",Building="62379-rebirth.mod";
   bool closed, enabled;
   public void Ready(World w,bool fromSave) => enabled=fromSave && string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
   public void SlowWorld(World w) {
      if(!enabled||closed||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      if(w.Buildings.Find(fed) is not {Record:Building} f||w.Buildings.Find(blank) is not {Record:Building} e||
         w.Machines.Find(fed) is not {Output:{} o,Inputs.Length:1} fm||w.Machines.Find(blank) is not {Output:{} eo,Inputs.Length:1} em) {
         if(w.Tick<3000)return;
         closed=true;log("OFFAUTO052_COLD_END pass=False physical paired native sites not resolved");return;
      }
      SaveGame native;
      try{native=SaveGame.Load(save);}catch(Exception fault)when(fault is IOException or ArgumentException or InvalidOperationException)
      {closed=true;log("OFFAUTO052_COLD_END pass=False native save parse: "+fault.GetType().Name);return;}
      int Disk(string site) {
         if(!native.Zones.TryGetValue(f.Zone,out var z)||
           z.BuildingList?.Instances.Where(x=>x.Id==site&&x.Target==Building).Take(2).ToArray() is not {Length:1} fields)return -1;
         return z.File.Records.Where(x=>fields[0].States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
                 .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(x=>x.Section=="out"&&x.BaseId==Sku).Sum(x=>x.Quantity);
      }
      int df=Disk(fed),de=Disk(blank);
      float input=fm.Inputs[0].Count+fm.Inputs[0].Level,emptyInput=em.Inputs[0].Count+em.Inputs[0].Level;
      bool pass=f.Zone==e.Zone&&f.Owner==e.Owner&&f.Owner==w.Player.Faction&&o.Recipe.Item==Sku&&eo.Recipe.Item==Sku&&
          df==1&&de==0&&o.Count==1&&eo.Count==0&&input<0.031f&&emptyInput==0&&fm.Operators==0&&em.Operators==0;
      closed=true;log($"OFFAUTO052_COLD_END pass={pass} nativeFed={o.Count} diskFed={df} nativeEmpty={eo.Count} diskEmpty={de} inputRemaining={input:R} blankInput={emptyInput:R} noReplayOrHydration=True");
   }
 }
