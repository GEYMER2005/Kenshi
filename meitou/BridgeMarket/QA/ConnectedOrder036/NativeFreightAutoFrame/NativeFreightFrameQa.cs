using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using LivingEconomyBridge.ConnectedOrder;

public sealed class NativeFreightFrameQa : IMod
{
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&mode is ("auto_frame_warm" or "auto_frame_cold"))
      ctx.AddSystem("native-automatic-frame-qa",_=>new Check(ctx.Log,p,mode),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):IPlatoonObserver
 {
   const string Owner="living-economy-bridge",Sku="12617-nodes_otto.mod";
   const ulong Carrier=15150601658964115458;
   static readonly Vector2 Goal=new(-89232.62f,15330.554f);
   static readonly Guid Shipment=Guid.Parse("2c57367f-cae2-4521-b8d9-12702ad32ccf");
   NativeFreightAnchor.Route? route;
   NativeFreightAnchor.Frame? observed;
   bool loaded,done,committed,coldVerified;
   long start,next;
   int priorStep;
   Vector2 prior;
   void End(bool ok,string s){if(done)return;done=true;log($"FRAME_QA_END pass={ok} {s}");}
   bool Native(World w,out Platoon p){
      var a=w.Platoons.All.Where(x=>!x.Pinned&&x.Campaign is null&&x.Faction==23&&x.HoldOwner==Owner&&x.Held&&
          x.ModGoal is {} g&&Vector2.DistanceSquared(g,Goal)<1&&x.ModTags.ContainsKey(Owner)).Take(2).ToArray();
      p=a.Length==1?a[0]:null!;return a.Length==1;
   }
   public void PlatoonChanged(World w,in PlatoonNotice notice){
      if(loaded&&notice.Platoon.HoldOwner==Owner)log($"FRAME_WARM_NOTICE tick={notice.Tick} kind={notice.Kind} state={notice.Platoon.State} stored={notice.Platoon.Stored?.StoredTick} owner={notice.Platoon.HoldOwner}");
      if(done||mode!="auto_frame_warm"||!loaded||route is not {} identity||
         notice.Kind!=PlatoonEvent.Unloaded||!Native(w,out var same)||!ReferenceEquals(same,notice.Platoon))return;
      observed=NativeFreightAnchor.ObserveUnloaded(w,notice,identity);
      if(observed is {} frame)log(FormattableString.Invariant($"FRAME_OBSERVED nativeUnloadEvent=True freshNativeTick={frame.DepartureTick} frame=<{frame.X:F2},{frame.Z:F2}> sourceAlive={Carrier}"));
   }
   public void SlowWorld(World w){
      if(done||w.Tick<150||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save)return;
      if(!Native(w,out var p)){if(w.Tick>6200)End(false,"exact archived native holds not yet witnessed");return;}
      if(mode=="auto_frame_warm"){
         if(!loaded){
            var id=w.LastingIds.Find(new(Carrier));
            if(p.State!=PlatoonState.Loaded||!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
               w.Characters.Cold(slot) is not {IsPlayer:false,Faction:23,Inventory:{} bag} c||
               w.Squads.Find(c.SquadId) is not {} group||group.PlatoonId!=p.Id||group.Leader!=id||
               bag.All().Where(x=>x.Record==Sku).Sum(x=>x.Quantity)!=2){
                if(w.Tick>9000)End(false,"warm exact existing carrier and physical paid cargo not activated near origin");return;
            }
            loaded=true;route=new(Owner,p.ModTags[Owner],Shipment,23,Carrier,Sku,2,Goal.X,Goal.Y);
            log($"FRAME_SOURCE_READY physicallyLoaded=True stable={Carrier} units=2 wallet={group.Money} nativeTag={route.NativeRouteTag}");
            return;
         }
      if(loaded&&route is {} r&&w.Tick>=next){
         next=w.Tick+600;
         var members=p.Stored?.Members.Where(x=>x.Cold.LastingId.Value==Carrier).Take(2).ToArray();
         var leader=members is [var first]?first:null;
         var anchor=p.Stored?.Anchor;
         var sample=leader is {} same&&anchor is {} raw?Vector2.Distance(new(same.Position.X,same.Position.Z),raw):-1;
         var qty=leader?.Cold.Inventory?.All().Where(x=>x.Record==Sku).Sum(x=>x.Quantity);
         log($"FRAME_WARM_INSPECT t={w.Tick} state={p.State} storedTick={p.Stored?.StoredTick} anchor={anchor} leader={leader?.Leader} rawActorGap={sample} qty={qty} held={p.Held} dead={p.Dead} active={(w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.Position.X,p.Position.Y)))}");
      }

         if(!committed&&observed is {} witness){
            committed=NativeFreightAnchor.CommitObserved(w,p,witness);
            if(!committed){
               if(w.Tick-witness.DepartureTick>4)End(false,"fresh unload metadata was not committed");
               return;
            }
            start=w.Tick;priorStep=p.RouteStep;prior=p.Position;
            log($"FRAME_CAPTURED nativeOwner={Owner} uniqueLeader={Carrier} notInferredFromSaved=True initialStep={priorStep}");
         }
         if(committed&&p.State==PlatoonState.Unloaded&&w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.Position.X,p.Position.Y))==false&&
             p.RouteStep>priorStep&&w.Tick-start>=450&&Vector2.DistanceSquared(prior,p.Position)>1000)
            End(true,$"observedAndCaptured=True nativeRoadAdvanced={priorStep}->{p.RouteStep} sameStoredCarrier=True");
         else if(w.Tick>5100)End(false,$"native fresh unload or progress not proven captured={committed}");
         return;
      }
      var expected=Environment.GetEnvironmentVariable("BRIDGE_QA_FREIGHT_ROUTE_TAG");
      if(string.IsNullOrWhiteSpace(expected)||expected.Length>200){End(false,"independent warm route identity missing");return;}
      if(!coldVerified){
           route=new(Owner,expected,Shipment,23,Carrier,Sku,2,Goal.X,Goal.Y);
           var before=p.Saved?.Anchor;
           if(!NativeFreightAnchor.RebindBeforeActivation(w,p,route)){End(false,"original labelled anchor or physical manifest not attested");return;}
           coldVerified=true;start=w.Tick;priorStep=p.RouteStep;prior=p.Position;
           log($"FRAME_NATIVE_COLD sameRoute=True originBefore={before} originAfter={p.Saved?.Anchor} noRecapture=True noNewPurchase=True");
      }
      if(w.Tick>=next){next=w.Tick+300;log($"FRAME_NATIVE_PROBE t={w.Tick} nativeRouteStep={p.RouteStep}");}
      if(w.Tick-start>=600&&Vector2.DistanceSquared(prior,p.Position)>30_000&&p.RouteStep>priorStep)
        End(true,$"same native verified frame with genuine cold movement and no re-issue step={priorStep}->{p.RouteStep}");
      else if(w.Tick-start>=6000)End(false,"cold movement after rebind not witnessed");
   }
 }
}
