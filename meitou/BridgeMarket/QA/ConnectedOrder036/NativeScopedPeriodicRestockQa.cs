using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode is ("periodic_guard" or "periodic_baseline"))
       c.AddSystem("spec4-existing-shop-refill-comparison",_=>new Probe(c.Log,save,mode=="periodic_guard",c.Harmony),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool guarded,Harmony harmony):ITickSystem
 {
   static World? armedWorld;
   static Shop? managed;
   static string? building,faction;
   static RestockAuthority.Ledger? ledger;
   static int suppressed;
   Shop? a,b;
   bool done;
   long start;
   int beforeA,beforeB;
   long goodsA,goodsB;
   void End(string s){log("RESTOCK_QA_END "+s);done=true;}
   static long? Count(World w,Shop shop)
   {
      if(shop.Containers.Count==0)return null;
      var grids=new HashSet<Meitou.Simulation.Items.Inventory>(ReferenceEqualityComparer.Instance) {shop.Stock};
      long total=0;
      foreach(string id in shop.Containers){
         if(w.Fixtures.Find(id)?.Contents is not {} g||!grids.Add(g))return null;
         total+=g.Items.Sum(item=>(long)item.Quantity);
      }
      return total;
   }
   static bool Before(World __0,Squad __1,Shop __2)
   {
     if(!ReferenceEquals(__0,armedWorld)||!ReferenceEquals(__2,managed)||__2.Building!=building||
        __0.SystemOf<PopulationSystem>()?.Data is not {} data||data.FactionId(__1.Faction)!=faction||
        ledger is not {} l)return true;
     if(Count(__0,__2) is null)return true;
     var snapshot=new RestockAuthority.Observation(__0.Start.SaveFolder??"",building??"",true,true,false,__2.Fills);
     if(RestockAuthority.Decide(l,snapshot)!=RestockAuthority.Decision.BlockPeriodicForThisScope)return true;
     suppressed++;
     return false;
   }
   public void SlowWorld(World w)
   {
     if(done||w.Tick<1200||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>()?.Data is not {} p){End("native population absent");return;}
     if(a is null){
       var shops=w.Squads.All.Where(x=>x.Shop is {Building:{Length:>0},Fills:>0}&&x.HomeBuilding?.Key==x.Shop.Building&&
                    x.Town>=0&&w.Characters.TryResolveNext(x.Leader,out int i)&&w.Characters.Cold(i) is {IsPlayer:false,Medical:{Dead:false}}&&
                    w.ActiveZones?.Contains(WorldLayout.ZoneOf(w.Characters.Next[i].Position.X,w.Characters.Next[i].Position.Z))==true)
          .Select(s=>(Squad:s,Shop:s.Shop!,Physical:Count(w,s.Shop!))).Where(x=>x.Physical is >0)
          .GroupBy(x=>x.Squad.Town).Select(g=>g.OrderBy(x=>x.Shop.Building,StringComparer.Ordinal).Take(2).ToArray())
          .Where(g=>g.Length==2&&g[0].Shop.Building!=g[1].Shop.Building).FirstOrDefault();
       if(shops is null){if(w.Tick>3500)End("no two existing physically attested stores in the same loaded town");return;}
       a=shops[0].Shop;b=shops[1].Shop;goodsA=shops[0].Physical!.Value;goodsB=shops[1].Physical!.Value;
       beforeA=a.Fills;beforeB=b.Fills;start=w.Tick;
       if(guarded){
          var method=typeof(TradeSystem).GetMethod("Refill",BindingFlags.Instance|BindingFlags.NonPublic,binder:null,
             types:[typeof(World),typeof(Squad),typeof(Shop),typeof(SquadTemplate)],modifiers:null);
          var prefix=typeof(Probe).GetMethod(nameof(Before),BindingFlags.Static|BindingFlags.NonPublic);
          faction=p.FactionId(shops[0].Squad.Faction);building=a.Building;
          if(method is null||prefix is null||method.ReturnType!=typeof(void)||string.IsNullOrEmpty(faction)||string.IsNullOrEmpty(building))
           {End("version-bound refill hook unavailable");return;}
          var attested=new RestockAuthority.Observation(save,building,true,true,false,beforeA);
          ledger=RestockAuthority.EnrollExisting(attested,1);
          if(ledger is null){End("cannot enroll existing scope");return;}
          harmony.Patch(method,prefix:new HarmonyMethod(prefix));armedWorld=w;managed=a;
       }
       a.NextRestockTick=b.NextRestockTick=w.Tick+1;
       log($"RESTOCK_QA_DUE guarded={guarded} shopA={a.Building} shopB={b.Building} fillA={beforeA} fillB={beforeB} physicalA={goodsA} physicalB={goodsB}; QA timers only");
       return;
     }
     if(b is null)return;
     if((b.Fills>beforeB&&(guarded?suppressed>0:a.Fills>beforeA))||w.Tick-start>=2400)
     {
       var actualA=Count(w,a);var actualB=Count(w,b);
       bool pass=b.Fills>beforeB&&(guarded?suppressed>0&&a.Fills==beforeA&&actualA==goodsA:a.Fills>beforeA);
       End($"pass={pass} guarded={guarded} suppressed={suppressed} fillA={beforeA}->{a.Fills} fillB={beforeB}->{b.Fills} physicalA={goodsA}->{actualA} physicalB={goodsB}->{actualB}; existing shops only");
     }
   }
 }
}
