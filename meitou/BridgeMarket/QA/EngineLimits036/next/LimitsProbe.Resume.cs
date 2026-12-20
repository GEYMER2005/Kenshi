using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="town_recover")
      c.AddSystem("civic-recovery-probe",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Mine="1509-gamedata.base", Mat="580-gamedata.base";
   static int Count(Inventory b)=>b.Items.Where(i=>i.Record==Mat).Sum(i=>i.Quantity)+(b.Backpack?.Contents?.Items.Where(i=>i.Record==Mat).Sum(i=>i.Quantity)??0);
   long first,next;
   const ulong OriginalBuilder=5287076364527075330UL;
   CharacterId builder=CharacterId.None;
   ulong stable;
   string? site;
   bool done;
   void End(string s){log("QANEXT_RECOVERY_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(first==0)
     {
       if(w.Tick<3000)return;
       var sites=w.Buildings.All.Where(s=>s.LevelPlacement is null && s.Record==Mine && s.TownBuilt && s.TownSiteIndex==247).ToArray();
       if(sites.Length!=1){End("expected one short town mine");return;}
       var b=sites[0];
       if(b.Complete||b.Owner==w.Player.Faction||b.Materials.Length!=1||b.Materials[0].Item!=Mat||
          b.Materials[0].Delivered!=2||b.Materials[0].Required!=3){End("not the exact missing unit control");return;}
       if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||w.ActiveZones?.Contains(WorldLayout.ZoneOf(b.Position.X,b.Position.Z))!=true){if(w.Tick>=4200)End("town zone is not active");return;}
       var id=w.LastingIds.Find(new(OriginalBuilder));
       if(id.IsNone||!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
         w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Inventory:{} bag} npc||npc.Faction!=b.Owner){if(w.Tick>=4200)End("original builder not ready");return;}
       if(Count(bag)!=1){End($"saved builder material was {Count(bag)}, expected exactly one");return;}
       builder=id;stable=OriginalBuilder;site=b.Id;first=w.Tick;
       var before=npc.Running?.Row;
       var order=w.GiveOrder(builder,TaskType.Build,site:site);
       log($"QANEXT_RECOVERY_START tick={first} site={site} materials=2/3 initialProgress={b.Progress} owner={b.Owner} actor={stable} bag=1 previousTask={before} order={order}");
       return;
     }
     if(site is null||w.Buildings.Find(site) is not {} current){End("site vanished");return;}
     string state="actor unavailable";
     if(w.Characters.TryResolveNext(builder,out var afterSlot)&&w.Characters.Cold(afterSlot) is {IsPlayer:false,Inventory:{} afterBag} afterNpc)
     {
       int n=Count(afterBag);
       state=$"actor={stable} bag={n} task={afterNpc.Running?.Row} distance={Vector3.Distance(w.Characters.Next[afterSlot].Position,current.Position):F1}";
     }
     string sample=$"tick={w.Tick} site={site} owner={current.Owner} complete={current.Complete} progress={current.Progress} mats={current.Materials[0].Delivered}/{current.Materials[0].Required} {state}";
     if(current.Complete||w.Tick-first>=4800)End(sample);
     else if(w.Tick>=next){next=w.Tick+600;log("QANEXT_RECOVERY_SAMPLE "+sample);}
   }
 }
}
