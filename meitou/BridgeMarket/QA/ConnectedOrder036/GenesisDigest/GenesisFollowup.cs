using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

internal sealed class GenesisFollowup(string save,string mode,Action<string> log):ITickSystem {
 const string Counter="20.32:4933-Newwworld-INGAME",F= "40551-rebirth.mod";
 internal static string Digest(IEnumerable<string> rows)=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(string.Join("\n",rows.Order(StringComparer.Ordinal))))); bool done; long armed=-1, cash;
 string? canonical;
 Shop? held;
 public void SlowWorld(World w){
   if(done||w.Tick<180||w.Characters.Phase!=TablePhase.SlowWorld||w.Players.Seats.Count!=1||w.Settings.Server is not null||
     w.PerPlayerVendorCats||w.Start.Kind.ToString()=="NewGame"||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
   if(w.Tick>6200){End(false,"same native first-stock vendor did not load safely");return;}
   if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
   var vendors=w.Squads.All.Where(x=>x.Shop?.Building==Counter).Take(2).ToArray();
   if(vendors is not [var a]||a.Shop is not {Fills:1} shop||a.HomeBuilding?.Key!=Counter||p.FactionId(a.Faction)!=F||
      !w.Characters.TryResolveNext(a.Leader,out int leader)||
      w.Characters.Cold(leader) is not {IsPlayer:false,Medical:{Dead:false}} person||person.Faction!=a.Faction)return;
   var objects=new HashSet<Inventory>(ReferenceEqualityComparer.Instance){shop.Stock};
   var parts=new List<string>();long units=0;
   foreach(var key in shop.Containers){
     if(w.Fixtures.Find(key) is not {Contents:{} g} f||!objects.Add(g)||
        !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z)))return;
     foreach(var item in g.All()){
       if(item.Quantity<=0||p.Items.Info(item.Record) is null)return;
       units+=item.Quantity;
       parts.Add(FormattableString.Invariant($"{key}|{item.Record}|{item.MaterialId}|{item.CompanyId}|{item.Quantity}|{item.Quality:R}|{item.Charges:R}"));
     }
   }
   if(!long.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_FRESH_UNITS"),out long qty)||!int.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_FRESH_BOXES"),out int boxes)||units!=qty||objects.Count-1!=boxes||Digest(parts)!=Environment.GetEnvironmentVariable("BRIDGE_QA_FRESH_DIGEST")){End(false,$"initial physical evidence changed: boxes={objects.Count-1} units={units}");return;}
   string snapshot=string.Join("\n",parts.Order(StringComparer.Ordinal));
   if(mode=="bind"){
      var stable=w.LastingIds.GetOrGive(a.Leader).Value;
      if(stable==0){End(false,"native stable vendor reference not created");return;}
      log($"NATIVE_FRESH_BOUND counter={Counter} owner={F} stableSeller={stable} units={units} exactBoxes={objects.Count-1} digest={Digest(parts)} noItemsOrCashMutation=True");
      End(true,"same first stock bound to a native persistent merchant identity");return;
   }
   var expected=Environment.GetEnvironmentVariable("BRIDGE_QA_NEW_WORLD_SELLER");
   if(!ulong.TryParse(expected,out ulong id)||id==0||w.LastingIds.Find(new(id))!=a.Leader){
      End(false,"independent saved native seller not resolved");return;
   }
   if(armed<0){armed=w.Tick;held=shop;cash=a.Money;canonical=snapshot;shop.NextRestockTick=w.Tick+1;
      log($"NATIVE_FRESH_DUE_COUNTER exactCounter={Counter} firstStock={units} observerDoesNotBlock=True");return;}
   if(w.Tick<armed+180)return;
   bool good=ReferenceEquals(held,shop)&&a.Money==cash&&canonical==snapshot&&shop.NextRestockTick==armed+1&&shop.Fills==1;
   End(good,$"native initial stock {units} preserved under later due check, same seller, cash unchanged={a.Money==cash}");
 }
 void End(bool ok,string s){done=true;log($"NATIVE_FRESH_BOUND_END pass={ok} {s}");}
}
