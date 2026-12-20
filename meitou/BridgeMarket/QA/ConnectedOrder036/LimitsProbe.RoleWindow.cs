using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="role_window")
       c.AddSystem("spec4-b1-role-window",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string ShopSite="18.35:17-rebirth-INGAME", Depot="2-zone18.35-INGAME", Water="1914-gamedata.base";
   bool prepared,done;
   long last;
   void End(string s){log("B1_ROLE_END "+s);done=true;}
   static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water&&i.Contents is null).Sum(i=>(long)i.Quantity);
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>() is not {} pop||w.SystemOf<ProductionSystem>() is not {} p||
       pop.Data.Sites.Count<=247||pop.Data.FactionOfSite(247)!=23){End("wrong host town");return;}
     if(w.Buildings.Find(Depot) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Complete:true,Record:"5351-furniture_otto.mod"} site)
       {End("no exact existing depot");return;}
     if(!prepared)
     {
       prepared=true;
       if(w.Machines.Find(Depot) is null)
       {
         var g=SaveGame.Load(save);
         if(!g.Zones.TryGetValue(site.Zone,out var z)||z.BuildingList?.Instances.FirstOrDefault(b=>b.Id==Depot&&b.Target==site.Record) is not {} inst)
           {End("no exact depot disk record");return;}
         var disk=z.File.Records.Where(x=>inst.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
           .SelectMany(x=>SaveInventory.Read(z.File,x)).ToArray();
         var owners=z.File.Records.Where(x=>inst.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.GamestateBuilding&&
             x.Strings.GetValueOrDefault("owner faction ID")==pop.Data.FactionId(site.Owner)).ToArray();
         if(owners.Length!=1||disk.Length==0||disk.Any(x=>x.BaseId!=Water||x.Quantity<=0))
           {End("disk owner or exact plain water inventory not attested");return;}
         if(p.Ensure(w,site) is not {Storage:{Items.Count:0}} m){End("no exact empty live store");return;}
         TownMachineSave.Restorer(g,pop.Data.Items)(new TownBuilding(site.Id,site.Record,site.Name,site.Position,0,false,false,[]){Zone=site.Zone},m);
         if(Count(m.Storage!)!=disk.Sum(x=>(long)x.Quantity)){End("persisted stock did not recover intact");return;}
         log($"B1_ROLE_DEPOT exactDisk={Count(m.Storage!)} owner={site.Owner} once=True");
       }
     }
     if(w.Tick<3000||w.Tick-last<600)return;last=w.Tick;
     var sellers=w.Squads.All.Where(s=>s.Shop?.Building==ShopSite&&s.Faction==23&&w.Characters.IsAlive(s.Leader)).ToArray();
     if(sellers.Length!=1||sellers[0].Shop is not {} shop||
        !w.Characters.TryResolveNext(sellers[0].Leader,out var ss)||w.Characters.Cold(ss) is not {IsPlayer:false})
       {if(w.Tick>=5400)End($"seller not loaded uniquely: {sellers.Length}");return;}
     var leader=sellers[0].Leader;
     var grids=shop.Containers.Select(id=>w.Fixtures.Find(id)?.Contents).ToArray();
     if(grids.Length==0||grids.Any(g=>g is null)||grids.Distinct(ReferenceEqualityComparer.Instance).Count()!=grids.Length||
        w.Machines.Find(Depot)?.Storage is not {} warehouse){if(w.Tick>=5400)End($"physical shop boxes incomplete {grids.Count(x=>x is not null)}/{grids.Length}");return;}
     var actors=w.Squads.All.Where(s=>s.Faction==23&&s.Shop is null).SelectMany(s=>s.Members).Distinct().Select(id=>(id,slot:w.Characters.TryResolveNext(id,out var k)?k:-1))
       .Where(x=>x.slot>=0&&w.Characters.IsAlive(x.id)&&x.id!=leader&&
        w.Characters.Cold(x.slot) is {IsPlayer:false,InCombat:false,Inventory:{}} a&&a.OrderQueue.Count==0)
       .Select(x=>(x.id,x.slot,dist:Vector3.Distance(w.Characters.Next[x.slot].Position,w.Characters.Next[ss].Position)))
       .Where(x=>x.dist<=700).OrderBy(x=>x.dist).Take(12).ToArray();
     const ulong Keep=3681820066925510661UL, Carry=3681820066925510662UL;
     var k=w.LastingIds.Find(new(Keep));var c=w.LastingIds.Find(new(Carry));
     string Task(CharacterId id)=>w.Characters.TryResolveNext(id,out var slot) ? w.Characters.Cold(slot)?.Running?.Row.ToString()??"idle":"not-live";
     string kt=Task(k),ct=Task(c);
     bool simultaneous=kt=="idle"&&ct=="idle";
     var sample=$"tick={w.Tick} seller={w.Characters.Cold(ss)?.LastingId.Value} keeper={Keep}:{kt} porter={Carry}:{ct} simultaneousIdle={simultaneous} stock={grids.Sum(g=>Count(g!))} depot={Count(warehouse)} observables={actors.Length}";
     if(simultaneous||w.Tick>=9600)End(sample);else log("B1_ROLE_SAMPLE "+sample);
   }
 }
}
