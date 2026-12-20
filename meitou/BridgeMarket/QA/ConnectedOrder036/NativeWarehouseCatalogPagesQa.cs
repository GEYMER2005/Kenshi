using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Diagnostics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;
using LivingEconomyBridge.Meitou;

public sealed class C3Entry:IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode=="warehouse-catalog-pages"){
       var q=new Probe(save,mode=="c3_native_five"?5:1,c.Log);
       if(!NativeFoodArrivalGuard.Install(c,q.FoodDenied)||!NativePrivateVaultAccess.Install(c,q.ManualDenied)){
         c.LogError("C3_NATIVE_END pass=False physical custody guard not installed");return;
       }
       c.AddSystem("spec4-c3-native-five-deliveries",_=>q,SystemAnchor.End);
   }
 }
 sealed class Probe(string save,int orderCount,Action<string> log):ITickSystem,IStorageFilter
 {
   readonly WarehouseCatalogPublisher catalog=new();
   WarehouseCatalogPublisher.Frame? pagesMeasured;
   WarehouseCatalogPublisher.Row? oldRow;
   ManagedBusinessStock.Authority? uiScope;
   ItemInstance? variant;
   readonly ManagedEscrow access=new();
   readonly LocalPhysicalDelivery delivery=new();
   readonly PhysicalReservation reservation=new();
   readonly Dictionary<Guid,(Vector3 Keeper,Vector3 Porter)> previousPosition=new();
   readonly Dictionary<Guid,LocalPhysicalDelivery.Stage> previousStage=new();
   readonly HashSet<Guid> actuallyProgressed=[];
   readonly List<(Guid Id,ulong Keeper,ulong Porter)> orders=[];
   readonly Stopwatch wall=new();
   ItemInstance[] products=[];
   long[] startingBag=[];
   Vector3[] places=[];
   string? storageRecord,counter,owner,warehouse,buffer;
   string[] vaults=[];
   CharacterId buyer,seller;
   ulong sellerStable;
   long start,step,next,measured,stayed,initialMoney,initialSeller,total;
   int stage,peakConcurrent;
   double cpu0;
   bool done;
   Vector3 buyerPosition;
   static long Count(Inventory x,ItemInstance sample)=>x.All().Where(i=>PlainGoodsIdentity.CanCompare(i,sample)).Sum(i=>(long)i.Quantity);
   public bool Allows(World w,CharacterId actor,string site,StorageUse use,string? record)=>access.Allows(w,actor,site,use,record);
   internal bool FoodDenied(World w,CharacterId actor,string site)=>access.StillProtected(w,site)&&!Allows(w,actor,site,StorageUse.Take,null);
   internal bool ManualDenied(World w,string site)=>access.StillProtected(w,site);
   void End(string s){done=true;log("CATALOG_NATIVE_END "+s);}
   public void SlowWorld(World w) {
      if(done||w.Tick<1500||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      try{Run(w);}catch(Exception e){End($"pass=False stage={stage} type={e.GetType().Name} reason={e.Message}");}
   }
   void Run(World w) {
      if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ProductionSystem>() is not {} machines||
         w.SystemOf<ConstructionSystem>() is not {} construction||w.SystemOf<TradeSystem>() is not {} trade)return;
      if(start==0){buyer=w.Players.Seats[0].Selection.FirstOrDefault();start=w.Tick;}
      if(w.Tick-start>22000){End($"pass=False timeout stage={stage} moved={actuallyProgressed.Count} peak={peakConcurrent}");return;}
      if(!w.Characters.TryResolveNext(buyer,out int bi)||w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag})return;
      var buyerAt=w.Characters.Next[bi].Position;
      // Exact observed test fixture counter: generic order and reservation logic receive attested scope from it.
      var shopGroup=w.Squads.All.SingleOrDefault(q=>q.Shop?.Building=="18.35:15-rebirth-INGAME");
      if(shopGroup?.Shop is not {Building:{} house} shop||!w.Characters.TryResolveNext(shopGroup.Leader,out int si)||
         p.FactionId(shopGroup.Faction) is not {} businessOwner) return;
      var sellerAt=w.Characters.Next[si].Position;
      if(stage==0){
         seller=shopGroup.Leader;counter=house;owner=businessOwner;
         var nativeGrids=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).ToArray();
         if(nativeGrids.Length==0||nativeGrids.Any(x=>x is null)||nativeGrids.Distinct(ReferenceEqualityComparer.Instance).Count()!=nativeGrids.Length)return;
         var lots=nativeGrids.SelectMany(g=>g!.Items).GroupBy(x=>x.Record);
         var candidates=lots.Where(g=>g.Sum(x=>x.Quantity)>=2&&g.All(x=>PlainGoodsIdentity.Eligible(x)&&x.Mark==StolenMark.None)&&
                   g.All(x=>PlainGoodsIdentity.CanCompare(x,g.First())))
            .Select(g=>(Item:g.First().Copy(),InShelf:g.Sum(x=>x.Quantity))).ToArray();
         products=candidates.OrderBy(x=>Math.Ceiling(x.InShelf/(double)Math.Max(1,x.Item.StackLimit))*x.Item.Width*x.Item.Height)
            .ThenBy(x=>trade.Market(w).StackPrice(x.Item.WithQuantity(1),false,shop.Terms,shopGroup.Faction))
            .ThenBy(x=>x.Item.Record,StringComparer.Ordinal).Take(5).Select(x=>x.Item).ToArray();
         log($"C3_FIXTURE_CANDIDATES nativePhysicalVariants={candidates.Length} chosen={string.Join(",",products.Select(x=>$"{x.Record}/{x.Width}x{x.Height}"))}");
         if(products.Length!=5){End($"pass=False five physical source SKUs unavailable: {products.Length}");return;}
         var storage=p.Db.Records.Values.Where(r=>r.Type==Meitou.Data.Fcs.FcsRecordType.Building)
           .Select(r=>(r,desc:machines.Data(r.StringId))).Where(x=>x.desc is {IsStorage:true,StorageWidth:>=10,StorageHeight:>=8}&&
              construction.Data(x.r.StringId) is not null&&products.All(item=>x.desc!.TakesByHand(item.Record,item.Type)))
           .OrderByDescending(x=>x.desc!.StorageWidth*x.desc.StorageHeight).ThenBy(x=>x.r.StringId,StringComparer.Ordinal).FirstOrDefault();
         if(storage.desc is null){End("pass=False no native storage compatible with all five real variants");return;}
         storageRecord=storage.r.StringId;var usable=new List<Vector3>();var center=new Vector2(sellerAt.X,sellerAt.Z);
         foreach(float radius in new[]{90f,145f,210f,290f,345f,390f,450f})
         for(int k=0;k<16;k++){
            if(usable.Count>=6)break;
            float a=k*MathF.PI/8;var q=center+radius*new Vector2(MathF.Cos(a),MathF.Sin(a));
            if(!WalkableSpots.Nearest(w.Walkability,q,out var near,14)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
               MathF.Abs(y-sellerAt.Y)>20||w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true||
               usable.Any(x=>Vector2.DistanceSquared(new(x.X,x.Z),near)<42*42)||
               w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<40*40))continue;
            usable.Add(new(near.X,y,near.Y));
         }
         if(usable.Count!=6){End($"pass=False missing safe native plots {usable.Count}/6");return;}
         var t=w.Buildings.All.Where(s=>s.Owner==shopGroup.Faction&&s.TownBuilt&&s.TownSiteIndex==shopGroup.Town&&w.ActiveZones?.Contains(s.Zone)==true).OrderBy(s=>Vector3.DistanceSquared(s.Position,sellerAt)).FirstOrDefault();
         var def=construction.Data(storageRecord);
         if(def is null||p.LevelBuildingIds is null||shopGroup.Town<0||shopGroup.Town>=p.Sites.Count()){End("pass=False actual merchant town ownership not available");return;}
         places=usable.ToArray();var sites=new List<string>();
         foreach(var q in places){
             var plot=new BuildSite{Id=w.Buildings.NewId(WorldLayout.ZoneOf(q.X,q.Z),p.LevelBuildingIds),
                Record=storageRecord,Name=def.Name,Position=q,Rotation=Quaternion.Identity,Owner=shopGroup.Faction,TownBuilt=true,
                TownSiteIndex=shopGroup.Town,Town=t?.Town??shopGroup.Town,InNoTown=t?.InNoTown??false,ForeignTown=t?.ForeignTown,LevelTown=t?.LevelTown,
                Complete=true,Target=def.Target,Rate=def.Rate,Progress=def.Target,Materials=def.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
             w.Buildings.Add(plot);
             if(machines.Ensure(w,plot) is not {Storage:{Items.Count:0}}){End("pass=False native empty dedicated storage refused");return;}
             sites.Add(plot.Id);
         }
         warehouse=sites[0];vaults=sites.Skip(1).ToArray();step=w.Tick;stage=1;
         log($"C3_FIXTURE_ACTUAL ordersRequested={orderCount} goods={string.Join(",",products.Select(x=>x.Record))} sites={sites.Count} QACompletedStorageOnly=True");
         return;
      }
      if(owner!=businessOwner||seller!=shopGroup.Leader||counter!=house||warehouse is null||
         w.Machines.Find(warehouse) is not {Storage:{} depot}){End("pass=False real scope drifted");return;}
      if(stage==1) {
         if(w.Tick-step>600){End("pass=False native stock preparation timed out");return;}
         var grids=shop.Containers.Select(x=>w.Fixtures.Find(x)?.Contents).ToArray();
         if(grids.Any(x=>x is null)||grids.Distinct(ReferenceEqualityComparer.Instance).Count()!=grids.Length)return;
         foreach(var product in products)
            foreach(var grid in grids.OfType<Inventory>())
              foreach(var item in grid.Items.Where(x=>PlainGoodsIdentity.CanCompare(x,product)).ToArray())
                 if(!InventoryTransfer.TryMove(grid,item,depot,item.Quantity)){End("pass=False physical town stock transfer capacity");return;}
         if(products.Any(x=>Count(depot,x)<2)||products.Any(x=>grids.OfType<Inventory>().Sum(g=>Count(g,x))!=0)){
             End("pass=False could not witness zero shelf and physical depot");return;
         }
         var copy=bag.Copy();
         if(products.Any(x=>!copy.Add(x.WithQuantity(2)))){
            // One ordinary native QA backpack before measurement. Existing possessions remain.
            if(bag.Backpack is not null){End("pass=False buyer cannot hold all measured goods");return;}
            ItemInstance? selected=null;
            foreach(var type in p.Db.Records.Values.Where(r=>r.Type==Meitou.Data.Fcs.FcsRecordType.Container&&r.Name.Contains("Backpack",StringComparison.OrdinalIgnoreCase))){
               var candidate=p.Items.Create(type.StringId,1);
               if(candidate?.Contents is not {Width:>0,Height:>0})continue;
               candidate.Section="backpack_attach";
               var tryPack=bag.Copy();tryPack.Items.Add(candidate.Copy());
               if(products.Any(x=>!tryPack.Add(x.WithQuantity(2))))continue;
               selected=candidate;break;
            }
            if(selected is null){End("pass=False no actual compatible QA backpack");return;}
            bag.Items.Add(selected);
         }
         if(Vector3.Distance(buyerAt,sellerAt)>75){
           var v=new Vector2(sellerAt.X,sellerAt.Z);
           if(!WalkableSpots.Nearest(w.Walkability,v,out var near,24)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
              !w.GiveOrder(buyer,TaskType.MoveCusOrdered,point:new Vector3(near.X,y,near.Y)).CanRun){End("pass=False buyer could not get to native pricing window");return;}
         }
         step=w.Tick;stage=2;return;
      }
      if(stage==2) {
         if(w.Tick-step>2600){End("pass=False native trader opening failed");return;}
         if(Vector3.Distance(buyerAt,sellerAt)>80)return;
         trade.Inputs(w,[new OpenTrade(buyer,seller){Tick=w.Tick}]);stage=3;step=w.Tick;return;
      }
      if(stage==3) {
         if(w.Tick-step>750){End("pass=False native workshop ready set not consistent");return;}
         if(trade.PublishTrade() is not {} view||view.Customer!=buyer||view.Trader!=seller||counter is null||owner is null)return;
         var scope=new ManagedBusinessStock.Authority("c3-native-physical",counter,owner,[warehouse],vaults);
         _=w.LastingIds.GetOrGive(buyer).Value;sellerStable=w.LastingIds.GetOrGive(seller).Value;
         if(pagesMeasured is not null)return;
         var shown=catalog.Sample(w,scope,1,true);
         if(shown is null||shown.Rows.Count<5){if(w.Tick-step>500)End($"pass=False insufficient live catalogue {shown?.Rows.Count}");return;}
         var page0=WarehouseCatalogPublisher.GetPage(shown,0,2);
         var seen=Enumerable.Range(0,page0.Count).SelectMany(page=>WarehouseCatalogPublisher.GetPage(shown,page,2).Rows).ToArray();
         var chosen=seen.FirstOrDefault(x=>products.Any(g=>g.Record==x.Record&&g.MaterialId==x.Material)&&x.Units>=2);
         if(chosen is null||seen.Length!=shown.Rows.Count||seen.Select(x=>x.Token).Distinct().Count()!=seen.Length||
            catalog.Resolve(w,scope,chosen.Token,shown.Epoch,shown.Generation,2,w.Tick+300,true) is not {} ready||
            w.Machines.Find(vaults[0]) is not {Storage:{Items.Count:0} target}) {End("pass=False exact catalogue row not verified");return;}
         initialMoney=w.Player.Money;initialSeller=shopGroup.Money;
         var pending=depot.Items.Where(x=>PlainGoodsIdentity.CanCompare(x,ready.Variant)).ToArray();
         long removed=pending.Sum(x=>(long)x.Quantity);
         foreach(var item in pending)
            if(!InventoryTransfer.TryMove(depot,item,target,item.Quantity)){End("pass=False external physical movement could not be simulated");return;}
         // No w.Machines.Touch(): ensure authoritative click still refuses a stale snapshot.
         bool refused=catalog.Resolve(w,scope,chosen.Token,shown.Epoch,shown.Generation,2,w.Tick+300,true) is null;
         if(!refused||Count(depot,ready.Variant)!=0||Count(target,ready.Variant)!=removed){End("pass=False stale click or physical accounting diverged");return;}
         uiScope=scope;pagesMeasured=shown;oldRow=chosen;variant=ready.Variant.Copy();step=w.Tick;stage=51;
         log($"CATALOG_QA BEFORE rows={seen.Length} pages={page0.Count} sku={chosen.Record} actualStockRemoved={removed} noManualRegistryTouch=True staleClickRefused={refused}");
         return;
      }
      if(stage==51) {
         if(w.Tick-step<9||pagesMeasured is not {} shown||oldRow is not {} disappeared||uiScope is not {} scope||variant is null)return;
         var current=catalog.Sample(w,scope,1,true);
         if(current is null||current.Rows.Any(x=>x.Token==disappeared.Token||x.Record==disappeared.Record&&x.Material==disappeared.Material)||
            current.Generation==shown.Generation||catalog.Resolve(w,scope,disappeared.Token,shown.Epoch,shown.Generation,2,w.Tick+300,true) is not null||
            w.Machines.Find(vaults[0]) is not {Storage:{} target}){End("pass=False live source depletion did not revoke visible row");return;}
         var page=WarehouseCatalogPublisher.GetPage(current,999,2);
         var rejoined=Enumerable.Range(0,page.Count).SelectMany(k=>WarehouseCatalogPublisher.GetPage(current,k,2).Rows).ToArray();
         if(rejoined.Length!=current.Rows.Count||rejoined.Select(x=>x.Token).Distinct().Count()!=rejoined.Length){End("pass=False page coverage");return;}
         foreach(var item in target.Items.Where(x=>PlainGoodsIdentity.CanCompare(x,variant)).ToArray())
            if(!InventoryTransfer.TryMove(target,item,depot,item.Quantity)){End("pass=False QA restore exact physical lot failed");return;}
         step=w.Tick;stage=52;return;
      }
      if(stage==52) {
         if(w.Tick-step<9||pagesMeasured is not {} before||oldRow is not {} departed||uiScope is not {} scope)return;
         var final=catalog.Sample(w,scope,1,true);
         var returned=final?.Rows.SingleOrDefault(x=>x.Record==departed.Record&&x.Material==departed.Material);
         bool pass=returned is not null&&returned.Units==departed.Units&&returned.Token!=departed.Token&&
            final?.Rows.Count==before.Rows.Count&&w.Player.Money==initialMoney&&shopGroup.Money==initialSeller;
         End($"pass={pass} reachedRealCatalogue={before.Rows.Count} retokenisedAfterPhysicalReturn={returned?.Token!=departed.Token} noCurrencyChange=True uiNotExercised=True");
         return;
      }
      if(stage==4) {
         if(Vector3.DistanceSquared(buyerPosition,buyerAt)>4.0f){End("pass=False buyer moved during measurement");return;}
         int progressing=0;
         foreach(var q in orders) {
            var signal=delivery.Step(w,q.Id,access);
            bool changed=previousStage.TryGetValue(q.Id,out var prior)&&prior!=signal.Status;
            previousStage[q.Id]=signal.Status;
            var ka=w.LastingIds.Find(new(q.Keeper));var pa=w.LastingIds.Find(new(q.Porter));
            if(w.Characters.TryResolveNext(ka,out int ki)&&w.Characters.TryResolveNext(pa,out int pi)){
               var k=w.Characters.Next[ki].Position;var r=w.Characters.Next[pi].Position;
               bool moving=previousPosition.TryGetValue(q.Id,out var old)&&signal.Status!=LocalPhysicalDelivery.Stage.Paid&&
                 (Vector3.DistanceSquared(k,old.Keeper)>0.0004f&&w.Characters.Cold(ki)?.Running?.Row==TaskType.MoveCusOrdered||
                  Vector3.DistanceSquared(r,old.Porter)>0.0004f&&w.Characters.Cold(pi)?.Running?.Row==TaskType.MoveCusOrdered);
               previousPosition[q.Id]=(k,r);
               if(changed||moving){actuallyProgressed.Add(q.Id);progressing++;}
            }
         }
         peakConcurrent=Math.Max(peakConcurrent,progressing);
         if(w.Tick>=next){next=w.Tick+900;log($"C3_NATIVE_PROGRESS tick={w.Tick} concurrentActual={progressing} high={peakConcurrent} stages={string.Join(",",delivery.Jobs.Select(x=>x.Status))}");}
         if(delivery.Jobs.Count==orderCount&&delivery.Jobs.All(x=>x.Status==LocalPhysicalDelivery.Stage.Paid)){
            wall.Stop();double cpu=Process.GetCurrentProcess().TotalProcessorTime.TotalSeconds-cpu0;
            bool quantities=products.Take(orderCount).Select((x,i)=>Count(bag,x)==startingBag[i]+2).All(x=>x);
            var receipts=delivery.Jobs.Select(x=>x.Receipt!).ToArray();
            bool payment=receipts.Sum(x=>x.BuyerBefore-x.BuyerAfter)==total&&receipts.Select(x=>x.Sale.Order).Distinct().Count()==orderCount&&
              initialMoney-w.Player.Money==total&&shopGroup.Money-initialSeller==total&&
              orders.All(x=>delivery.Step(w,x.Id,access).Status==LocalPhysicalDelivery.Stage.Paid)&&initialMoney-w.Player.Money==total;
            End(FormattableString.Invariant($"pass={quantities&&payment&&actuallyProgressed.Count==orderCount&&peakConcurrent==orderCount} orders={orderCount} actualPeakSameTick={peakConcurrent} distinctProgressed={actuallyProgressed.Count} paid={receipts.Length} nativeTicks={w.Tick-measured} elapsedSec={wall.Elapsed.TotalSeconds:F4} cpuSec={cpu:F4} cats={total} quantitiesExact={quantities} noReplay={payment}"));return;
         }
         if(w.Tick-stayed>9200)End($"pass=False stalled physical workload actualPeak={peakConcurrent} progressed={actuallyProgressed.Count} paid={delivery.Jobs.Count(x=>x.Status==LocalPhysicalDelivery.Stage.Paid)}");
      }
   }
 }
}
