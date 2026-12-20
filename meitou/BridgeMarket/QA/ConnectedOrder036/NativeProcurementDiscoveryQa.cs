using System;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_procurement_discovery")
       c.AddSystem("spec4-live-supplier-catalog",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   bool done;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<900||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     done=true;
     if(w.SystemOf<PopulationSystem>()?.Data is not {} d){log("PROCURE_END data absent");return;}
     var target=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Complete&&!s.Destroyed&&w.ActiveZones?.Contains(s.Zone)==true&&
         w.Machines.Find(s.Id) is {Data.IsStorage:true,Storage:{}}).OrderBy(s=>s.Id,StringComparer.Ordinal).FirstOrDefault();
     if(target is null){log("PROCURE_END no attested active own native storage");return;}
     var owner=d.FactionId(target.Owner);
     if(string.IsNullOrEmpty(owner)){log("PROCURE_END destination faction key unresolved");return;}
     var items=WorldStockObservation.Scan(w).Where(s=>s.Complete).SelectMany(s=>s.Lots)
         .Select(x=>x.Evidence.Record).Distinct(StringComparer.Ordinal).ToArray();
     long existingCash=w.Player.Money;
     var queries=items.Select(sku=>(sku,r:ProcurementDiscovery.Scan(w,new(target.Id,owner,sku,1,existingCash))))
          .Where(x=>x.r.DestinationMatched&&x.r.Offers.Count>0).ToArray();
     foreach(var q in queries.Take(5)) {
        var o=q.r.Offers[0];
        log($"PROCURE_CANDIDATE item={q.sku} source={o.Counter} units={o.Units} baseQuote={o.NativeBaseTotal} distance={o.Distance:F1} otherOffers={q.r.Offers.Count-1}");
     }
     var refused=items.Length==0?null:ProcurementDiscovery.Scan(w,new(target.Id,owner+"-wrong-owner",items[0],1,existingCash));
     log($"PROCURE_END matchingGoods={queries.Length} auditedRecords={items.Length} wrongOwnerRefused={refused is {DestinationMatched:false}} walletUnchanged={w.Player.Money==existingCash} observationOnly=True");
   }
 }
}
