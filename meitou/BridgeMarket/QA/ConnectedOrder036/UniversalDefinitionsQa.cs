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
      var runDir=Path.GetDirectoryName(save);
      if(runDir is null){log("UNIVERSAL_END no verified evidence directory");return;}
      var csv=snapshot.Recipes.OrderBy(r=>r.Site,StringComparer.Ordinal).ThenBy(r=>r.NativeRecipe,StringComparer.Ordinal).Select(r=>
        FormattableString.Invariant($"{r.Site}\t{r.Kind}\t{r.NativeRecipe}\t{r.Output}\t{r.Functionality}\t{r.NativeSkill}\t{r.NativeWorkRate:R}\t{r.Valid}\t{string.Join(",",r.Inputs.Select(i=>FormattableString.Invariant($"{i.Item}:{i.Rate:R}:{i.NativeUnit}")))}"));
      File.WriteAllLines(Path.Combine(runDir,"catalog-evidence.tsv"),csv);
      var needs=snapshot.Construction.Where(b=>b.Valid).SelectMany(b=>b.Inputs).Select(i=>i.Item).Distinct().Count();
      log($"UNIVERSAL_END buildings={snapshot.BuildingRecords} recipes={snapshot.Recipes.Count} construction={snapshot.Construction.Count} distinctConstructionInputs={needs} observationOnly=True");
    }
  }
}
