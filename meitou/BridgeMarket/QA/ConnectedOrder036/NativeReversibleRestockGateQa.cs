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
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode is ("periodic_due_gate"))
       c.AddSystem("spec4-existing-shop-refill-comparison",_=>new Probe(c.Log,save,true,c.Harmony),SystemAnchor.End);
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
   long entryTimer,releaseAt;
   bool entryWaits,release;
   bool preservedTimer;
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
   static bool Before(World __0,Shop __1,ref bool __result)
   {
     if(!ReferenceEquals(__0,armedWorld)||!ReferenceEquals(__1,managed)||__1.Building!=building||
        __0.SystemOf<PopulationSystem>()?.Data is not {} data||ledger is not {} l)return true;
     var who=__0.Squads.All.Where(x=>ReferenceEquals(x.Shop,__1)&&x.HomeBuilding?.Key==building).Take(2).ToArray();
     if(who.Length!=1||data.FactionId(who[0].Faction)!=faction)return true;
     var snapshot=new RestockAuthority.Observation(__0.Start.SaveFolder??"",building??"",true,true,false,__1.Fills);
     if(RestockAuthority.Decide(l,snapshot)!=RestockAuthority.Decision.BlockPeriodicForThisScope)return true;
     suppressed++;__result=false;return false;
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
          var methods=typeof(TradeSystem).Assembly.GetType("Meitou.Simulation.Trading.DailyRestock");
          var method=methods?.GetMethod("Due",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic,binder:null,
             types:[typeof(World),typeof(Shop)],modifiers:null);
          var prefix=typeof(Probe).GetMethod(nameof(Before),BindingFlags.Static|BindingFlags.NonPublic);
          faction=p.FactionId(shops[0].Squad.Faction);building=a.Building;
          if(method is null||prefix is null||method.ReturnType!=typeof(bool)||string.IsNullOrEmpty(faction)||string.IsNullOrEmpty(building))
           {End("version-bound daily due predicate unavailable");return;}
          var attested=new RestockAuthority.Observation(save,building,true,true,false,beforeA);
          ledger=RestockAuthority.EnrollExisting(attested,1);
          if(ledger is null){End("cannot enroll existing scope");return;}
          harmony.Patch(method,prefix:new HarmonyMethod(prefix));armedWorld=w;managed=a;
       }
       a.NextRestockTick=b.NextRestockTick=w.Tick+1;
       entryTimer=a.NextRestockTick;entryWaits=a.RestockWaits;
       log($"RESTOCK_QA_DUE guarded={guarded} shopA={a.Building} shopB={b.Building} fillA={beforeA} fillB={beforeB} physicalA={goodsA} physicalB={goodsB}; QA timers only");
       return;
     }
     if(b is null)return;
     if(!release){
       if(b.Fills>beforeB&&suppressed>0)
       {
          long? held=Count(w,a);
          preservedTimer=a.Fills==beforeA&&held==goodsA&&a.NextRestockTick==entryTimer&&a.RestockWaits==entryWaits;
          log($"RESTOCK_DUE_HOLD exact={preservedTimer} a={beforeA}->{a.Fills} b={beforeB}->{b.Fills} aUnits={goodsA}->{held} timer={entryTimer}->{a.NextRestockTick} waits={entryWaits}->{a.RestockWaits} suppressed={suppressed}");
          if(!preservedTimer){End("native timer or physical stock diverged while locked");return;}
          release=true;releaseAt=w.Tick;managed=null;  // leave the original native timer and wait flag untouched
       }
       else if(w.Tick-start>=2400)End("native paired positive control not triggered");
       return;
     }
     if(a.Fills==beforeA+1&&a.NextRestockTick>w.Tick){
       End($"pass={preservedTimer} nativeRelease=True fill={beforeA}->{a.Fills} physical={goodsA}->{Count(w,a)} oldDue={entryTimer} newDue={a.NextRestockTick} tick={w.Tick}");
     }
     else if(w.Tick-releaseAt>=2400)End("native gate removed but original timer did not resume correctly");
   }
 }
}
