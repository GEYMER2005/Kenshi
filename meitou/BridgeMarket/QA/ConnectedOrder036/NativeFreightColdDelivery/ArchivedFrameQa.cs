using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Save;using Meitou.Simulation.Saving;using Meitou.Simulation.Production;using Meitou.Simulation.Construction;using LivingEconomyBridge.Market;using Meitou.Data.Fcs;using Meitou.Data.Gameplay.Ai;using Meitou.Simulation.Items;using LivingEconomyBridge.Meitou;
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
      {
         var br=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
         var reader=typeof(MachineSave).GetMethod("ReadInventory",br,null,[typeof(SaveGame),typeof(BuildSite),typeof(Machine),typeof(ItemFactory)],null);
         var stage=typeof(MachineSave).GetMethod("PutItems",br,null,[typeof(Machine),typeof(System.Collections.Generic.List<SaveItem>),typeof(ItemFactory),typeof(bool)],null);
         if(reader?.ReturnType!=typeof(void)||stage?.ReturnType!=typeof(void)){ctx.LogError("ROAD_PROBE_END pass=False archived restore API unavailable");return;}
         var scope=new DepotScope(p,"1-zone12.35-INGAME","5351-furniture_otto.mod","11624-Dialogue (10).mod",244,"12617-nodes_otto.mod");
         ctx.AddSystem("native-archived-one-stock-restore",_=>new DepotRestore(scope,reader,stage,ctx.Log),SystemAnchor.End);
         ctx.AddSystem("native-road-observe-no-commands",_=>new Check(ctx.Log,p),SystemAnchor.End);
     }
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


      const string Destination="1-zone12.35-INGAME", WarehouseRecord="5351-furniture_otto.mod", FactionRecord="11624-Dialogue (10).mod";
   int pending=2, baseline=-1; long money=-1, player=-1, nextWalk,lastWait,nextUnload;
   long? rejectedSince;
   bool loadedArrival,frameCorrected;
   void Deliver(World w){
      var native=w.Platoons.All.Where(x=>x.Faction==23&&x.HoldOwner==Owner&&!x.Pinned&&x.Campaign is null&&
          x.ModGoal is {} goal&&Vector2.DistanceSquared(goal,Expected)<1&&x.ModTags.ContainsKey(Owner)).Take(2).ToArray();
      if(native.Length!=1){if(w.Tick>6200)End(false,"same native arrival identity not available");return;}
      var a=native[0];
      if(!frameCorrected&&a.State==PlatoonState.Unloaded&&a.ModArrived&&a.Saved is {} saved){
          var archivedFrame=new Vector2(-64385.79f,17662.898f);
          var archivedMember=new Vector2(-64433.867f,17207.35f);
          var originalMember=saved.Members.Where(c=>SavedIdentity?.Invoke(w.LastingIds,[c.Source]) is LastingId id&&id.Value==Carrier).Take(2).ToArray();
          bool exactMember=originalMember is [{Gone:false,Dead:false} member]&&
             Vector2.DistanceSquared(new(member.Source.Position.X,member.Source.Position.Z),archivedMember)<1;
          bool sameActualFrame=saved.Members.All(u=>u.Dead||u.Gone||Vector2.DistanceSquared(
            new(u.Source.Position.X,u.Source.Position.Z),archivedFrame)<1500*1500);
          if(!exactMember||!sameActualFrame||Units(a,w)!=2||Vector2.DistanceSquared(saved.Anchor,a.Position)>25||
             Vector2.DistanceSquared(a.Position,Expected)>100*100){
                End(false,"independent archived frame did not match; native actor and warehouse untouched");return;
          }
          var replaced=saved.Anchor;
          saved.Anchor=archivedFrame;
          frameCorrected=true;
          log($"ROAD_ARCHIVE_FRAME old={replaced} attestedOriginal={archivedFrame} sameRealCarrier={Carrier} nativeSpawnOnly=True");
      }

      if(!loadedArrival&&a.ModArrived&&(a.State==PlatoonState.Loaded||Vector2.Distance(a.Position,Expected)<=100)){loadedArrival=true;log("ROAD_DELIVERY_ARRIVAL nativeGoal=True observedFromExistingSave=True");}
      var carrier=w.LastingIds.Find(new(Carrier));
      if(!loadedArrival||a.State!=PlatoonState.Loaded||!w.Characters.TryResolveNext(carrier,out var slot)||!w.Characters.IsAlive(carrier)||
         w.Characters.Cold(slot) is not {IsPlayer:false,Faction:23,Medical:{Dead:false,Incapacitated:false},InCombat:false,Fleeing:false,IsImprisoned:false,Inventory:{} bag} cold||
         w.Squads.Find(cold.SquadId) is not {} squad||squad.Leader!=carrier||squad.PlatoonId!=a.Id){
         if(w.Tick-lastWait>600){
            lastWait=w.Tick;
            var z=WorldLayout.ZoneOf(a.Position.X,a.Position.Y);
            log($"ROAD_ACTIVATION_DIAG t={w.Tick} state={a.State} arrived={a.ModArrived} pos={a.Position} zone={z} wanted={w.ActiveZones?.Contains(z)} loaded={w.LoadedZones?.Contains(z)} requested={w.RequestedZones?.Contains(z)} pendingLeave={a.AwaitsLeave} nativeDwell={a.DwellLeft} living={w.Characters.IsAlive(carrier)} exactWarehouseVisible={w.Buildings.Find(Destination)!=null}");
         }

         if(w.Tick>12000)End(false,$"carrier not natively active or arrival changed; state={a.State} arrived={a.ModArrived}");return;
      }
      if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||w.Buildings.Find(Destination) is not
           {Complete:true,Destroyed:false,TownBuilt:true,TownSiteIndex:244,Owner:23,Record:WarehouseRecord} site||
          pd.FactionId(site.Owner)!=FactionRecord||w.ActiveZones?.Contains(site.Zone)!=true||
          w.Machines.Find(Destination) is not {Data.IsStorage:true,ShopStock:false,Storage:{} store} machine||
          ReferenceEquals(store,bag)||ReferenceEquals(store,bag.Backpack?.Contents)||
          !machine.Data.Accepts(Cargo,FcsRecordType.Item)){
         if(w.Tick>7200)End(false,$"exact completed native depot not attested; building={w.Buildings.Find(Destination)!=null} machine={w.Machines.Find(Destination)!=null}");return;
      }
      int Count(Inventory x)=>x.All().Where(i=>i.Record==Cargo).Sum(i=>i.Quantity);
      if(baseline<0){baseline=Count(store);if(baseline!=1){End(false,$"archived destination expected one preexisting item but native loaded {baseline}; no transfer, no hydration");return;}money=squad.Money;player=w.Player.Money;log($"ROAD_DELIVERY_BEGIN nativeWarehouse={site.Id} nativeCargo={Count(bag)} baseline={baseline} squadCash={money}");}
      if(Count(bag)!=pending||Count(store)!=baseline+2-pending||squad.Money!=money||w.Player.Money!=player){
          End(false,"physical or purse starting witness diverged, no new purchase");return;
      }
      var from=w.Characters.Next[slot].Position;var to=site.Position;
      if(Vector3.Distance(from,to)>2000){End(false,$"native living carrier still too far after verified archived frame; no transfer gap={Vector3.Distance(from,to):F1}");return;}
      if(Vector3.Distance(from,to)>45||MathF.Abs(from.Y-to.Y)>18||
          !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(to,8),StringComparison.Ordinal)){
          if(w.Tick>=nextWalk&&cold.OrderQueue.Count==0&&w.Walkability.FloorNear(to.X,to.Z,to.Y,18) is {} floor){
             nextWalk=w.Tick+300;
             var order=w.GiveOrder(carrier,TaskType.MoveCusOrdered,point:floor);
             log($"ROAD_DELIVERY_APPROACH actualDistance={Vector3.Distance(from,to):F1} nativeVerdict={order.Verdict}");
          }
          if(w.Tick>11000)End(false,"native arrival did not complete physical depot approach");return;
      }
      Inventory source=bag;
      var lot=source.Items.FirstOrDefault(x=>x.Record==Cargo&&x.Quantity>0);
      if(lot is null&&bag.Backpack?.Contents is {} g){source=g;lot=g.Items.FirstOrDefault(x=>x.Record==Cargo&&x.Quantity>0);}
      if(lot is null){End(false,"reported SKU not physically transferable from approved carrier");return;}
      if(rejectedSince is {} since&&w.Tick-since>=1800){
          End(false,$"depot blocked after bounded retry; carrier={Count(bag)} warehouse={Count(store)} cash={squad.Money}; no new purchase");return;
      }
      if(w.Tick<nextUnload)return;
      int moved=InventoryTransfer.TryMoveUpTo(source,lot,store,1);
      if(moved==0){
          if(Count(bag)!=pending||Count(store)!=baseline+2-pending||squad.Money!=money||w.Player.Money!=player){
              End(false,"warehouse rejected transfer but physical state changed; do not retry");return;
          }
          rejectedSince??=w.Tick;
          nextUnload=w.Tick+120;
          if(w.Tick-lastWait>600){lastWait=w.Tick;log("ROAD_DELIVERY_WAIT actual warehouse rejected cargo");}return;
      }
      if(moved!=1){End(false,"unexpected native moved quantity; do not retry");return;}
      rejectedSince=null;
      nextUnload=0;
      pending-=moved;
      log($"ROAD_DELIVERY_PHYSICAL moved={moved} warehouse={Count(store)} remaining={Count(bag)} cash={squad.Money}");
      if(pending==0)End(Count(bag)==0&&Count(store)==baseline+2&&squad.Money==money&&w.Player.Money==player,
          $"warehouse={baseline}->{Count(store)} carrier=2->{Count(bag)} sameStable={Carrier} wallet={money}->{squad.Money} noNewPurchase=True noSyntheticStock=True");
   }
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
      next=w.Tick+15;Deliver(w);return;
   }
 }
}
