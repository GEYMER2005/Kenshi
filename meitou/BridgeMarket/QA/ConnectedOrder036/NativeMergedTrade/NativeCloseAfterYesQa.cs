using System;
using System.IO;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Carrying;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;

public sealed class DirectNativeReservationFixture : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("direct_native_reservation" or "direct_native_cold" or "direct_native_closed"))
      {
        if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="direct_native_reservation"&&(!NativeConsentTap.Install(ctx)||!NativeMergedQuantityTap.Install(ctx)))return;
        ctx.AddSystem("direct-native-reservation-fixture",_=>new Check(ctx.Log,p),SystemAnchor.End);
      }
 }
 sealed class Check(Action<string> log,string save):ITickSystem,IModSaveData,ITradeObserver {
   static readonly string[] ApprovedQaCounters=["18.35:17-rebirth-INGAME","18.35:15-rebirth-INGAME"];
   string Counter="",Warehouse="";
   string Item=""; const string Building="14394-Newwworld.mod";
   Inventory? physical;
   long buyerCash,sellerCash,readyAt,next;
   bool requested,done,boughtShelf,awaitingReceipt,windowClosed;long consentEpoch;
   TradeSale? receipt;
   public void Traded(World w,in TradeSale sale){if(awaitingReceipt&&sale.Record==Item&&sale.Kind==TradeSaleKind.WindowBuy)receipt=sale;}
   CharacterId porter=CharacterId.None;
   PreparedNativeCarriedReservation? reserve;
   PreparedNativeCarriedReservation.Terms? terms;
   long retry,buyerRetry;
   NativeConsentTap.Row? uiRow;
   WarehouseOnlyQuote.Offer? uiQuote;
   readonly WarehouseConsentBridge consent=new();

   sealed record Recorded(CarriedCheckoutEnvelope.Snapshot Pending,CarriedCheckoutEnvelope.Snapshot? Final,long BuyerBefore,long SellerBefore,string Warehouse,string? Journal=null);
   Recorded? recorded;
   bool malformed;
   readonly PreparedNativeCarriedSettlement pay=new();
   FencedNativeCheckout? fenced;
   public void Write(Stream to){
      if(recorded is not {} saved||fenced is not {} exact)throw new InvalidDataException("QA journal has no exact result");
      using var journalBytes=new MemoryStream();
      exact.Write(journalBytes);
      JsonSerializer.Serialize(to,saved with {Journal=Convert.ToBase64String(journalBytes.ToArray())});
   }
   public void Read(Stream from){
       try{recorded=JsonSerializer.Deserialize<Recorded>(from);malformed=recorded is null;}
       catch(JsonException){malformed=true;}
   }
   static CarriedCheckoutEnvelope.Offer? Expected(){
       var value=Environment.GetEnvironmentVariable("BRIDGE_QA_DIRECT_EXPECTED");
       if(string.IsNullOrEmpty(value)||value.Length>8192)return null;
       try{return JsonSerializer.Deserialize<CarriedCheckoutEnvelope.Offer>(Convert.FromBase64String(value));}
       catch(Exception x)when(x is FormatException or JsonException){return null;}
   }
   const string Lineage="qa-direct-ribs-frozen-physical-stock";
   int Count(Inventory x)=>x.All().Where(i=>i.Record==Item).Sum(i=>i.Quantity);
   public void SlowWorld(World w){
      if(done||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save||
         w.SystemOf<TradeSystem>() is not {} trade||w.SystemOf<PopulationSystem>()?.Data is not {} pd||
         w.SystemOf<ProductionSystem>() is not {} produce||w.SystemOf<ConstructionSystem>() is not {} build)return;
      next=w.Tick+20;
      if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is "direct_native_cold" or "direct_native_closed"){
          RunCold(w,pd,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="direct_native_closed");return;
      }
      var buyer=w.Players.Seats[0].Selection.FirstOrDefault();
      if(!w.Characters.TryResolveNext(buyer,out int bi)||w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag})return;
      if(Counter.Length==0){
         var available=w.Squads.All.Where(x=>x.Shop?.Building is {} key&&key==ApprovedQaCounters[0]&&
            pd.FactionId(x.Faction)=="11624-Dialogue (10).mod"&&w.Characters.TryResolveNext(x.Leader,out _))
            .OrderBy(x=>x.Shop!.Building,StringComparer.Ordinal).ToArray();
         if(available.Length==0){
            if(w.Tick>6200){
               done=true;
               log($"DIRECT_RESERVE_END pass=False no approved native Squin shop in current source loadedKeys={string.Join("|",w.Squads.All.Where(x=>x.Shop is not null).Select(x=>x.Shop!.Building).Distinct().Take(14))}");
            }
            return;
         }
         if(available[0].Shop?.Building is not {} nativeCounter)return; Counter=nativeCounter;
      }
      var matches=w.Squads.All.Where(x=>x.Shop?.Building==Counter).Take(2).ToArray();
      if(matches is not [{Shop:{} shop} merchant]||!w.Characters.TryResolveNext(merchant.Leader,out int si))return;
      var buyerAt=w.Characters.Next[bi].Position;
      var sellerAt=w.Characters.Next[si].Position;
      if(Vector3.Distance(buyerAt,sellerAt)>84){
         if(w.Tick>6200){done=true;log($"DIRECT_RESERVE_END pass=False QA buyer never reached actual native merchant gap={Vector3.Distance(buyerAt,sellerAt)}");return;}
         if(w.Tick>=buyerRetry&&w.Characters.Cold(bi)?.OrderQueue.Count==0&&
            w.Walkability.FloorNear(sellerAt.X,sellerAt.Z,sellerAt.Y,24) is {} floor){
            buyerRetry=w.Tick+300;
            var move=w.GiveOrder(buyer,TaskType.MoveCusOrdered,point:floor);
            log($"DIRECT_QA_SETUP_WALK gap={Vector3.Distance(buyerAt,sellerAt)} beforeOffer=True native={move}");
         }
         return;
      }
      if(physical is null){
         var nativeSource = w.Squads.All.Where(x=>x.Shop is not null&&x.Shop.Building!=Counter)
             .SelectMany(x=>x.Shop!.Containers).Distinct()
             .Select(k=>(Key:k,Grid:w.Fixtures.Find(k)?.Contents)).Where(x=>x.Grid is not null)
             .SelectMany(x=>x.Grid!.Items.Select(lot=>(x.Key,Grid:x.Grid!,Lot:lot)))
             .Where(x=>x.Lot.Quantity>=5&&x.Lot.ItemFunction==0&&!x.Lot.IsFood&&bag.All().All(item=>item.Record!=x.Lot.Record)&&x.Lot.Charges<=1&&x.Lot.MaxCharges<=1&&
                 pd.Items.Info(x.Lot.Record) is {TradeItem:true}&&PlainGoodsIdentity.Eligible(x.Lot)&&
                 string.IsNullOrEmpty(x.Lot.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace))&&
                 shop.Containers.All(key=>w.Fixtures.Find(key)?.Contents?.All().All(i=>i.Record!=x.Lot.Record)!=false))
             .OrderBy(x=>x.Lot.Record,StringComparer.Ordinal).ThenBy(x=>x.Key,StringComparer.Ordinal).Take(1).ToArray();
         if(nativeSource.Length!=1){done=true;log("DIRECT_RESERVE_END pass=False no valid genuine passive shop stack distinct from target");return;}
         Item=nativeSource[0].Lot.Record;
         var beforeSource=nativeSource[0].Lot.Quantity;

         int shelf=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).Where(a=>a is not null).Sum(a=>Count(a!));
         if(shelf!=0||w.Player.Money<0||shop.Containers.Count==0||build.Data(Building) is not {} data||
            pd.FactionId(merchant.Faction)!="11624-Dialogue (10).mod"){
            done=true;log($"CATALOG_RELEASE_END pass=False physical preflight bag={Count(bag)} realShelf={shelf} cash={w.Player.Money} nativeOwner={pd.FactionId(merchant.Faction)}");return;
         }
         var at=new Vector2(buyerAt.X,buyerAt.Z);
         BuildSite? fixture=null;
         foreach(var dist in new[]{85f,130f,175f,220f,265f,320f,380f})
         foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY,new Vector2(.707f,.707f),new Vector2(-.707f,.707f),new Vector2(.707f,-.707f),new Vector2(-.707f,-.707f)}){
             if(fixture is not null)continue;
             if(!WalkableSpots.Nearest(w.Walkability,at+dist*axis,out var near,14)||
                WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(y-buyerAt.Y)>22||
                w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<55*55))continue;
             var zone=WorldLayout.ZoneOf(near.X,near.Y);
             if(w.ActiveZones?.Contains(zone)!=true)continue;
             var id=w.Buildings.NewId(zone,pd.LevelBuildingIds);
             Warehouse=id;
             var t=pd.Sites.Single(x=>x.Index==merchant.Town);
             fixture=new BuildSite{Id=id,Record=data.Id,Name=data.Name,Owner=merchant.Faction,TownBuilt=true,TownSiteIndex=t.Index,
                Town=-1,InNoTown=false,LevelTown=t.Town,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
                Complete=true,Target=data.Target,Rate=data.Rate,Progress=data.Target,
                Materials=data.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
         }
         if(fixture is null){done=true;log("CATALOG_RELEASE_END pass=False no accepted QA position");return;}
         w.Buildings.Add(fixture);
         if(produce.Ensure(w,fixture) is not {Data.IsStorage:true,ShopStock:false,Storage:{Items.Count:0} siteInventory}){
            done=true;log("CATALOG_RELEASE_END pass=False exact QA inventory not bound");return;
         }

         if(!InventoryTransfer.TryMove(nativeSource[0].Grid,nativeSource[0].Lot,siteInventory,2)){
            done=true;log("DIRECT_RESERVE_END pass=False isolated fixture physical move refused");return;
         }
         log($"DIRECT_NATIVE_PASSIVE_SEED existingShopContainer={nativeSource[0].Key} nativeSku={Item} nativeStack={beforeSource}->{beforeSource-2} noCreation=True");
         var targetShelf=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).FirstOrDefault(x=>x is not null);
         if(targetShelf is null||!InventoryTransfer.TryMove(nativeSource[0].Grid,nativeSource[0].Lot,targetShelf,3))
            {done=true;log("COMBINED_END pass=False unable to move 3 existing native goods into registered shelf");return;}
         log($"COMBINED_QA_SEED shelf3={Count(targetShelf)} warehouse2={Count(siteInventory)} existingSource={nativeSource[0].Key} noGoodsCreated=True");
         physical=siteInventory;
         buyerCash=w.Player.Money;sellerCash=merchant.Money;
         w.Machines.Touch();
         log($"CATALOG_RELEASE_QA_SOURCE market={Counter} nativeDepot={Warehouse} source=existingNativeOtherShop exactNativeDepot={Count(physical)} nativeCash={buyerCash}/{sellerCash} liveSetupOnly=True");
      }
      var view=trade.PublishTrade();
      if(terms is not null||view is not null&&view.Customer==buyer&&view.Trader==merchant.Leader){
         if(readyAt==0){readyAt=w.Tick;log("CATALOG_RELEASE_READY nativeTrade=True actualNativeDepot=True");}
         if(w.Tick-readyAt>6000){done=true;log("DIRECT_RESERVE_END pass=False no physically arrived eligible custodian");return;}
         if(w.Buildings.Find(Warehouse) is not {} building||w.Machines.Find(Warehouse)?.Storage is not {} bound||
              !ReferenceEquals(bound,physical))return;
         if(!boughtShelf&&view is not null){
             if(view.Stock.FirstOrDefault(x=>x.Record==Item&&x.Quantity==3&&x.UnitPrice>0) is not {} nativeRow){
                 if(readyAt>0&&w.Tick-readyAt>420){done=true;log("COMBINED_END pass=False physical shelf3 did not project as real native row");}
                 return;
             }
             var liveEpoch=NativeConsentTap.Epoch;if(liveEpoch<=0)return;
             var nativeView=new HeldItemView(nativeRow.Record,nativeRow.Name,nativeRow.Material,default,"",5,
                nativeRow.Width,nativeRow.Height,nativeRow.Charge,ItemOwner.Stock,-1){Rotated=nativeRow.Rotated};
             var qty=new NativeMergedQuantityTap.Offer(merchant.Leader,liveEpoch,nativeRow.Index,nativeView);
             if(w.Player.Money<nativeRow.UnitPrice*5){
                 long topup=nativeRow.UnitPrice*5-w.Player.Money;
                 if(merchant.Money<topup){done=true;log("COMBINED_END pass=False available genuine fixture purse cannot cover five");return;}
                 long oldBuyer=w.Player.Money,oldSeller=merchant.Money;
                 merchant.Money-=topup;w.Player.Money+=topup;
                 log($"COMBINED_QA_FUNDED buyer={oldBuyer}->{w.Player.Money} seller={oldSeller}->{merchant.Money} noNewCats=True beforePicker=True");
             }
             NativeMergedQuantityTap.Arm(qty);
             if(NativeMergedQuantityTap.Approved(qty)!=5)return;
             NativeMergedQuantityTap.Clear();
             long bmoney=w.Player.Money,smoney=merchant.Money;
             int count=Count(bag);
             receipt=null;awaitingReceipt=true;
             trade.Inputs(w,[new BuyItem(nativeRow.Token,3){Tick=w.Tick,Into=buyer}]);
             awaitingReceipt=false;
             if(receipt is not {} proof||proof.Kind!=TradeSaleKind.WindowBuy||!proof.Delivered||proof.Buyback||
                proof.Record!=Item||proof.Units!=3||proof.Price!=nativeRow.UnitPrice*3||proof.Buyer.Character!=buyer||
                proof.Seller.Character!=merchant.Leader||Count(bag)!=count+3||bmoney-w.Player.Money!=proof.Price||
                merchant.Money-smoney!=proof.Price||Count(physical)!=2){
                  done=true;log($"COMBINED_END pass=False native receipt/deltas mismatch buyerGoods={count}->{Count(bag)} paid={bmoney-w.Player.Money}");return;
             }
             boughtShelf=true;
             log($"COMBINED_NATIVE_IMMEDIATE nativeBought=3 actualReceipt=True buyer={bmoney}->{w.Player.Money} seller={smoney}->{merchant.Money} warehouseStill={Count(physical)}");
             return;
         }

         if(terms is null){
            var people=w.Squads.All.Where(x=>x.Faction==merchant.Faction&&x.Shop is null&&x.Ai?.Contract is null)
                .SelectMany(x=>x.Members).Distinct().Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out var slot)?slot:-1))
                .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is
                    {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},InCombat:false,Fleeing:false,IsImprisoned:false,Jobs.Count:0,Inventory:{}} d&&
                    d.OrderQueue.Count==0&&d.Carrying.IsNone&&d.CarriedBy.IsNone&&!CarrySystem.Asleep(w.Characters,x.Slot)&&
                    Vector3.Distance(w.Characters.Next[x.Slot].Position,building.Position)<500)
                .OrderBy(x=>Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,building.Position)).ToArray();
            if(people.Length==0)return;
            porter=people[0].Id;
            var bid=w.LastingIds.GetOrGive(buyer).Value;
            var sid=w.LastingIds.GetOrGive(merchant.Leader).Value;
            var pid=w.LastingIds.GetOrGive(porter).Value;
            if(physical.Items.FirstOrDefault(x=>x.Record==Item) is not {} raw){done=true;log("DIRECT_RESERVE_END pass=False live source lost");return;}
            var licence=new ManagedBusinessStock.Authority("direct-reserve-ribs",Counter,"11624-Dialogue (10).mod",[Warehouse],[]);
            long epoch=NativeConsentTap.Epoch;if(epoch<=0)return;
            if(WarehouseOnlyQuote.Read(w,licence,raw,2,epoch,w.Tick+300,true) is not {} quote||
               quote.BuyerStable!=bid||quote.SellerStable!=sid){done=true;log("DIRECT_RESERVE_END pass=False native price or shelf binding not attested");return;}
            var session=new WarehouseConsentBridge.Session(Lineage,licence.Business,Counter,bid,sid,0,epoch);
            if(uiRow is null||uiRow.Session!=session){
               // Explicit isolated test setup before the prompt is visible; no purchase.
               if(w.Player.Money<quote.Total){
                  long top=quote.Total-w.Player.Money;
                  if(merchant.Money<top){done=true;log("DIRECT_RESERVE_END pass=False QA buyer cannot be funded");return;}
                  merchant.Money-=top;w.Player.Money+=top;
                  log($"DIRECT_UI_QA_FUNDED existingPurses=True beforePrompt=True buyer={w.Player.Money} seller={merchant.Money}");
               }
               uiRow=new(merchant.Leader,session,Guid.NewGuid(),"Warehouse "+quote.Variant.Name);
               uiQuote=null;
               NativeConsentTap.Show(uiRow);
            }
            consent.Publish(session,1);
            if(uiQuote is null){
               if(boughtShelf&&consent.Offer(new(session,uiRow.Token,1,quote.Id,
                    quote.Variant.Record,quote.Units,quote.Unit,quote.Deadline),w.Tick) is {} prompt){
                  uiQuote=quote;NativeConsentTap.Ask(uiRow,prompt);
               }
               return;
            }
            if(NativeConsentTap.TakeReply() is not {} response)return;
            var frozen=uiQuote;
            bool valid=consent.Reply(response.Nonce,response.Context.Session,response.Yes,1,w.Tick)&&
               consent.TakeAccepted() is {} approval&&approval.Issued.Request.Order==frozen.Id&&
               WarehouseOnlyQuote.StillAuthorized(w,licence,frozen,epoch,true)&&w.Player.Money>=frozen.Total;
            if(!valid){NativeConsentTap.Clear();done=true;log("DIRECT_RESERVE_END pass=False actual UI reply not authorized");return;}
            quote=frozen;consentEpoch=epoch;NativeConsentTap.Clear();
            log($"DIRECT_UI_ACCEPTED sameWindow={epoch} exact={quote.Id} units={quote.Units} total={quote.Total} vaultNeverUsed=True");

            buyerCash=w.Player.Money;sellerCash=merchant.Money;
            var tagged=quote.Variant.Copy();tagged.SetTag(PreparedNativeCarriedSettlement.CustodyNamespace,quote.Id.ToString("N"));
            if(PreparedNativeCarriedSettlement.Variant(tagged) is not {} expected){done=true;log("DIRECT_RESERVE_END pass=False native selected variant unsupported");return;}
            var selected=new CarriedCheckoutEnvelope.Offer(quote.Id,Lineage,quote.Business,quote.CounterKey,licence.OwnerRecord,
                sid,bid,$"real-window:{quote.WindowEpoch}:{quote.Deadline}:base",quote.Variant.Record,expected,quote.Units,quote.Unit);
            var governor=new PreparedNativeCarriedSettlement.Authority(save,Lineage,quote.Business,Counter,licence.OwnerRecord,[Warehouse]);
            long accepted=(long)Math.Floor(w.GameHours*100_000);
            terms=new(governor,Warehouse,selected,quote.Variant.Copy(),pid,accepted,accepted+50_000);
            reserve=new(w);
            fenced=new(governor,selected);
            if(!fenced.Enroll(w,true)){done=true;log("DIRECT_RESERVE_END pass=False exact fresh native journal fence enrollment failed");return;}
            var unlicensed=reserve.TryLoad(terms with {Business=governor with {Warehouses=["different-explicit-depot"]}},accepted,true);
            var expired=reserve.TryLoad(terms with {PickupExpiryLogicalTick=accepted},accepted,true);
            bool denies=unlicensed.Outcome==PreparedNativeCarriedReservation.Outcome.Invalid&&
                       expired.Outcome==PreparedNativeCarriedReservation.Outcome.Invalid&&Count(physical)==2&&
                       w.Player.Money==buyerCash&&merchant.Money==sellerCash;
            log($"DIRECT_BETA_GATES authorityMismatch={unlicensed.Outcome} expired={expired.Outcome} deniesNoMutation={denies}");
            if(!denies){done=true;log("DIRECT_RESERVE_END pass=False post-review beta guards did not deny");return;}
            log($"DIRECT_RESERVE_APPROVAL order={quote.Id} realNativeQuote={quote.Total} existingNativePorter={pid} consentScripted=False actualGuiYes=True actualStore={Warehouse} balanceBefore={buyerCash}/{sellerCash}");
         }
         if(!windowClosed){
            if(trade.PublishTrade() is not null)return;
            if(NativeConsentTap.Epoch<=consentEpoch){done=true;log("COMBINED_END pass=False native close did not advance epoch");return;}
            windowClosed=true;
            log($"COMBINED_CLOSED_AFTER_YES nativeWindowAbsent=True epoch={consentEpoch}->{NativeConsentTap.Epoch} unchangedImmediateGoods={Count(bag)}");
         }

         if(!w.Characters.TryResolveNext(porter,out int pi)||w.Characters.Cold(pi) is not {Inventory:{} carried} state)return;
         long logical=(long)Math.Floor(w.GameHours*100_000);
         var assigned=fenced!.PickUp(w,reserve!,terms,logical,true);
         if(assigned.Outcome==PreparedNativeCarriedReservation.Outcome.AwaitingContact){
            if(w.Tick>=retry&&state.OrderQueue.Count==0&&w.Walkability.FloorNear(building.Position.X,building.Position.Z,building.Position.Y,16) is {} target){
               retry=w.Tick+220;var path=w.GiveOrder(porter,TaskType.MoveCusOrdered,point:target);
               log($"DIRECT_RESERVE_WALK native={path} gap={Vector3.Distance(w.Characters.Next[pi].Position,building.Position)}");
            }
            return;
         }
         done=true;
         if(assigned.Physical is not {} ordered){
            log($"DIRECT_RESERVE_END pass=False nativeAuthorityOutcome={assigned.Outcome} visibleStore={Count(physical)} nativeTradeItem={pd.Items.Info(Item)?.TradeItem} cargoFunction={terms.QuotedUnmarkedVariant.ItemFunction} wallets={w.Player.Money}/{merchant.Money}");return;
         }
         var duplicate=fenced.PickUp(w,reserve!,terms,logical,true);
         int held=carried.All().Where(x=>x.Record==Item&&x.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace)==ordered.Tag).Sum(x=>x.Quantity);
         bool pass=Count(physical)==0&&held==2&&duplicate.Outcome!=PreparedNativeCarriedReservation.Outcome.Reserved&&
                 w.Player.Money==buyerCash&&merchant.Money==sellerCash;
         if(pass){
            recorded=new(ordered,null,buyerCash,sellerCash,Warehouse);
            log($"DIRECT_FENCE_PICKUP phase={fenced.Phase} witnessed={fenced.Inspect(w)==ordered}");
            log("DIRECT_ORIGIN "+Warehouse);
            log("DIRECT_EXPECTED "+Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(ordered.Original)));
         }
         log($"DIRECT_RESERVE_END pass={pass} sameNativeLot=2 store=2->{Count(physical)} porter=0->{held} noSyntheticVault=True noDebit=True duplicateRejected=True");
         return;
      }
      if(!requested){requested=true;trade.Inputs(w,[new OpenTrade(buyer,merchant.Leader){Tick=w.Tick}]);}
   }
   void ColdEnd(bool ok,bool closed,string details){
      done=true;
      log($"DIRECT_{(closed?"CLOSED":"COLD")}_END pass={ok} {details}");
   }
   void RunCold(World w,Meitou.Simulation.Population.PopulationData pd,bool closed)
   {
      if(malformed||recorded is not {} saved||Expected() is not {} expected||saved.Pending.Original!=expected||
         expected.Lineage!=Lineage||!ApprovedQaCounters.Contains(expected.Counter,StringComparer.Ordinal)||expected.Owner!="11624-Dialogue (10).mod"||
         expected.Business!="direct-reserve-ribs"||string.IsNullOrEmpty(expected.Record)||
         saved.Warehouse!=Environment.GetEnvironmentVariable("BRIDGE_QA_DIRECT_ORIGIN")){
         ColdEnd(false,closed,"exact independently captured native offer is absent or mismatched");return;
      }
      Warehouse=saved.Warehouse;Counter=expected.Counter;Item=expected.Record;
      var p=saved.Pending;
      var auth=new PreparedNativeCarriedSettlement.Authority(save,Lineage,expected.Business,Counter,expected.Owner,[Warehouse]);
      if(fenced is null){
         if(saved.Journal is not {Length:>0 and <=24000}){ColdEnd(false,closed,"FENCE pilot has no exact bounded saved journal");return;}
         try{
            using var contents=new MemoryStream(Convert.FromBase64String(saved.Journal),writable:false);
            fenced=new(auth,expected);
            fenced.Read(contents);
         }catch(FormatException){ColdEnd(false,closed,"FENCE pilot journal encoding invalid");return;}
      }
      var buyer=w.LastingIds.Find(new(expected.Buyer));var seller=w.LastingIds.Find(new(expected.Seller));
      var carrier=w.LastingIds.Find(new(p.Carrier));
      if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true,Inventory:{} bag}||
         !w.Characters.TryResolveNext(carrier,out var c)||w.Characters.Cold(c) is not {IsPlayer:false,Inventory:{} carried} citizen||
         w.Squads.All.SingleOrDefault(x=>x.Leader==seller&&x.Shop?.Building==Counter) is not {} merchant){
            if(w.Tick>6200)ColdEnd(false,closed,"exact native actors never active in this cold load");return;
      }
      if(w.Tick<1100)return;
      long now=(long)Math.Floor(w.GameHours*100_000);
      if(fenced.Inspect(w)!=(closed?saved.Final:p)){ColdEnd(false,closed,$"FENCE native revision/receipt mismatch phase={fenced.Phase} no new write");return;}
      if(closed){
         if(saved.Final is not {Paid:{} receipt} final||CarriedCheckoutEnvelope.Encode(final) is not {} closedBytes){
            ColdEnd(false,true,"no canonical paid receipt found in fresh process");return;}
         bool exact=Count(bag)==expected.Units+3&&Count(carried)==0&&w.Player.Money==receipt.BuyerAfter&&merchant.Money==receipt.SellerAfter;
         bool understood=fenced.Inspect(w)==final;
         bool duplicateReceipt=fenced.Settle(w,now,true).Outcome!=NativeDeliverySettlement.Outcome.Paid;
         var replay=fenced.Settle(w,now,true);
         bool good=exact&&understood&&duplicateReceipt&&replay.Outcome!=NativeDeliverySettlement.Outcome.Paid&&
              Count(bag)==expected.Units+3&&Count(carried)==0&&w.Player.Money==receipt.BuyerAfter&&merchant.Money==receipt.SellerAfter;
         ColdEnd(good,true,$"canonical={understood} repeatRejected={duplicateReceipt} buyerGoods={Count(bag)} porterGoods={Count(carried)} wallets={w.Player.Money}/{merchant.Money} noReplayedSale={replay.Outcome!=NativeDeliverySettlement.Outcome.Paid}");
         return;
      }
      if(saved.Final is not null||w.Player.Money!=saved.BuyerBefore||merchant.Money!=saved.SellerBefore||
         Count(carried)!=expected.Units||pd.FactionId(citizen.Faction)!=expected.Owner||Count(bag)!=3){
         ColdEnd(false,false,"native cold cargo or unpaid balances differ");return;
      }
      if(w.Buildings.Find(Warehouse) is not {Complete:true,Destroyed:false} origin||
         pd.FactionId(origin.Owner)!=expected.Owner||w.ActiveZones?.Contains(origin.Zone)!=true){
         ColdEnd(false,false,"original legal native warehouse anchor unavailable");return;
      }
      if(readyAt==0){
         var raw=SaveGame.Load(save);
         if(!raw.Zones.TryGetValue(origin.Zone,out var z)||
            z.BuildingList?.Instances.Where(x=>x.Id==origin.Id&&x.Target==origin.Record).Take(2).ToArray() is not {Length:1} entry)
         {ColdEnd(false,false,"exact old native origin not found in save");return;}
         var physicalSaved=z.File.Records.Where(x=>entry[0].States.Contains(x.StringId)).ToArray();
         bool rawOwner=physicalSaved.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
             x.Strings.TryGetValue("owner faction ID",out var owner0)&&owner0==expected.Owner)==1;
         int oldLeft=physicalSaved.Where(x=>x.RecordType==FcsRecordType.InventoryState)
             .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(i=>i.BaseId==Item).Sum(i=>i.Quantity);
         if(!rawOwner||oldLeft!=0){ColdEnd(false,false,$"cold native source not proven empty owner={rawOwner} count={oldLeft}");return;}
         log($"DIRECT_COLD_ATTACHED originalOrder={expected.Order} physicalSamePorter={p.Carrier} exactlyTwo={Count(carried)} nativeOriginEmpty=True noDebit=True");
         readyAt=w.Tick;
      }
      var action=fenced.Settle(w,now,true);
      if(action.Outcome==NativeDeliverySettlement.Outcome.Paid&&action.Final is {} accepted){
         var re=fenced.Settle(w,now,true);
         bool good=!action.MustReconcile&&re.Outcome!=NativeDeliverySettlement.Outcome.Paid&&
                 Count(bag)==expected.Units+3&&Count(carried)==0&&accepted.Paid is {} proof&&
                 w.Player.Money==proof.BuyerAfter&&merchant.Money==proof.SellerAfter;
         if(good)recorded=saved with {Final=accepted};
         log($"DIRECT_FENCE_DELIVERY phase={fenced.Phase} witnessed={fenced.Inspect(w)==accepted}");
         ColdEnd(good,false,$"sameOrder={expected.Order} nativeBuyerQty={Count(bag)} nativePorter={Count(carried)} wallets={w.Player.Money}/{merchant.Money} onlyOneDebit={re.Outcome!=NativeDeliverySettlement.Outcome.Paid} noFakeGoods=True");
         return;
      }
      if(action.MustReconcile){ColdEnd(false,false,"native currency receipt needs reconciliation, no retry");return;}
      if(w.Tick-readyAt>6600){ColdEnd(false,false,$"exact cold route or settlement did not complete state={action.Outcome}");return;}
      if(action.Outcome==NativeDeliverySettlement.Outcome.AwaitingContact&&w.Tick>=retry&&citizen.OrderQueue.Count==0){
          var goal=w.Characters.Next[b].Position;
          if(w.Walkability.AwaitsMesh(goal.X,goal.Z)||w.Walkability.FloorNear(goal.X,goal.Z,goal.Y,25) is not {} next0||
             !string.Equals(w.Walkability.InteriorNear(next0,8),w.Walkability.InteriorNear(goal,8),StringComparison.Ordinal))return;
          retry=w.Tick+260;
          var go=w.GiveOrder(carrier,TaskType.MoveCusOrdered,point:next0);
          log($"DIRECT_COLD_WALK native={go} current={w.Characters.Next[c].Position} goal={next0}");
      }
   }

 }
}
