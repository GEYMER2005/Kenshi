using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="business_authority_stock")
       c.AddSystem("spec4-business-native-stock-read",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Depot="2-zone18.35-INGAME";
   bool closed;
   void End(string s){log("BUSINESS_READ_END "+s);closed=true;}
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<2100||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>() is not {} population||w.SystemOf<ProductionSystem>() is not {} production||
        w.Buildings.Find(Depot) is not {TownBuilt:true,Complete:true,Destroyed:false} site||w.ActiveZones?.Contains(site.Zone)!=true)
     {if(w.Tick>3500)End("exact active test depot or systems missing");return;}
     var data=population.Data;var town=site.TownSiteIndex;
     if(town<0||population.StatusOf(town).ToString()!="Loaded"||data.FactionOfSite(town)!=site.Owner)return;
     var ownerName=data.FactionId(site.Owner);
     if(string.IsNullOrEmpty(ownerName)){End("real site owner record unavailable");return;}
     if(w.Machines.Find(site.Id) is null)
     {
         var g=SaveGame.Load(save);
         if(!g.Zones.TryGetValue(site.Zone,out var z)||
            z.BuildingList?.Instances.FirstOrDefault(b=>b.Id==site.Id&&b.Target==site.Record) is not {} instance)
           {End("no exact prior native depot");return;}
         var disk=z.File.Records.Where(x=>instance.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
            .SelectMany(x=>SaveInventory.Read(z.File,x)).ToArray();
         var matched=z.File.Records.Where(x=>instance.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.GamestateBuilding&&
                 x.Strings.GetValueOrDefault("owner faction ID")==ownerName).Count();
         if(matched!=1||disk.Length==0||production.Ensure(w,site) is not {Data.IsStorage:true,Storage:{Items.Count:0}} loadedSite)
           {End("prior depot records ambiguous; no source reconstruction");return;}
         TownMachineSave.Restorer(g,data.Items)(new TownBuilding(site.Id,site.Record,site.Name,site.Position,0,false,false,[]){Zone=site.Zone},loadedSite);
         if(disk.Sum(x=>x.Quantity)!=loadedSite.Storage!.Items.Sum(x=>x.Quantity)){End("scoped test resume disagreed with native saved quantity");return;}
         log($"BUSINESS_READ_QA_SCOPE native disk fixture owner={ownerName} physical={disk.Sum(x=>x.Quantity)} once=True");
     }
     var counters=w.Squads.All.Where(s=>s.Faction==site.Owner&&w.Characters.IsAlive(s.Leader)).Select(s=>s.Shop?.Building)
                    .OfType<string>().Where(x=>x.Length>0).Distinct(StringComparer.Ordinal).ToArray();
     if(counters.Length==0){End("no exact merchant fixture");return;}
     int accepted=0,deniedWrongOwner=0;
     foreach(string counter in counters)
     {
         var rights=new ManagedBusinessStock.Authority("qa-authorized",counter,ownerName,[site.Id],[]);
         var actual=ManagedBusinessStock.Read(w,rights);
         var wrong=ManagedBusinessStock.Read(w,rights with {OwnerRecord="not-the-attested-native-owner"});
         if(!wrong.Attested)deniedWrongOwner++;
         if(actual.Attested)accepted++;
         log($"BUSINESS_READ_COUNTER native={counter} attested={actual.Attested} variants={actual.Stock?.Rows.Count} depotUnits={actual.Stock?.Rows.Sum(x=>x.Depot)} shelfUnits={actual.Stock?.Rows.Sum(x=>x.Shelf)} wrongOwnerRejected={!wrong.Attested} reason={actual.Reason}");
     }
     End($"pass={accepted>0&&deniedWrongOwner==counters.Length} accepted={accepted} wrongOwnerDenied={deniedWrongOwner}/{counters.Length} commercialMutation=False");
   }
 }
}