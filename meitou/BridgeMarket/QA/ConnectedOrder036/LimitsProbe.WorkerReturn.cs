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
      mode=="work_return")
     c.AddSystem("bridge-a2-worker-boundary",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Id="1-zone18.35-INGAME", Stone="1515-gamedata.base";
   bool done,ordered,ready,askedReturn;
   long awaySince,returned,lastWork,lastDelta;
   double lastQty=-1;
   string? lastFlags;
   const ulong Worker=5287076364527075330UL;
   int attempts;
   void End(string s){log("A2_END "+s);done=true;}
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
     if(w.Buildings.Find(Id) is not {} b){End("no verified building");return;}
     var zone=WorldLayout.ZoneOf(b.Position.X,b.Position.Z);
     bool? a=w.ActiveZones?.Contains(zone),l=w.LoadedZones?.Contains(zone),q=w.RequestedZones?.Contains(zone);
     var worker=w.LastingIds.Find(new(Worker));var m=w.Machines.Find(Id);
     CharacterCold? npc=null;
     if(!worker.IsNone&&w.Characters.TryResolveNext(worker,out var i))npc=w.Characters.Cold(i);
     bool live=npc is {IsPlayer:false}&&w.Characters.IsAlive(worker);
     bool working=live&&npc!.Operating&&npc.Running is {Row:TaskType.OperateMachinery,Site:var ownSite}&&ownSite==Id&&m?.Operators==1;
     if(!ordered&&w.Tick>=3000&&a==true&&live){
       ordered=true;var restored=Restore(w,1);var order=w.GiveOrder(worker,TaskType.OperateMachinery,site:Id);
       log($"A2_ORDER tick={w.Tick} result={restored} order={order}");return;
     }
     if(!ordered){if(w.Tick>4800)End("no working actor");return;}
     if(working)lastWork=w.Tick;
     double now=m?.Output is {} o?o.Count+(double)o.Progress:-1;
     if(now>lastQty&&lastQty>=0)lastDelta=w.Tick;
     lastQty=now;
     string flags=$"{a}/{l}/{q} live={live} actual={working} job={npc?.Running?.Row} m={m is not null} ops={m?.Operators}";
     if(ready&&flags!=lastFlags){lastFlags=flags;log(FormattableString.Invariant($"A2_EDGE tick={w.Tick} hour={w.GameHours:F5} {flags} out={now:F8} lastWork={lastWork} lastDelta={lastDelta}"));}
     if(!ready&&working){ready=true;log($"A2_GO tick={w.Tick}");}
     if(!ready){if(w.Tick>7000)End("no native operator");return;}
     if(!askedReturn&&a==false&&l==false&&q==false&&!live)
     {
       if(awaySince==0)awaySince=w.Tick;
       if(w.Tick-awaySince>=600){
         askedReturn=true;
         log($"A2_RETURN tick={w.Tick} kept={w.LastingIds.KeptIds().Contains(new(Worker))} lastWork={lastWork} lastDelta={lastDelta}");
       }
     }
     if(askedReturn&&returned==0&&a==true&&l==true&&q==true){
       returned=w.Tick;
       log($"A2_BACK tick={returned} kept={w.LastingIds.KeptIds().Contains(new(Worker))} live={live}");
     }
     if(returned!=0&&(working||w.Tick-returned>=3600)){
       End($"tick={w.Tick} returned={returned} firstAfter={(working?w.Tick:0)} live={live} job={npc?.Running?.Row} lastWork={lastWork} lastDelta={lastDelta} machine={m is not null} attempts={attempts}");return;
     }
     if(w.Tick>17000)End($"phase timeout tick={w.Tick} ready={ready} awaySince={awaySince} returned={returned}");
   }
 }
}
