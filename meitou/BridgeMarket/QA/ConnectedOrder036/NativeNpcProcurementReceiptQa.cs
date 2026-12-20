using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("npc_local_physical" or "npc_local_cold"))
       c.AddSystem("spec4-npc-local-physical-purchase",_=>new Probe(c.Log,save,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="npc_local_cold"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool cold):ITickSystem,IModSaveData
 {
   const string Depot="2-zone18.35-INGAME",Marker="bridge-spec4-npc-purchase-qa";
   bool closed,loaded;
   sealed record Receipt(ulong Employer,ulong Worker,ulong Seller,long EmployerCats,long WorkerCats,long SellerCats,string Item,int DepotUnits,long Paid);
   Receipt? receipt;
   public void Read(Stream input){try{receipt=System.Text.Json.JsonSerializer.Deserialize<Receipt>(input);}catch(System.Text.Json.JsonException){receipt=null;}}
   public void Write(Stream output)=>System.Text.Json.JsonSerializer.Serialize(output,receipt);
   int stage,expectedStock;
   long start;
   long paid,advance;
   long sponsorStart,buyerStart,sellerStart;
   CharacterId carrier;
   Squad? payer,npc,supplier;
   ProcurementDiscovery.Offer? goal;
   string? sku,tag;
   static long Count(Inventory g,string item)=>g.All().Where(x=>x.Record==item).Sum(x=>(long)x.Quantity);
   static bool Duty(World w,int i)=>w.Characters.Cold(i) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false}}&&
      !CarrySystem.Asleep(w.Characters,i);
   void End(string s){log("NPC_PROCURE_END "+s);closed=true;}
   static Vector3? Dock(World w,Vector3 station,Vector3 current)
   {
     var center=new Vector2(station.X,station.Z);
     var chosen=new System.Collections.Generic.List<Vector3>();
     foreach(float r in new[]{18f,28f,40f,49f})
      for(int n=0;n<12;n++)
      {
        float a=n*MathF.PI/6;
        if(!WalkableSpots.Nearest(w.Walkability,center+new Vector2(MathF.Cos(a)*r,MathF.Sin(a)*r),out var q,20)||
           WalkableSpots.GroundLevel(w.Walkability,q) is not {} y)continue;
        var point=new Vector3(q.X,y,q.Y);
        if(Vector3.Distance(point,station)<=52)chosen.Add(point);
      }
     return chosen.OrderBy(p=>Vector3.DistanceSquared(current,p)).Select(p=>(Vector3?)p).FirstOrDefault();
   }
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>() is not {} population||w.SystemOf<ProductionSystem>() is not {} production||
        w.SystemOf<TradeSystem>() is not {} trade||w.Buildings.Find(Depot) is not {TownBuilt:true,Complete:true,Destroyed:false} site||
        w.ActiveZones?.Contains(site.Zone)!=true){if(w.Tick>3500)End("exact active test depot or systems missing");return;}
     var data=population.Data;var town=site.TownSiteIndex;
     if(town<0||population.StatusOf(town).ToString()!="Loaded"||data.FactionOfSite(town)!=site.Owner)return;
     var ownerName=data.FactionId(site.Owner);
     if(string.IsNullOrEmpty(ownerName)){End("real site owner record unavailable");return;}
     if(cold){
       if(receipt is not {Paid:>0} r){End("no verified native NPC procurement receipt");return;}
       var e=w.LastingIds.Find(new(r.Employer));var worker=w.LastingIds.Find(new(r.Worker));var s=w.LastingIds.Find(new(r.Seller));
       var eSquad=w.Squads.All.SingleOrDefault(x=>x.Leader==e);
       var wSquad=w.Squads.All.SingleOrDefault(x=>x.Leader==worker);
       var sSquad=w.Squads.All.SingleOrDefault(x=>x.Leader==s);
       if(e.IsNone||worker.IsNone||s.IsNone||eSquad is null||wSquad is null||sSquad is null||!w.Characters.TryResolveNext(worker,out int holder)||
          w.Characters.Cold(holder)?.Inventory is not {} carrierInv){if(w.Tick>3500)End("native actors or accounts not yet resolved; no replay");return;}
       var saved=SaveGame.Load(save);
       if(saved.RejectedFiles.Count!=0||!saved.Zones.TryGetValue(site.Zone,out var z)||
          z.BuildingList?.Instances.FirstOrDefault(b=>b.Id==site.Id&&b.Target==site.Record) is not {} instance)
       {End("same native depot save record cannot be resolved");return;}
       var states=z.File.Records.Where(x=>instance.States.Contains(x.StringId)).ToArray();
       int owners=states.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
             x.Strings.GetValueOrDefault("owner faction ID")==ownerName);
       var inventory=states.Where(x=>x.RecordType==FcsRecordType.InventoryState).ToArray();
       if(owners!=1||inventory.Length!=1){End("owned native depot snapshot ambiguous; no action");return;}
       long units=SaveInventory.Read(z.File,inventory[0]).Where(x=>x.BaseId==r.Item).Sum(x=>(long)x.Quantity);
       bool pass=units==r.DepotUnits&&Count(carrierInv,r.Item)==0&&eSquad.Money==r.EmployerCats&&wSquad.Money==r.WorkerCats&&sSquad.Money==r.SellerCats;
       End($"cold pass={pass} sameNativeDepot={site.Id} item={r.Item} savedPhysical={units} carrier={Count(carrierInv,r.Item)} employer={eSquad.Money} workerSquad={wSquad.Money} seller={sSquad.Money} paid={r.Paid}; no replay or hydration");
       return;
     }
     if(!loaded){
       loaded=true;
       if(w.Machines.Find(site.Id) is null){
         var g=SaveGame.Load(save);
         if(!g.Zones.TryGetValue(site.Zone,out var z)||
            z.BuildingList?.Instances.FirstOrDefault(b=>b.Id==site.Id&&b.Target==site.Record) is not {} instance)
           {End("no exact prior native depot");return;}
         var disk=z.File.Records.Where(x=>instance.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
            .SelectMany(x=>SaveInventory.Read(z.File,x)).ToArray();
         var matched=z.File.Records.Where(x=>instance.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.GamestateBuilding&&
                 x.Strings.GetValueOrDefault("owner faction ID")==ownerName).Count();
         if(matched!=1||disk.Length==0||disk.Select(x=>x.BaseId).Distinct(StringComparer.Ordinal).Count()!=1||
           production.Ensure(w,site) is not {Data.IsStorage:true,Storage:{Items.Count:0}} loadedSite)
           {End("prior depot records ambiguous; no source reconstruction");return;}
         TownMachineSave.Restorer(g,data.Items)(new TownBuilding(site.Id,site.Record,site.Name,site.Position,0,false,false,[]){Zone=site.Zone},loadedSite);
         if(disk.Sum(x=>(long)x.Quantity)!=Count(loadedSite.Storage!,disk[0].BaseId)){End("scoped test resume disagreed with native saved quantity");return;}
         log($"NPC_PROCURE_SCOPE native disk fixture owner={ownerName} physical={disk.Sum(x=>(long)x.Quantity)} once=True");
       }
     }
     if(w.Machines.Find(site.Id) is not {Data.IsStorage:true,Storage:{} stock}){End("no physical site storage");return;}
     if(stage==0){
       if(w.Tick<2100)return;
       var stockTypes=stock.Items.Select(x=>x.Record).Distinct(StringComparer.Ordinal).ToArray();
       if(stockTypes.Length!=1){End("exact QA deficit requires one physically identified existing SKU");return;}
       sku=stockTypes[0];expectedStock=(int)Count(stock,sku);
       var stores=w.Squads.All.Where(s=>s.Faction==site.Owner&&s.Shop?.Building is {Length:>0}&&s.Shop.Building!=site.Id&&
          w.Characters.TryResolveNext(s.Leader,out int i)&&Duty(w,i)).ToArray();
       var budget=stores.Select(s=>s.Money).DefaultIfEmpty(0).Max();
       if(budget<=0){End("no real NPC employer purse available");return;}
       var offerings=ProcurementDiscovery.Scan(w,new(site.Id,ownerName,sku,1,budget));
       foreach(var o in offerings.Offers.Where(x=>x.Distance<=850)){
          var selling=stores.Where(s=>s.Shop!.Building==o.Counter).Take(2).ToArray();
          var advanceSponsor=stores.Where(s=>s.Shop!.Building!=o.Counter&&s.Money>=o.NativeBaseTotal).OrderByDescending(s=>s.Money).FirstOrDefault();
          if(selling.Length!=1||advanceSponsor is null)continue;
          var person=w.Squads.All.Where(s=>s.Faction==site.Owner&&s.Shop is null&&s.Members.Count==1&&s.Ai is {Contract:null}&&
              s.Id!=advanceSponsor.Id&&s.Id!=selling[0].Id&& w.Characters.TryResolveNext(s.Leader,out var j)&&Duty(w,j)&&
              w.Characters.Cold(j) is {Inventory:{},OrderQueue.Count:0} c&&
              c.Running?.Row.ToString() is ("RelaxInTownPackage" or "Shopping" or "StayInHome")&&
              Vector3.Distance(w.Characters.Next[j].Position,site.Position)<700)
            .OrderBy(x=>Vector3.Distance(w.Characters.Next[x.Leader.Slot].Position,site.Position)).FirstOrDefault();
          if(w.Fixtures.Find(o.Fixture) is not {} fixture||person is null||person.Money<0)continue;
          var here=w.Characters.Next[person.Leader.Slot].Position;
          if(Dock(w,fixture.Position,here) is not {} walkTo)continue;
          var command=w.GiveOrder(person.Leader,TaskType.MoveCusOrdered,point:walkTo);
          if(!command.CanRun)continue;
          goal=o;payer=advanceSponsor;npc=person;supplier=selling[0];carrier=person.Leader;start=w.Tick;tag=Guid.NewGuid().ToString("N");advance=o.NativeBaseTotal;
          if(person.Money>int.MaxValue-advance){End("advance exceeds native purse");return;}
          sponsorStart=payer.Money;buyerStart=npc.Money;sellerStart=supplier.Money;
          payer.Money-=advance;npc.Money+=advance;
          stage=1;
          log($"NPC_PROCURE_ROUTE tick={w.Tick} stable={w.LastingIds.GetOrGive(carrier).Value} sku={sku} source={o.Counter} deposit={Depot} physicalBefore={expectedStock}; advance conserved {sponsorStart}->{payer.Money} {buyerStart}->{npc.Money}");
          return;
       }
       if(w.Tick>=6900)End("no validated pair of real seller, NPC buyer, advance sponsor and native approach");
       return;
     }
     if(goal is not {} request||sku is null||tag is null||payer is null||npc is null||supplier is null||
        !w.Characters.TryResolveNext(carrier,out var i2)||!Duty(w,i2)||w.Characters.Cold(i2)?.Inventory is not {} bag||
        supplier.Shop is not {} shop||shop.Building!=request.Counter||!w.Characters.TryResolveNext(supplier.Leader,out var si)||!Duty(w,si))
     {End("actor/shop eligibility lost; no replacement from air");return;}
     if(w.Tick-start>=11000){End($"native route timeout phase={stage}; no assigned fallback");return;}
     var pos=w.Characters.Next[i2].Position;
     if(stage==1){
       if(w.Fixtures.Find(request.Fixture) is not {Contents:{}} f){End("physical seller grid no longer resolves");return;}
       if(Vector3.Distance(pos,f.Position)>58)return;
       if(Count(stock,sku)!=expectedStock||payer.Money!=sponsorStart-advance||npc.Money!=buyerStart+advance||supplier.Money!=sellerStart)
       {End("existing accounts or depot changed before payment");return;}
       var match=f.Contents!.Items.FirstOrDefault(x=>x.Record==sku&&PlainGoodsIdentity.CanCompare(x,request.Lot)&&x.TagOf(Marker)=="");
       if(match is null){End("exact physical quote lot vanished");return;}
       long now=trade.Market(w).StackPrice(match.WithQuantity(1),false,shop.Terms,supplier.Faction);
       if(now<=0||now!=advance||now>npc.Money||supplier.Money>int.MaxValue-now){End("updated native base quote or wallets invalid");return;}
       long pre=Count(bag,sku);
       match.SetTag(Marker,tag);
       var purchased=ExactCargoTransfer.Try(f.Contents!,bag,Marker,tag,1);
       foreach(var row in f.Contents!.Items.Where(x=>x.TagOf(Marker)==tag))row.SetTag(Marker,"");
       if(purchased!=ExactCargoTransfer.Result.Moved||Count(bag,sku)!=pre+1){End($"physical vendor transfer refused {purchased}");return;}
       npc.Money-=now;supplier.Money+=now;paid=now;stage=2;
       log($"NPC_PROCURE_PURCHASE tick={w.Tick} item={sku} physicalBuyer={pre}->{Count(bag,sku)} sellerCats={sellerStart}->{supplier.Money} buyerCats={buyerStart+advance}->{npc.Money} warehouse={Count(stock,sku)}");
       if(Dock(w,site.Position,pos) is not {} dock){End("purchased lot held, native depot path not resolved; no restock");return;}
       var route=w.GiveOrder(carrier,TaskType.MoveCusOrdered,point:dock);
       log($"NPC_PROCURE_WALK_TO_DEPOT tick={w.Tick} native={route} currentDistance={Vector3.Distance(pos,site.Position):F1}");
       return;
     }
     if(stage==2){
       if(Vector3.Distance(pos,site.Position)>65)return;
       if(Count(stock,sku)!=expectedStock||npc.Money!=buyerStart||supplier.Money!=sellerStart+paid||payer.Money!=sponsorStart-advance)
       {End("independent movement/ledger changed before destination handoff");return;}
       var moved=ExactCargoTransfer.Try(bag,stock,Marker,tag,1);
       if(moved!=ExactCargoTransfer.Result.Moved||Count(stock,sku)!=expectedStock+1){End($"physical storage transfer refused {moved}");return;}
       foreach(var item in stock.Items.Where(x=>x.TagOf(Marker)==tag))item.SetTag(Marker,"");
       receipt=new(w.LastingIds.GetOrGive(payer.Leader).Value,w.LastingIds.GetOrGive(carrier).Value,w.LastingIds.GetOrGive(supplier.Leader).Value,
          payer.Money,npc.Money,supplier.Money,sku,expectedStock+1,paid);
       End($"pass=True actualNpc=True item={sku} payer={sponsorStart}->{payer.Money} workerSquad={buyerStart}->{npc.Money} seller={sellerStart}->{supplier.Money} depot={expectedStock}->{Count(stock,sku)} paid={paid} engineWalk+serialPhysicalSettlement");
     }
   }
 }
}
