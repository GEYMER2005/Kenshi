using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class NativeGenesisQa:IMod {
 sealed record First(Shop Shop,Squad Holder,long Tick,string Call);
 static readonly List<First> Witnesses=[];
 static readonly HashSet<Shop> Seen=new(ReferenceEqualityComparer.Instance);
 static Action<string>? trace;
 public void Initialize(ModContext ctx){
   if(Environment.GetEnvironmentVariable("BRIDGE_QA_FRESH_CONTINUATION") is ("bind" or "due") and var next&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is {} path&&Path.IsPathFullyQualified(path)&&Path.GetFileName(path)=="Bridge-QA-Limits"){
      ctx.AddSystem("native-fresh-stock-followup-read-only",_=>new GenesisFollowup(path,next,ctx.Log),SystemAnchor.End);
      return;
   }
   if(Environment.GetEnvironmentVariable("BRIDGE_QA_NEW_WORLD")!="verified-isolated-wanderer")return;
   const BindingFlags all=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
   var refill=typeof(TradeSystem).GetMethod("Refill",all,null,[typeof(World),typeof(Squad),typeof(Shop),typeof(SquadTemplate)],null);
   if(refill?.ReturnType!=typeof(void)){
      ctx.LogError("NATIVE_GENESIS_END pass=False unexpected native Refill signature");return;
   }
   HarmonyMethod H(string n)=>new(typeof(NativeGenesisQa).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!);
   ctx.Harmony.Patch(refill,prefix:H(nameof(Before)),postfix:H(nameof(After)));
   trace=ctx.Log;
   ctx.AddSystem("native-new-world-stock-read-only",_=>new Probe(ctx.Log),SystemAnchor.End);
 }
 static bool New(World w)=>w.Start.Kind.ToString()=="NewGame"&&w.Start.SaveFolder is null&&w.Settings.Server is null;
 static void Before(World __0,Shop __2,out bool __state){__state=New(__0)&&__2.Fills==0;}
 static void After(World __0,Squad __1,Shop __2,bool __state){
   if(!__state||__2.Fills!=1||Witnesses.Count>=96)return;
   var calls=new System.Diagnostics.StackTrace(false).GetFrames().Take(14).Select(f=>f.GetMethod()?.Name??"").ToArray();
   if(!calls.Any(x=>x.Contains("MakeShop",StringComparison.Ordinal)||x.Contains("StockSquad",StringComparison.Ordinal)))return;
   if(Seen.Add(__2)){
      Witnesses.Add(new(__2,__1,__0.Tick,string.Join("|",calls)));
      trace?.Invoke($"NATIVE_GENESIS_MAKESHOP tick={__0.Tick} shop={__2.Building} nativeFills=0->1 noWrites=True");
   }
 }
 sealed class Probe(Action<string> log):ITickSystem {
   bool done,noted;
   public void SlowWorld(World w){
     if(done||w.Characters.Phase!=TablePhase.SlowWorld||w.Players.Seats.Count!=1)return;
     if(!New(w)){done=true;log("NATIVE_GENESIS_END pass=False not genuine world start");return;}
     if(!noted){noted=true;log("NATIVE_GENESIS_NEW_WORLD kind=NewGame initialSaveAbsent=True solitary=True");}
     if(w.Tick>9500){done=true;log("NATIVE_GENESIS_END pass=False fresh native physical stock not observed");return;}
     if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
     foreach(var first in Witnesses){
       if(!ReferenceEquals(first.Holder.Shop,first.Shop)||first.Shop.Building is not {Length:>0} key||
          first.Holder.HomeBuilding?.Key!=key||first.Shop.Fills!=1||first.Shop.Containers.Count==0||
          !w.Characters.TryResolveNext(first.Holder.Leader,out int leader)||
          w.Characters.Cold(leader) is not {IsPlayer:false,Medical:{Dead:false} } npc||
          npc.Faction!=first.Holder.Faction||p.FactionId(first.Holder.Faction) is not {Length:>0} faction)continue;
       var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance){first.Shop.Stock};
       var parts=new List<string>();long units=0;var kinds=new HashSet<string>(StringComparer.Ordinal);bool known=true;
       foreach(var id in first.Shop.Containers){
          if(w.Fixtures.Find(id) is not {Contents:{} g} f||!seen.Add(g)||
             !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))){known=false;break;}
          foreach(var item in g.All()){
             if(item.Quantity<=0||p.Items.Info(item.Record) is null){known=false;break;}
             kinds.Add(item.Record);units+=item.Quantity; parts.Add(FormattableString.Invariant($"{id}|{item.Record}|{item.MaterialId}|{item.CompanyId}|{item.Quantity}|{item.Quality:R}|{item.Charges:R}"));
          }
          if(!known)break;
       }
       if(!known||units<=0)continue;
       var stable=npc.LastingId.Value; var exact=GenesisFollowup.Digest(parts);
       log($"NATIVE_GENESIS_PHYSICAL counter={key} owner={faction} stableSeller={stable} phase=NewGame nativeFillTick={first.Tick} exactBoxes={first.Shop.Containers.Count} units={units} records={kinds.Count} digest={exact} excludedProjection=True noTestStockInjection=True");
       done=true;log("NATIVE_GENESIS_END pass=True freshNativeInitialStock=True realPhysicalContainers=True");return;
     }
   }
 }
}
