using System;
using System.IO;
using System.Reflection;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.Gameplay;
using Meitou.Simulation.Items;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" && mode is ("native_paid_mill_chain" or "native_paid_mill_cold"))
     c.AddSystem("bridge-a1-processor-probe",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem,IModSaveData
 {
   static readonly MethodInfo? NativeTake=typeof(ProductionSystem).GetMethod("TakeOutput",BindingFlags.Instance|BindingFlags.NonPublic,
      null,[typeof(Machine),typeof(string),typeof(int),typeof(Inventory)],null);
   const string Stone="1515-gamedata.base", Processor="1863-gamedata.base", Product="580-gamedata.base";
   CharacterId actor=CharacterId.None;
   string? site;
   long start, next, workTicks;
   bool done;
   readonly NativeLocalEmployment employment=new();
   readonly NativeWorkCompensation pay=new();
   sealed record Evidence(NativeWorkCompensation.Paid Bill,int PhysicalAtEmployer,int PhysicalAtWorker,long PlayerCats);
   Evidence? observed;
   bool invalidLoad;
   public void Write(Stream to)=>System.Text.Json.JsonSerializer.Serialize(to,observed);
   public void Read(Stream from){
      try{
        observed=System.Text.Json.JsonSerializer.Deserialize<Evidence>(from);
        invalidLoad=observed is not {} e||!pay.LoadReceipt(e.Bill)||pay.LoadReceipt(e.Bill);
      }catch(System.Text.Json.JsonException){invalidLoad=true;}
   }
   void CheckPaidCold(World w){
      if(invalidLoad||observed is not {} e){log("A4_COLD_END pass=False missing exact saved production receipt");done=true;return;}
      var r=e.Bill.Work;
      var employer=w.LastingIds.Find(new(r.Employer));var worker=w.LastingIds.Find(new(r.Worker));
      if(!w.Characters.TryResolveNext(employer,out var k)||!w.Characters.TryResolveNext(worker,out var j)||
         w.Characters.Cold(k) is not {Inventory:{} receiving} boss||w.Characters.Cold(j) is not {Inventory:{} working} employee||
         w.Squads.Find(boss.SquadId) is not {} ownerSquad||w.Squads.Find(employee.SquadId) is not {} workSquad){
           if(w.Tick>6200){log("A4_COLD_END pass=False exact paid native employer or worker not loaded");done=true;}return;
      }
      var again=pay.PayExactlyOnce(w,r with {EarliestTick=0,CompletedTick=w.Tick},true);
      bool pass=again is null&&pay.Receipts.Count==1&&employee.Jobs.Count==0&&
          Count(receiving,r.Record)==e.PhysicalAtEmployer&&Count(working,r.Record)==e.PhysicalAtWorker&&
          w.Player.Money==e.PlayerCats&&ownerSquad.Money==e.Bill.EmployerAfter&&workSquad.Money==e.Bill.WorkerAfter;
      log($"A4_COLD_END pass={pass} samePaidAppointment={r.Id} nativeGoods={Count(receiving,r.Record)}/{Count(working,r.Record)} employer={ownerSquad.Money} workerSquad={workSquad.Money} removedRoleStillAbsent={employee.Jobs.Count==0} noReplay={again is null}");
      done=true;
   }
   NativeLocalEmployment.Contract? contract;
   NativeLocalEmployment.Request? order;
   CharacterId supplier,actualEmployer;
   long lastInput,workReady,outputObserved,lastDeliveryMove,receiptAt;
   int supplierInitial,workerInitial,employerInitial;
   bool inputConfirmed,collected,finishedDelivery;
   const long Fee=20;
   static int Count(Inventory g,string id)=>g.All().Where(x=>x.Record==id).Sum(x=>x.Quantity);
   void End(string s){log("A1_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_paid_mill_cold"){CheckPaidCold(w);return;}
     if(w.SystemOf<PopulationSystem>()?.Data is not {} nativeWorld)return;
     var town=nativeWorld.Sites.SingleOrDefault(x=>x.Index==247);
     if(town is null)return;
     int townOwner=nativeWorld.FactionOfSite(town.Index);
     supplier=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(supplier,out int supplySlot)||w.Characters.Cold(supplySlot) is not {IsPlayer:true,Inventory:{} supplierBag})return;
     if(start==0&&Count(supplierBag,Stone)!=2){End("pass=False two genuinely mined units absent from input copy");return;}
     Vector3 buyerAt=w.Characters.Next[supplySlot].Position;
     Vector3 townAt=town.Position;
     if(start==0)
     {
       if(w.Tick<3000)return;
       var civic=w.SystemOf<PopulationSystem>();
       if(civic is null)return;
       var population=civic.Data;
       var employer=w.Squads.All.Where(s=>s.Faction==townOwner&&s.Shop is not null&&s.Money>=20&&w.Characters.IsAlive(s.Leader))
         .FirstOrDefault(s=>w.Characters.TryResolveNext(s.Leader,out int leaderSlot)&&
             w.Characters.Cold(leaderSlot) is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}});
       if(employer is null){End("no native town employer with agreed budget");return;}
       var candidates=w.Squads.All.Where(s=>s.Faction==townOwner&&s.Shop is null&&s.Id!=employer.Id).SelectMany(s=>s.Members).Distinct()
         .Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out var slot)?slot:-1))
         .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Jobs.Count:0} d&&
           d.OrderQueue.Count==0&&d.Running?.Row.ToString() is ("RelaxInTownPackage" or "Shopping" or "StayInHome")&&
           !Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,x.Slot)&&Vector3.Distance(w.Characters.Next[x.Slot].Position,townAt)<600)
         .OrderBy(x=>Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,townAt)).Take(12).ToArray();
       if(candidates.Length==0){if(w.Tick>6200)End("no awake eligible town citizen in this scene");return;}
       foreach(var e in candidates)w.LastingIds.GetOrGive(e.Id);
       var choose=candidates[0];var ix=choose.Slot;
       if(w.SystemOf<ConstructionSystem>() is not {} c||c.Data(Processor) is not {} k||
          w.SystemOf<PopulationSystem>()?.Data is not {LevelBuildingIds:{}} pd||
          w.SystemOf<ProductionSystem>() is not {} p){End("missing production types");return;}
       var startAt=w.Characters.Next[ix].Position;
       var here=new Vector2(startAt.X,startAt.Z);
       foreach(var dist in new[]{95f,135f,180f,220f,270f,325f,415f})
       foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY,new Vector2(.707f,.707f),new Vector2(-.707f,.707f),new Vector2(.707f,-.707f),new Vector2(-.707f,-.707f)})
       {
         if(site is not null)continue;
         if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
           WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
           MathF.Abs(y-startAt.Y)>8||
           w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<55*55))continue;
         bool approachFlat=true;
         for(int f=1;f<=8;f++){
           var between=Vector2.Lerp(here,near,f/8f);
           if(!w.Walkability.TryStand(between.X,between.Y,y,out float measured)||MathF.Abs(measured-y)>8){approachFlat=false;break;}
         }
         if(!approachFlat)continue;
         // Explicit QA fixture only: finished and empty processor, not autonomous construction.
         var proc=new BuildSite{Id=w.Buildings.NewId(WorldLayout.ZoneOf(near.X,near.Y),pd.LevelBuildingIds),
          Record=k.Id,Name=k.Name,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
          Owner=townOwner,TownBuilt=true,TownSiteIndex=town.Index,Town=-1,InNoTown=false,LevelTown=town.Town,
          Complete=true,Target=k.Target,Rate=k.Rate,Progress=k.Target,
          Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
         w.Buildings.Add(proc);
         if(p.Ensure(w,proc) is not {Data.Unattended:false,Output:{Count:0} output} mach||
           mach.Inputs.Length!=1||!mach.Inputs[0].Takes(Stone)||mach.Inputs[0].Count!=0||
           output.Recipe.Item!=Product){End("processor fixture did not match real recipe");return;}
         var input=mach.Inputs[0];
         if(input.Recipe.Capacity!=20||input.Rate!=2||output.Recipe.Capacity!=10){End("pass=False unexpected raw recipe");return;}
         supplierInitial=Count(supplierBag,Stone);
         site=proc.Id;start=w.Tick;
         if(population.FactionId(proc.Owner) is not {} nativeOwner){End("no exact city employer owner");return;}
         order=new NativeLocalEmployment.Request(Guid.NewGuid(),site,nativeOwner,w.LastingIds.GetOrGive(employer.Leader).Value,Fee,false);
         actualEmployer=employer.Leader;
         log($"A4_NATIVE_READY exactSite={site} employer={order.AuthorizedEmployer} stoneInBag={supplierInitial} processorInputZero=True civilianWorkWillFollowPhysicalLoading=True");
       }
       if(site is null)End("no walkable QA footprint");
       return;
     }
     if(site is null||order is not {} proposed||w.Machines.Find(site) is not {Output:{} o2} m||
       !w.Characters.TryResolveNext(actualEmployer,out var leaderSlot)||w.Characters.Cold(leaderSlot) is not {Inventory:{} employerBag} boss){
        End("pass=False no live native actor, employer or processor");return;
     }
     if(w.Tick-start>38000){End($"pass=False timeout input={inputConfirmed} work={workTicks} output={outputObserved} collected={collected} paid={finishedDelivery}");return;}
     if(!inputConfirmed){
       if(Count(supplierBag,Stone)==0&&(m.Inputs[0].Count+m.Inputs[0].Level)>1.95){
          inputConfirmed=true;workReady=w.Tick;
          log($"A4_NATIVE_INPUT physicalBag={supplierInitial}->0 nativeMachine={m.Inputs[0].Count+m.Inputs[0].Level}");
       } else if(w.Tick-start>3000){
           End($"pass=False native input did not transfer from physical bag supply={Count(supplierBag,Stone)} machine={m.Inputs[0].Count+m.Inputs[0].Level} buyerDistance={Vector3.Distance(buyerAt,m.Position)}");return;
       } else if(Count(supplierBag,Stone)>=1&&w.Tick-lastInput>=240){
          lastInput=w.Tick;
          if(Vector3.Distance(buyerAt,m.Position)>65&&w.Characters.Cold(supplySlot)?.OrderQueue.Count==0)
            w.GiveOrder(supplier,TaskType.MoveCusOrdered,point:m.Position);
          else if(Vector3.Distance(buyerAt,m.Position)<=65&&supplierBag.All().FirstOrDefault(i=>i.Record==Stone) is {} raw){
            var token=new InventoryItemToken(-1,raw.Record,raw.Section,raw.X,raw.Y,raw.Quantity,raw.Quality);
            w.Defer(new PutInMachine(supplier,token,site,0,Count:Math.Min(2,raw.Quantity)){Tick=w.Tick+1});
          }
       }
       return;
     }
     if(contract is null){
       var free=employment.Scout(w,proposed,200);
       var eligible=free.FirstOrDefault();
       if(eligible is null||employment.AppointExisting(w,proposed,eligible,200) is not {} appointmentMade){
          if(w.Tick-workReady>2200)End($"pass=False filled machine has no admissible authorized civic NPC candidates={free.Count}");
          return;
       }
       actor=eligible.Actor;contract=appointmentMade;
       log($"A4_NATIVE_APPOINT tick={w.Tick} stable={appointmentMade.Worker} nativeCandidates={free.Count} exactSite={site} noAdvance=True");
       return;
     }
     var appointment=contract;
     if(!w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not {Inventory:{} workerBag} a)
       {End("pass=False exact hired worker unloaded");return;}
     bool work=a.Operating&&a.Running is {Row:TaskType.OperateMachinery,Site:var chosen}&&chosen==site&&a.Running?.Source.ToString()=="Job"&&m.Operators==1;
     if(work)++workTicks;
     if(outputObserved==0){
       if(o2.Count==1&&workTicks>0){
            outputObserved=w.Tick;workerInitial=Count(workerBag,Product);
            log($"A4_NATIVE_OUTPUT tick={w.Tick} stable={appointment.Worker} exclusiveWorkTicks={workTicks} inputRemaining={m.Inputs[0].Count+m.Inputs[0].Level} output=1");
            if(NativeTake?.ReturnType!=typeof(void)||w.SystemOf<ProductionSystem>() is not {} production||
               w.Buildings.Find(site) is not {Complete:true,Destroyed:false} workSite||
               a.Faction!=workSite.Owner||boss.Faction!=workSite.Owner||!w.Characters.IsAlive(actor)||
               workSite.Id!=appointment.Request.ExactSite||m.Site!=workSite.Id||workTicks<=0||
               a.Medical is not {Dead:false,Incapacitated:false}||a.InCombat||a.Fleeing||a.IsImprisoned||
               !a.Carrying.IsNone||!a.CarriedBy.IsNone||Vector3.Distance(w.Characters.Next[slot].Position,m.Position)>80||
               MathF.Abs(w.Characters.Next[slot].Position.Y-m.Position.Y)>16||
               !string.Equals(w.Walkability.InteriorNear(w.Characters.Next[slot].Position,8),
                              w.Walkability.InteriorNear(m.Position,8),StringComparison.Ordinal)){
                End("pass=False exact role, owner, physical contact or native output primitive unavailable");return;
            }
            // Native engine's own producer custody operation (the one used by TakeForHaul),
            // only after independent exact employer/worker/same-site authorization. No amount invention.
            NativeTake.Invoke(production,[m,Product,1,workerBag]);
            if(o2.Count!=0||Count(workerBag,Product)!=workerInitial+1){
               End("pass=False native exact producer receipt not observed");return;
            }
            w.Machines.Touch();
            log($"A4_NATIVE_PRIMITIVE_PICKUP exactMachine={site} count=1->0 bag={workerInitial}->{workerInitial+1} allowedSameOwner=True");
       }
       if(w.Tick>=next){next=w.Tick+1800;log($"A4_WORK tick={w.Tick} exactWorkTicks={workTicks} role={a.Running?.Row} output={o2.Count}");}
       return;
     }
     if(!collected){
       if(o2.Count==0&&Count(workerBag,Product)==workerInitial+1){collected=true;employerInitial=Count(employerBag,Product);}
       else if(w.Tick-outputObserved>600){End("pass=False native output did not enter the appointed operator's physical inventory");return;}
       else return;
     }
     if(!finishedDelivery){
       Vector3 from=w.Characters.Next[slot].Position, dest=w.Characters.Next[leaderSlot].Position;
       if(Vector3.Distance(from,dest)>55||MathF.Abs(from.Y-dest.Y)>12||
          !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(dest,8),StringComparison.Ordinal)){
          if(w.Tick-lastDeliveryMove>240&&a.OrderQueue.Count==0&&
             w.Walkability.FloorNear(dest.X,dest.Z,dest.Y,28) is {} dock){
             lastDeliveryMove=w.Tick;w.GiveOrder(actor,TaskType.MoveCusOrdered,point:dock);
          }
          return;
       }
       if(Count(workerBag,Product)!=workerInitial+1||Count(employerBag,Product)!=employerInitial||
          workerBag.Items.LastOrDefault(x=>x.Record==Product) is not {} output||output.Mark!=StolenMark.None||
          !InventoryTransfer.TryMove(workerBag,output,employerBag,1)||Count(workerBag,Product)!=workerInitial||
          Count(employerBag,Product)!=employerInitial+1){End("pass=False real product disposition not attested");return;}
       var q=appointment.Request;
       var evidence=new NativeWorkCompensation.Completed(q.Id,q.AuthorizedEmployer,appointment.Worker,q.ExactOwner,site,Product,1,Fee,workReady,w.Tick);
       var wage=pay.PayExactlyOnce(w,evidence,true);
       var duplicate=pay.PayExactlyOnce(w,evidence,true);
       if(wage is null||duplicate is not null){End("pass=False deposit attained but wage settlement or replay failed");return;}
       observed=new(wage,employerInitial+1,workerInitial,w.Player.Money);
       finishedDelivery=true;receiptAt=w.Tick;
       log($"A4_NATIVE_PAID tick={w.Tick} nativeGoods=1 employer={wage.EmployerBefore}->{wage.EmployerAfter} workerSquad={wage.WorkerBefore}->{wage.WorkerAfter} noReplay=True afterDelivery=True");
       return;
     }
     var release=employment.TryRelease(w,appointment.Request.Id,true);
     if(release==NativeLocalEmployment.ReleaseResult.Released){
       log($"A4_NATIVE_RELEASE tick={w.Tick} onlyAppendedRole=True");
       End($"pass=True exactPhysicalPaidAppointment result=1 fee={Fee} released=True nativePrimitiveCustody=True nativeHaulSourceSelection=False");return;
     }
     if(w.Tick-receiptAt>2400)End($"pass=False paid and delivered, native release not yet qualified status={release}");
   }
 }
}
