using System;
using System.IO;
using System.Linq;
using System.Numerics;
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
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_merchant_catalog")
       c.AddSystem("spec4-native-merchant-origin-catalog",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   bool done;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<1500||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
       w.SystemOf<PopulationSystem>()?.Data is not {} p)return;
     var who=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(who,out int id))return;
     var pos=w.Characters.Next[id].Position;
     var biome=p.BiomeGroupAt(new Vector2(pos.X,pos.Z));
     var verdict=NativeWanderingMerchants.Read(w);
     foreach(var group in verdict.Entries.GroupBy(i=>i.Source))
        log($"NATIVE_MERCHANT_CATALOG mode={group.Key} links={group.Count()} templates={group.Select(x=>x.Template).Distinct().Count()} sources={group.Select(x=>x.Origin).Distinct().Count()} localBiomeLinks={group.Count(x=>x.Origin==biome)}");
     foreach(var x in verdict.Entries.Where(x=>x.Origin==biome).Take(12))
        log($"NATIVE_MERCHANT_LOCAL template={x.Template} weight={x.Weight} roles={x.NativeVendorRoles} group={x.Origin}");
     log($"NATIVE_MERCHANT_END effectiveBiomes={verdict.EffectiveBiomes} localBiome={biome} totalLinks={verdict.Entries.Count} noSpawn=True noTreasury=True");
     done=true;
   }
 }
}