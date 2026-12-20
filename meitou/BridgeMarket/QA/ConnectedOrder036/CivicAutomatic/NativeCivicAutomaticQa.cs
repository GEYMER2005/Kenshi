using System;
using LivingEconomyBridge.ConnectedOrder;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("builder_exact_paid" or "builder_paid_cold"))
       c.AddSystem("spec4-builder-exact-competing",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem,IModSaveData,IItemUseObserver
 {
   const string Mine="1-zone18.35-INGAME",Mat="580-gamedata.base";
   CharacterId builder=CharacterId.None;
   long start,next,wallet,bossMoney,workerMoney;
   ulong employerStable,builderStable;
   string? owner;
   readonly Guid jobId=Guid.NewGuid();
   readonly NativeWorkCompensation wages=new();
   sealed record Evidence(NativeWorkCompensation.Paid Bill,string CompetingSite,long PlayerCats);
   Evidence? observed;
   bool invalidLoad;
   public void Write(Stream to)=>System.Text.Json.JsonSerializer.Serialize(to,observed);
   public void Read(Stream from){
      try{
        observed=System.Text.Json.JsonSerializer.Deserialize<Evidence>(from);
        invalidLoad=observed is not {} e||!wages.LoadReceipt(e.Bill)||wages.LoadReceipt(e.Bill);
      }catch(System.Text.Json.JsonException){invalidLoad=true;}
   }
   void CheckPaidCold(World w){
      if(invalidLoad||observed is not {} saved){End("pass=False no canonical actual construction receipt");return;}
      var work=saved.Bill.Work;
      var employer=w.LastingIds.Find(new(work.Employer));var worker=w.LastingIds.Find(new(work.Worker));
      if(!w.Characters.TryResolveNext(employer,out var e)||!w.Characters.TryResolveNext(worker,out var c)||
         w.Characters.Cold(e) is not {} boss||w.Characters.Cold(c) is not {} builderData||
         w.Squads.Find(boss.SquadId) is not {} a||w.Squads.Find(builderData.SquadId) is not {} b){
          if(w.Tick>6200)End("pass=False exact cold civic actors never active");return;
      }
      var primary=w.Buildings.Find(work.Site);var other=w.Buildings.Find(saved.CompetingSite);
      var repeat=wages.PayExactlyOnce(w,work with {EarliestTick=0,CompletedTick=w.Tick},true);
      bool pass=primary is {Complete:true,Materials.Length:1}&&primary.Materials[0].Item==work.Record&&primary.Materials[0].Delivered==3&&
         other is {Complete:false,Materials.Length:1}&&other.Materials[0].Delivered==2&&repeat is null&&
         a.Money==saved.Bill.EmployerAfter&&b.Money==saved.Bill.WorkerAfter&&w.Player.Money==saved.PlayerCats&&
         wages.Receipts.Count==1;
      log($"A3_COLD_END pass={pass} sameCanonicalOrder={work.Id} material={primary?.Materials.FirstOrDefault()} competitorIntact={other is {Complete:false}} employerCats={a.Money} workerSquadCats={b.Money} noReplay={repeat is null}");
      done=true;
   }
   float competingProgress;
   string? competitor;
   bool done,working;
   float actualConsumption;
   public void ItemUsedUp(World world,in ItemUsed used){if(start>0&&used.Kind==ItemUseKind.BuildingMaterial&&used.User==builder&&used.Site==Mine&&used.Record==Mat&&used.Amount>0)actualConsumption+=used.Amount;}
   static int Count(Inventory b)=>b.All().Where(x=>x.Record==Mat&&x.Mark==StolenMark.None).Sum(x=>x.Quantity);
   void End(string s){log("A3_EXACT_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<1500||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="builder_paid_cold"){CheckPaidCold(w);return;}
     if(w.Buildings.Find(Mine) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Record:"1509-gamedata.base"} b||
       b.Materials.Length!=1||b.Materials[0].Item!=Mat){End("pass=False no exact city project");return;}
     if(start==0)
     {
       if(w.Tick<3000)return;
       var pool=w.Squads.All.Where(g=>g.Faction==b.Owner&&g.Shop is null&&g.Ai?.Contract is null)
         .SelectMany(g=>g.Members).Distinct().Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out var i)?i:-1))
         .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is
             {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},InCombat:false,Fleeing:false,IsImprisoned:false,Jobs.Count:0,Inventory:{} inv} c&&
             c.OrderQueue.Count==0&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&!CarrySystem.Asleep(w.Characters,x.Slot)&&
             inv.All().Where(lot=>lot.Record==Mat&&lot.Mark==StolenMark.None).Sum(lot=>lot.Quantity)==1)
         .OrderBy(x=>Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,b.Position)).ThenBy(x=>x.Slot).ToArray();
       if(pool.Length==0){if(w.Tick>=4200)End("pass=False no eligible existing actor with the legitimate physical bill");return;}
       builder=pool[0].Id;
       int slot=pool[0].Slot;
       if(w.Characters.Cold(slot) is not {Inventory:{} bag}){End("pass=False dynamic appointed actor inventory disappeared");return;}
       log($"A3_AUTOMATIC_WORKER candidatePool={pool.Length} selected={w.LastingIds.GetOrGive(builder).Value} selectedFromExistingRoles=True nativeHiringPolicyOnly=True");

       if(b.Complete||b.Materials[0].Delivered!=2||b.Materials[0].Required!=3||Count(bag)!=1||
         w.SystemOf<PopulationSystem>()?.Data is not {LevelBuildingIds:{}} p){End("pass=False wrong material or city fixture");return;}
       var worker=w.Characters.Cold(slot)!;
       var workerSquad=w.Squads.Find(worker.SquadId);
       var employers=w.Squads.All.Where(x=>x.Faction==b.Owner&&x.Shop is not null&&x.Money>=20&&x.Id!=worker.SquadId&&
         w.Characters.TryResolveNext(x.Leader,out int c)&&w.Characters.IsAlive(x.Leader)&&
         w.Characters.Cold(c) is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} chief&&chief.Faction==b.Owner)
         .OrderBy(x=>x.Shop!.Building,StringComparer.Ordinal).ToArray();
       if(workerSquad is null||employers.FirstOrDefault() is not {} employer||p.FactionId(b.Owner) is not {} faction){
         End("pass=False exact willing business/purse/owner missing");return;
       }
       owner=faction;bossMoney=employer.Money;workerMoney=workerSquad.Money;
       employerStable=w.LastingIds.GetOrGive(employer.Leader).Value;builderStable=w.LastingIds.GetOrGive(builder).Value;
       var current=w.Characters.Next[slot].Position;
       var here=new Vector2(current.X,current.Z);
       Vector3? place=null;
       foreach(var dist in new[]{46f,62f,78f,105f})
       foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
       {
         if(place is not null)continue;
         if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
           WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(current.Y-y)>10||
           Vector3.Distance(b.Position,current)<=Vector3.Distance(new(near.X,y,near.Y),current)+12||
           w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<37*37))continue;
         place=new(near.X,y,near.Y);
       }
       if(place is not {} q){End("pass=False no competing reachable plot closer to worker");return;}
       var runner=new BuildSite{Id=w.Buildings.NewId(WorldLayout.ZoneOf(q.X,q.Z),p.LevelBuildingIds),
          Record=b.Record,Name=b.Name,Position=q,Rotation=Quaternion.Identity,Owner=b.Owner,TownBuilt=true,
          TownSiteIndex=b.TownSiteIndex,Town=b.Town,InNoTown=b.InNoTown,ForeignTown=b.ForeignTown,
          LevelTown=b.LevelTown,Complete=false,Target=b.Target,Rate=b.Rate,Progress=b.Progress,
          Materials=[new MaterialSlot(Mat,3){Delivered=2}]};
       // Placed only in this isolated experiment; never manufactured a third material.
       w.Buildings.Add(runner);
       competitor=runner.Id;start=w.Tick;wallet=w.Player.Money;competingProgress=runner.Progress;
       var choice=NativeCivicBuildPlanner.Pick(w,[b.Id],b.TownSiteIndex,faction,bag,current,worker.Faction);
       var noAuthority=NativeCivicBuildPlanner.Pick(w,[],b.TownSiteIndex,faction,bag,current,worker.Faction);
       if(choice is null||choice.ExactSite.Id!=b.Id||choice.Materials.Count!=1||choice.Materials[0].Quantity!=1||
           noAuthority is not null){End("pass=False no dynamic construction proposal or empty authority accepted");return;}
       log($"A3_DYNAMIC_SELECTED nativeSite={choice.ExactSite.Id} fromActualBill={choice.Materials[0].Record}:{choice.Materials[0].Quantity} noAuthorityDenied=True closerUnlicensed={runner.Id}");
       var native=w.GiveOrder(builder,TaskType.Build,site:choice.ExactSite.Id);
       log($"A3_EXACT_START tick={w.Tick} native={native} target={b.Id} other={runner.Id} targetDistance={Vector3.Distance(b.Position,current):F1} closerDistance={Vector3.Distance(q,current):F1} sourceNPC={Count(bag)}");
       if(!native.CanRun){End("pass=False native refused exact NPC command: "+native);return;}
       return;
     }
     if(competitor is null||w.Buildings.Find(competitor) is not {Materials.Length:1} other||
         !w.Characters.TryResolveNext(builder,out var idx)||w.Characters.Cold(idx) is not {Inventory:{} items} n){End("pass=False lost exact entities");return;}
     if(w.Player.Money!=wallet||other.Complete||other.Materials[0].Delivered!=2||other.Progress!=competingProgress)
         {End("pass=False competing plot or wallet altered");return;}
     working|=n.BuildSite==b.Id&&n.Running?.Row==TaskType.Build;
     if(w.Tick>=next){next=w.Tick+600;log($"A3_EXACT_SAMPLE tick={w.Tick} exactWork={working} job={n.Running?.Row} working={n.BuildSite} source={Count(items)} exact={b.Materials[0].Delivered}/3 competitor={other.Materials[0].Delivered}/3");}
     if(b.Complete||w.Tick-start>=10000){
       if(!b.Complete||!working||b.Materials[0].Delivered!=3||Count(items)!=0||actualConsumption!=1||owner is null){
          End($"pass=False exactMaterials={b.Materials[0].Delivered}/3 competingMaterials={other.Materials[0].Delivered}/3 bag={Count(items)} exactWork={working}");return;
       }
       var work=new NativeWorkCompensation.Completed(jobId,employerStable,builderStable,owner,b.Id,Mat,1,20,start,w.Tick);
       var paid=wages.PayExactlyOnce(w,work,true);
       bool noReplay=wages.PayExactlyOnce(w,work,true) is null;
       if(paid is not null&&noReplay&&competitor is not null)observed=new(paid,competitor,wallet);
       End($"pass={paid is not null&&noReplay&&w.Player.Money==wallet} exactMaterials=3 competingMaterials=2 nativeComplete=True pouches={paid?.EmployerBefore}->{paid?.EmployerAfter}/{paid?.WorkerBefore}->{paid?.WorkerAfter} noReplay={noReplay} witnessedNativeMaterial={actualConsumption} onlyAfterBuild=True playerUnchanged={w.Player.Money==wallet}");
     }
   }
 }
}
