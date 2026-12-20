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
       Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="discover_defs")
       c.AddSystem("spec4-universal-definition-catalog",_=>new Probe(c.Log,save),SystemAnchor.End);
  }
  sealed class Probe(Action<string> log,string save):ITickSystem
  {
    bool ran;
    public void SlowWorld(World w)
    {
      if(ran||w.Tick<600||w.Settings.Server is not null||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      ran=true;
      var snapshot=EconomicDefinitions.Scan(w);
      if(snapshot is null){log("UNIVERSAL_END no-required-systems");return;}
      foreach(var kind in snapshot.Recipes.GroupBy(r=>r.Kind).OrderBy(g=>g.Key))
      {
        var okay=kind.Where(r=>r.Valid&&r.Output is not null).ToArray();
        log($"UNIVERSAL_KIND {kind.Key} definitions={kind.Count()} accepted={kind.Count(x=>x.Valid)} distinctOutput={okay.Select(r=>r.Output).Distinct().Count()}");
        foreach(var ex in okay.DistinctBy(x=>x.Output).Take(2))
          log($"UNIVERSAL_SAMPLE kind={ex.Kind} site={ex.Site} native={ex.NativeRecipe} item={ex.Output} inputs={string.Join(",",ex.Inputs.Select(i=>i.Item+":"+i.Rate))}");
      }
      var needs=snapshot.Construction.Where(b=>b.Valid).SelectMany(b=>b.Inputs).Select(i=>i.Item).Distinct().Count();
      log($"UNIVERSAL_END buildings={snapshot.BuildingRecords} recipes={snapshot.Recipes.Count} construction={snapshot.Construction.Count} distinctConstructionInputs={needs} observationOnly=True");
    }
  }
}
