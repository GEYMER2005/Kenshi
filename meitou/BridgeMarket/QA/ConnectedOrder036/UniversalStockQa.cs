using System;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
  public void Initialize(ModContext c)
  {
    var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
    if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
       Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="discover_stock")
       c.AddSystem("spec4-universal-stock-observation",_=>new Probe(c.Log,save),SystemAnchor.End);
  }
  sealed class Probe(Action<string> log,string save):ITickSystem
  {
    bool ran;
    public void SlowWorld(World w)
    {
      if(ran||w.Tick<900||w.Settings.Server is not null||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      ran=true;
      var counters=WorldStockObservation.Scan(w);
      foreach(var h in counters.OrderByDescending(c=>c.Lots.Count).Take(12))
        log($"STOCK_OBS counter={h.Building} owner={h.Owner} complete={h.Complete} grids={h.ObservedContainers}/{h.ExpectedContainers} lots={h.Lots.Count} distinct={h.Lots.Select(l=>l.Evidence.Record).Distinct().Count()}");
      log($"STOCK_END counters={counters.Count} complete={counters.Count(x=>x.Complete)} distinct={counters.SelectMany(x=>x.Lots).Select(l=>l.Evidence.Record).Distinct().Count()} physicalOnly=True rightsNotInferred=True");
    }
  }
}
