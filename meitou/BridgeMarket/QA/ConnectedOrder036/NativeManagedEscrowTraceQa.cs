using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")is ("two_native_escrow_control" or "two_native_escrow_challenge"))
       c.AddSystem("spec4-two-native-buyer-window",_=>new Probe(c.Log,save,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="two_native_escrow_challenge"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool challenge):ITradeObserver,IItemUseObserver,IStorageFilter,IGoodsTakenObserver
 {
   CharacterId a,b,seller;
   bool done;
   int stage;
   long start, buyerCats,sellerCats;
   Inventory? grid;
   ItemInstance? nativePattern;
   bool rowsLogged;
   ItemInstance? lot;
   InventoryItemToken? stale;
   Inventory? escrow;
   string? escrowRec,tag,sku;
   Vector3 escrowPos;
   long attemptAt, bBefore, aBefore;
   const string Marker="bridge-spec4-two-buyers";
   int Desired;
   bool SaleObserved;
   long sealedAt;
   readonly ManagedEscrow managed=new();
   public bool Allows(World w,CharacterId who,string storage,StorageUse use,string? record)
      => managed.Allows(w,who,storage,use,record);
   void ReportTake(World w,in GoodsTaken take)
   {
      if(stage<2||done||take.Record!=sku)return;
      log($"BUYERS_NATIVE_TAKE tick={take.Tick} site={take.Site} actor={take.Taker} item={take.Record} units={take.Units}");
   }
   void IGoodsTakenObserver.GoodsTaken(World w,in GoodsTaken take)=>ReportTake(w,in take);
   public void ItemUsedUp(World w,in ItemUsed use)
   {
      if(stage<2||done||use.Record!=sku)return;
      log($"BUYERS_NATIVE_USE tick={use.Tick} reason={use.Kind} item={use.Record} amount={use.Amount} whole={use.Finished} site={use.Site} actor={use.User}");
   }
   const string ExpectedFixtureRecord="42334-changes_otto.mod";
   public void Traded(World w,in TradeSale sale)
   {
     if(stage<3||done||sale.Record!=sku)return;
     SaleObserved=true;
     log($"BUYERS_TRACE_NATIVE_SALE tick={sale.Tick} buyer={sale.Buyer.Character} seller={sale.Seller.Character} item={sale.Record} units={sale.Units} price={sale.Price} delivered={sale.Delivered}");
   }
   void Trace(World w,string label,Inventory bagA,Inventory bagB,Meitou.Simulation.Trading.Shop shop)
   {
     if(sku is null)return;
     long By(Inventory? g)=>g?.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity)??-1;
     long Held(Inventory? g)=>g?.All().Where(x=>x.TagOf(Marker)==tag).Sum(x=>(long)x.Quantity)??-1;
     var people=w.Squads.All.SelectMany(x=>x.Members).Distinct().Where(id=>w.Characters.TryResolveNext(id,out _))
       .Select(id=>(id,g:w.Characters.Cold(id.Slot)?.Inventory)).Where(x=>Held(x.g)>0)
       .Select(x=>$"{x.id}:{Held(x.g)}").Take(12);
     var boxes=w.Machines.All.Where(m=>Held(m.Storage)>0).Select(m=>$"{m.Site}:{Held(m.Storage)}").Take(12);
     log($"BUYERS_TRACE {label} tick={w.Tick} escrowSku={By(escrow)} escrowMarked={Held(escrow)} a={By(bagA)} b={By(bagB)} shelf={Physical(w,shop,sku)?.Sum(p=>p.Item.Quantity)} carrierTagged={string.Join(",",people)} storeTagged={string.Join(",",boxes)}");
   }
   void End(string s){log("BUYERS_END "+s);done=true;}
   static (Inventory Grid,ItemInstance Item)[]? Physical(World w,Meitou.Simulation.Trading.Shop shop,string record)
   {
     var evidence=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).ToArray();
     if(evidence.Any(g=>g is null)||evidence.Distinct(ReferenceEqualityComparer.Instance).Count()!=evidence.Length)return null;
     return evidence.OfType<Inventory>().SelectMany(g=>g.Items.Where(x=>x.Record==record).Select(x=>(g,x))).ToArray();
   }
   static bool EscrowAll((Inventory Grid,ItemInstance Item)[] rows,Inventory destination,string label)
   {
      var stores=rows.Select(x=>x.Grid).Distinct<Inventory>(ReferenceEqualityComparer.Instance).ToArray();
      var backups=stores.Append(destination).Select(g=>(Live:g,Stored:g.Copy())).ToArray();
      bool wanted=true;
      try
      {
         foreach(var (_,item) in rows)item.SetTag(Marker,label);
         foreach(var g in stores){
            int n=rows.Where(x=>ReferenceEquals(x.Grid,g)).Sum(x=>x.Item.Quantity);
            if(ExactCargoTransfer.Try(g,destination,Marker,label,n)!=ExactCargoTransfer.Result.Moved){wanted=false;break;}
         }
         if(wanted)return true;
      }
      catch(Exception e) when(e is InvalidOperationException or ArgumentException){}
      foreach(var (live,copy) in backups){live.Items.Clear();live.Items.AddRange(copy.Items);}
      return false;
   }
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<TradeSystem>() is not {} trade){End("native trade absent");return;}
     var seat=w.Players.Seats[0];
     if(stage==0){
       var actors=seat.Selection.Distinct().Where(x=>w.Characters.TryResolveNext(x,out var slot)&&
          w.Characters.Cold(slot) is {IsPlayer:true,Medical:{Dead:false},Inventory:{},InCombat:false}).Take(3).ToArray();
       if(actors.Length!=2){if(w.Tick>3500)End("native probe needs two selected existing player characters");return;}
       a=actors[0];b=actors[1];
       if(!w.Characters.TryResolveNext(a,out var aS)||!w.Characters.TryResolveNext(b,out var bS))return;
       Vector3 aPos=w.Characters.Next[aS].Position,bPos=w.Characters.Next[bS].Position;
       var all=w.Squads.All.Where(s=>s.Shop is not null&&w.Characters.TryResolveNext(s.Leader,out var i)&&
            w.Characters.Cold(i) is {IsPlayer:false,Medical:{Dead:false}})
          .OrderBy(x=>Vector3.Distance(aPos,w.Characters.Next[x.Leader.Slot].Position)).ToArray();
       foreach(var merchant in all){
         if(merchant.Shop is not {Containers.Count:>0} offered||!offered.Containers.Any(k=>w.Fixtures.Find(k)?.Contents?.Items.Any(x=>x.Record==ExpectedFixtureRecord)==true))continue;
         var spot=w.Characters.Next[merchant.Leader.Slot].Position;
         if(Vector3.Distance(aPos,spot)>360||Vector3.Distance(bPos,spot)>360||merchant.Shop is null)continue;
         seller=merchant.Leader;start=w.Tick;
         var aId=w.LastingIds.GetOrGive(a).Value;var bId=w.LastingIds.GetOrGive(b).Value;
         if(aId==0||bId==0||aId==bId){End("not two stable actor identities");return;}
         w.Commands.Enqueue(new SelectCommand([a]){Tick=w.Tick+1});
         w.Commands.Enqueue(new OpenTrade(a,seller){Tick=w.Tick+2});
         log($"BUYERS_OPEN_A tick={w.Tick} stableA={aId} stableB={bId} sharedPurse=True; inspect physical stock after real native open");
         stage=1;return;
       }
       if(w.Tick>4200)End("no live native seller near both real players");return;
     }
     if(w.Tick-start>7500){End($"native buyer context wait timed out phase={stage}");return;}
     var vendor=w.Squads.All.FirstOrDefault(x=>x.Leader==seller);
     if(vendor?.Shop is not {} shop){End("native seller unavailable");return;}
     if(stage>1&&(grid is null||lot is null||vendor.Money!=sellerCats||w.Player.Money!=buyerCats))
     {End("native purse or physical lot baseline mismatch");return;}
     if(!w.Characters.TryResolveNext(a,out var aS2)||!w.Characters.TryResolveNext(b,out var bS2)||
        w.Characters.Cold(aS2) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bagA}||
        w.Characters.Cold(bS2) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bagB})
     {End("distinct native buyer inventories unavailable");return;}
     if(ReferenceEquals(bagA,bagB)){End("same native buyer inventory");return;}
     var view=trade.PublishTrade(w,seat);
     if(stage==1&&view is {} aa&&aa.Trader==seller&&aa.Customer==a){
        int flags=0;
        var ready=aa.Stock.Where(x=>x.Record==ExpectedFixtureRecord&&x.Quantity is >=1 and <=8&&x.Price>0).OrderBy(x=>Math.Abs(x.Quantity-2)).ThenBy(x=>x.Price).ToArray();
        foreach(var row in ready)
        {
           var physical=Physical(w,shop,row.Record);
           if(physical is null)continue;
           if(!rowsLogged)log($"BUYERS_RECONCILE record={row.Record} nativeVisible={row.Quantity} physicalUnits={physical.Sum(v=>v.Item.Quantity)} physicalLots={physical.Length}");
           if(physical.Length==0||physical.Sum(p=>p.Item.Quantity)!=row.Quantity||
              physical.Any(p=>p.Item.Mark!=StolenMark.None||!PlainGoodsIdentity.CanCompare(p.Item,physical[0].Item)))continue;
           flags++;
           var copy=bagB.Copy();
           if(!physical.All(x=>copy.Add(x.Item.Copy()))||copy.All().Where(x=>x.Record==row.Record).Sum(x=>x.Quantity)!=bagB.All().Where(x=>x.Record==row.Record).Sum(x=>x.Quantity)+row.Quantity)continue;
           long deficit=Math.Max(0,row.Price-w.Player.Money);
           if(deficit>vendor.Money||w.Player.Money<0||w.Player.Money>int.MaxValue-deficit)continue;
           if(deficit>0){
              long vb=w.Player.Money, vs=vendor.Money;
              w.Player.Money=vb+deficit;vendor.Money=vs-deficit;
              log($"BUYERS_QA_PAIRED_FUNDS noncommercial test preparation buyer={vb}->{w.Player.Money} vendor={vs}->{vendor.Money} conserved={w.Player.Money-vb==vs-vendor.Money}");
           }
           grid=physical[0].Grid;lot=physical[0].Item;nativePattern=lot.Copy();Desired=row.Quantity;stale=row.Token;sku=row.Record;
           log($"BUYERS_NATIVE_ROW units={Desired} nativeVisibleWhole={row.Price} record={sku}");
           break;
        }
        rowsLogged=true;
        if(lot is null||grid is null||stale is null){
           if(w.Tick-start>4000)End($"native open had no eligible exact physical row; visible={aa.Stock.Count} ordinaryRows={ready.Length} singleVariantRows={flags} vendor={shop.Building}");
           return;
        }
        buyerCats=w.Player.Money;sellerCats=vendor.Money;
        aBefore=bagA.All().Where(x=>x.Record==lot.Record).Sum(x=>(long)x.Quantity);
        bBefore=bagB.All().Where(x=>x.Record==lot.Record).Sum(x=>(long)x.Quantity);
        var pd=w.SystemOf<PopulationSystem>()?.Data;
        var p=w.SystemOf<ProductionSystem>();
        if(pd is null||p is null){End("native escrow inventory definitions unavailable");return;}
        escrowRec=pd.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
          .Select(r=>p.Data(r.StringId)).Where(m=>m is {IsStorage:true}&&m.TakesByHand(lot.Record,lot.Type))
          .Select(m=>m!.Id).FirstOrDefault();
        if(escrowRec is null){End("no native compatible QA escrow storage");return;}
        var here=w.Characters.Next[aS2].Position;
        bool placed=false;
        foreach(float radius in new[]{65f,95f,145f}){
          for(int k=0;k<8;k++){
             var point=new Vector2(here.X+MathF.Cos(k*MathF.PI/4)*radius,here.Z+MathF.Sin(k*MathF.PI/4)*radius);
             if(!WalkableSpots.Nearest(w.Walkability,point,out var q,25)||WalkableSpots.GroundLevel(w.Walkability,q) is not {} y||
                w.ActiveZones?.Contains(WorldLayout.ZoneOf(q.X,q.Y))!=true||
                w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),q)<38*38))continue;
             escrowPos=new Vector3(q.X,y,q.Y);
             w.Commands.Enqueue(new CloseTrade(){Tick=w.Tick+1});
             w.Commands.Enqueue(new DebugPlacePlayerBuildings([new PlannedBuilding(escrowRec,escrowPos,Quaternion.Identity)]){Tick=w.Tick+2});
             placed=true;break;
          }
          if(placed)break;
        }
        if(!placed){End("no safe editor plot for escrow-control QA");return;}
        log($"BUYERS_A nativeCustomer={aa.Customer} record={sku} actualSelectedUnits={Desired}; editor-controlled escrow pending");
        stage=2;return;
     }
     if(stage==2){
        if(view is not null)return;
        var q=w.Buildings.All.Where(s=>s.Record==escrowRec&&s.Owner==w.Player.Faction&&s.Complete&&
                      Vector3.Distance(s.Position,escrowPos)<5).Take(2).ToArray();
        if(q.Length!=1||w.Machines.Find(q[0].Id) is not {Storage:{}} locker||locker.Storage is not {} locked)return;
        if(sealedAt==0){
          if(w.Squads.All.Where(s=>s.Shop is not null).Any(s=>ReferenceEquals(s.Shop!.Stock,locked)||
             s.Shop.Containers.Any(id=>ReferenceEquals(w.Fixtures.Find(id)?.Contents,locked)))){
             End("escrow grid aliases actual native trader stock; nothing moved");return;
          }
          sealedAt=w.Tick;
          w.Commands.Enqueue(new SetStorageShopStock(q[0].Id,false){Tick=w.Tick+1});
          return;
        }
        if(w.Tick<=sealedAt+2)return;
        if(locker.ShopStock)return;
        if(w.SystemOf<PopulationSystem>()?.Data is not {} p||p.FactionId(q[0].Owner) is not {} owner||
           !managed.TryProtect(w,new ManagedEscrow.AllowedScope(q[0].Id,owner,save))||
           !managed.StillProtected(w,q[0].Id)){
          End("reusable service rejected exact current scope; no stock moved");return;
        }
        var takeRank=w.StorageRank(b,q[0].Id,StorageUse.Take,sku);
        var putRank=w.StorageRank(b,q[0].Id,StorageUse.Put,sku);
        if(locker.ShopStock||takeRank!=StoragePriority.Forbidden||putRank!=StoragePriority.Forbidden){
          if(w.Tick-sealedAt>90)End($"automatic storage paths could not be verified closed take={takeRank} put={putRank} inMarketStock={locker.ShopStock}");
          return;
        }
        string escrowId=q[0].Id;
        if(w.Squads.All.SelectMany(s=>s.Members).Distinct().Any(id=>w.Characters.TryResolveNext(id,out var slot)&&
          w.Characters.Cold(slot)?.HaulSite==escrowId)){
          End("native hauler already targets this escrow site; no stock moved");return;
        }
        log($"BUYERS_ESCROW_PROTECTED effectiveTake={takeRank} effectivePut={putRank} shopStock={locker.ShopStock} fixtureSite={q[0].Id} alias=False noHaulTarget=True reusableScope=True noManualPriority=True");
        if(sku is null||nativePattern is null){End("exact closed source snapshot missing");return;}
        var current=Physical(w,shop,sku);
        if(current is null||current.Sum(x=>x.Item.Quantity)!=Desired||current.Any(x=>!PlainGoodsIdentity.CanCompare(x.Item,nativePattern))||locked.Items.Count!=0)
        {End("same physical sources changed or new escrow not empty");return;}
        escrow=locked;tag=Guid.NewGuid().ToString("N");
        if(!EscrowAll(current,escrow,tag))
        {End("physical escrow rejected the exact aggregate; no partial application");return;}
        Trace(w,"after physical escrow before opening B",bagA,bagB,shop);
        w.Commands.Enqueue(new SelectCommand([b]){Tick=w.Tick+1});
        w.Commands.Enqueue(new OpenTrade(b,seller){Tick=w.Tick+2});
        log($"BUYERS_ESCROW physicalGrid=0 escrow={escrow.Items.Where(x=>x.TagOf(Marker)==tag).Sum(x=>x.Quantity)} wallets unchanged");
        stage=3;return;
     }
     if(stage==3&&view is {} bb&&bb.Trader==seller&&bb.Customer==b&&stale is not null){
        bool shown=bb.Stock.Any(x=>x.Record==sku);
        if(shown){End("reserved SKU still visible in native shop window; fail");return;}
        Trace(w,"B ready before possible stale command",bagA,bagB,shop);
        if(challenge)w.Commands.Enqueue(new BuyItem(stale,Desired){Into=b,Tick=w.Tick+1});
        attemptAt=w.Tick;
        log($"BUYERS_STALE_NATIVE_COMMAND mode={(challenge?"challenge":"control")} nativeCustomerB={bb.Customer} oldTokenFromA=True priceAffordableBefore=True");stage=4;return;
     }
     if(stage==4&&w.Tick==attemptAt+4)Trace(w,"four ticks after observation boundary",bagA,bagB,shop);
     if(stage==4&&w.Tick>=attemptAt+15){
        Trace(w,"end",bagA,bagB,shop);
        bool untouched=sku is not null&&Physical(w,shop,sku) is {Length:0}&&escrow?.Items.Where(x=>x.TagOf(Marker)==tag).Sum(x=>x.Quantity)==Desired&&
             bagA.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity)==aBefore&&
             bagB.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity)==bBefore;
        End($"pass={untouched} nativePurchaseAttempted={challenge} nativeSaleObserved={SaleObserved} actualBuyerCats={w.Player.Money} actualSellerCats={vendor.Money} samePhysicalLotStillInEscrow={escrow?.Items.Where(x=>x.TagOf(Marker)==tag).Sum(x=>x.Quantity)} sharedPurse={buyerCats} sellerPurse={sellerCats} isolatedReceiptTest=True");
     }
   }
 }
}
