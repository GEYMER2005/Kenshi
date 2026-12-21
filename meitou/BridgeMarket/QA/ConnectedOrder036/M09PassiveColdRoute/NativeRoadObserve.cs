using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class NativeRoadObserve : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_road_cold_read")
      ctx.AddSystem("native-road-observe-no-commands",_=>new Check(ctx.Log,p),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save):ITickSystem {
   const string Owner="living-economy-bridge";
   const string Cargo="12617-nodes_otto.mod";
   const ulong Carrier=15150601658964115458;
   static readonly Vector2 Expected=new(-89232.62f,15330.554f);
   static readonly MethodInfo? SavedIdentity=typeof(LastingIds).GetMethod("ForSaved",
     BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(SaveCharacter)],null);
   long next;
   bool done;
   int samples,minStep=int.MaxValue,maxStep=-1;
   Vector2? prior;
   void End(bool ok,string msg){if(done)return;done=true;log($"ROAD_PROBE_END pass={ok} {msg}");}
   long? Units(Platoon x,World w) {
      if(x.Stored is {} native){
          var a=native.Members.Where(c=>c.Cold.LastingId.Value==Carrier).Take(2).ToArray();
          return a is [{Cold:{Inventory:{} inventory,IsPlayer:false,DiedTick:<0}}]
             ? inventory.All().Where(i=>i.Record==Cargo).Sum(i=>(long)i.Quantity):null;
      }
      if(x.Saved is not {} saved||SavedIdentity?.ReturnType!=typeof(LastingId)) return null;
      var z=saved.Members.Where(c=>SavedIdentity.Invoke(w.LastingIds,[c.Source]) is LastingId id&&id.Value==Carrier)
          .Take(2).ToArray();
      if(z is not [{Gone:false,Dead:false} member]||(member.Source.Medical?.Bools.TryGetValue("dead",out var dead)==true&&dead))return null;
      if((member.Cold?.Inventory??member.Inventory) is {} grid)return grid.All().Where(i=>i.Record==Cargo).Sum(i=>(long)i.Quantity);
      return member.Source.Inventory is {} inv&&member.Source.Platoon.File is {} file
           ?SaveInventory.Read(file,inv).Where(i=>i.BaseId==Cargo).Sum(i=>(long)i.Quantity):null;
   }
   public void SlowWorld(World w){
      if(done||w.Tick<150||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save)return;
      next=w.Tick+300;
      var candidates=w.Platoons.All.Where(x=>x.Faction==23&&x.HoldOwner==Owner&&!x.Pinned&&x.Campaign is null&&
          x.ModGoal is {} goal&&Vector2.DistanceSquared(goal,Expected)<1&&x.ModTags.ContainsKey(Owner)).Take(2).ToArray();
      var a=candidates.Length==1?candidates[0]:null;
      if(a is null){
         if(w.Tick>3500)End(false,$"exact recorded native hold not available candidates={candidates.Length}");
         return;
      }
      if(a.State!=PlatoonState.Unloaded)return;
      var region=WorldLayout.ZoneOf(a.Position.X,a.Position.Y);
      if(w.ActiveZones?.Contains(region)!=false)return;
      long? cargo=Units(a,w);
      if(cargo!=2){End(false,$"two exact real goods not witnessed stable={Carrier} cargo={cargo}");return;}
      var n=a.Route?.Count??0;
      var distance=prior is {} point?Vector2.Distance(point,a.Position):0;
      prior=a.Position;
      if(n>0&&a.RouteGoal==a.ModGoal&&distance>1){
         samples++;minStep=Math.Min(minStep,a.RouteStep);maxStep=Math.Max(maxStep,a.RouteStep);
      }
      log(FormattableString.Invariant($"ROAD_TRACE tick={w.Tick} stable={Carrier} runtime={a.Id} nativeWaypoints={n} roleStep={a.RouteStep} travelled={distance:F1} zone={region} physicalCargo={cargo}"));
      if(samples>=2&&maxStep>minStep)End(true,$"nonemptyNativeRouteProgress=True witnessedSamples={samples} step={minStep}->{maxStep} stable={Carrier} realCargo=2 observerOnly=True");
      else if(a.ModArrived||w.Tick>60000)End(false,$"native road witness incomplete samples={samples} min={minStep} max={maxStep} actualArrival={a.ModArrived}");
   }
 }
}
