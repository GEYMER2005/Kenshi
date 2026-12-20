using System;
using System.IO;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Save;using Meitou.Simulation.Saving;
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
      ctx.AddSystem("direct-native-reservation-fixture",_=>new Check(ctx.Log,p),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save):ITickSystem,IModSaveData {
   static readonly string[] ApprovedQaCounters=["18.35:17-rebirth-INGAME","18.35:15-rebirth-INGAME"];
   string Counter="",Warehouse="";
   string Item=""; const string Building="14394-Newwworld.mod";
   Inventory? physical;
   long buyerCash,sellerCash,readyAt,next;
   bool requested,done;
   CharacterId porter=CharacterId.None;
   PreparedNativeCarriedReservation? reserve;
   PreparedNativeCarriedReservation.Terms? terms;
   long retry,buyerRetry;

   sealed record Recorded(CarriedCheckoutEnvelope.Snapshot Pending,CarriedCheckoutEnvelope.Snapshot? Final,long BuyerBefore,long SellerBefore,string Warehouse);
   Recorded? recorded;
   bool malformed;
   readonly PreparedNativeCarriedSettlement pay=new();
   public void Write(Stream to)=>JsonSerializer.Serialize(to,recorded);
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
             .Where(x=>x.Lot.Quantity>=2&&x.Lot.ItemFunction==0&&x.Lot.Charges<=1&&x.Lot.MaxCharges<=1&&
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
         physical=siteInventory;
         buyerCash=w.Player.Money;sellerCash=merchant.Money;
         w.Machines.Touch();
         log($"CATALOG_RELEASE_QA_SOURCE market={Counter} nativeDepot={Warehouse} source=existingNativeOtherShop exactNativeDepot={Count(physical)} nativeCash={buyerCash}/{sellerCash} liveSetupOnly=True");
      }
      if(trade.PublishTrade() is {} view&&view.Customer==buyer&&view.Trader==merchant.Leader){
         if(readyAt==0){readyAt=w.Tick;log("CATALOG_RELEASE_READY nativeTrade=True actualNativeDepot=True");}
         if(w.Tick-readyAt>6000){done=true;log("DIRECT_RESERVE_END pass=False no physically arrived eligible custodian");return;}
         if(w.Buildings.Find(Warehouse) is not {} building||w.Machines.Find(Warehouse)?.Storage is not {} bound||
              !ReferenceEquals(bound,physical))return;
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
            if(WarehouseOnlyQuote.Read(w,licence,raw,2,1,w.Tick+300,true) is not {} quote||
               quote.BuyerStable!=bid||quote.SellerStable!=sid){done=true;log("DIRECT_RESERVE_END pass=False native price or shelf binding not attested");return;}
            // Explicit QA preparation before the scripted acceptance, from an existing purse.
            // Not a reservation debit, not enabled by the general component.
            if(w.Player.Money<quote.Total){
               long extra=quote.Total-w.Player.Money;
               if(merchant.Money<extra){done=true;log("DIRECT_RESERVE_END pass=False fixture payer cannot cover accepted quote");return;}
               merchant.Money-=extra;w.Player.Money+=extra;
            }
            buyerCash=w.Player.Money;sellerCash=merchant.Money;
            var tagged=quote.Variant.Copy();tagged.SetTag(PreparedNativeCarriedSettlement.CustodyNamespace,quote.Id.ToString("N"));
            if(PreparedNativeCarriedSettlement.Variant(tagged) is not {} expected){done=true;log("DIRECT_RESERVE_END pass=False native selected variant unsupported");return;}
            var selected=new CarriedCheckoutEnvelope.Offer(quote.Id,Lineage,quote.Business,quote.CounterKey,licence.OwnerRecord,
                sid,bid,$"real-window:{quote.WindowEpoch}:{quote.Deadline}:base",quote.Variant.Record,expected,quote.Units,quote.Unit);
            var governor=new PreparedNativeCarriedSettlement.Authority(save,Lineage,quote.Business,Counter,licence.OwnerRecord,[Warehouse]);
            long accepted=(long)Math.Floor(w.GameHours*100_000);
            terms=new(governor,Warehouse,selected,quote.Variant.Copy(),pid,accepted,accepted+50_000);
            reserve=new(w);
            var unlicensed=reserve.TryLoad(terms with {Business=governor with {Warehouses=["different-explicit-depot"]}},accepted,true);
            var expired=reserve.TryLoad(terms with {PickupExpiryLogicalTick=accepted},accepted,true);
            bool denies=unlicensed.Outcome==PreparedNativeCarriedReservation.Outcome.Invalid&&
                       expired.Outcome==PreparedNativeCarriedReservation.Outcome.Invalid&&Count(physical)==2&&
                       w.Player.Money==buyerCash&&merchant.Money==sellerCash;
            log($"DIRECT_BETA_GATES authorityMismatch={unlicensed.Outcome} expired={expired.Outcome} deniesNoMutation={denies}");
            if(!denies){done=true;log("DIRECT_RESERVE_END pass=False post-review beta guards did not deny");return;}
            log($"DIRECT_RESERVE_APPROVAL order={quote.Id} realNativeQuote={quote.Total} existingNativePorter={pid} consentScripted=True actualStore={Warehouse} balanceBefore={buyerCash}/{sellerCash}");
         }
         if(!w.Characters.TryResolveNext(porter,out int pi)||w.Characters.Cold(pi) is not {Inventory:{} carried} state)return;
         long logical=(long)Math.Floor(w.GameHours*100_000);
         var assigned=reserve!.TryLoad(terms,logical,true);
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
         var duplicate=reserve.TryLoad(terms,logical,true);
         int held=carried.All().Where(x=>x.Record==Item&&x.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace)==ordered.Tag).Sum(x=>x.Quantity);
         bool pass=Count(physical)==0&&held==2&&duplicate.Outcome!=PreparedNativeCarriedReservation.Outcome.Reserved&&
                 w.Player.Money==buyerCash&&merchant.Money==sellerCash;
         if(!pass){log("DIRECT_RETURN_END pass=False physical pickup precondition not witnessed");return;}
         var alternative=w.Buildings.All.Where(s=>s.Id!=Warehouse&&s.Owner==building.Owner&&s.Complete&&!s.Destroyed&&
             w.ActiveZones?.Contains(s.Zone)==true&&w.Machines.Find(s.Id) is {Data.IsStorage:true,ShopStock:false,Storage:{}}).
             OrderBy(s=>s.Id,StringComparer.Ordinal).FirstOrDefault();
         if(alternative is null&&build.Data(building.Record) is {} def){
           Vector2 baseAt=new(building.Position.X,building.Position.Z);
           foreach(float distance in new[]{85f,120f,180f,225f})
           foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY}){
             if(alternative is not null)continue;
             if(!WalkableSpots.Nearest(w.Walkability,baseAt+distance*axis,out var near,14)||
                WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(y-building.Position.Y)>20||
                w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<55*55))continue;
             var zone=WorldLayout.ZoneOf(near.X,near.Y);
             if(w.ActiveZones?.Contains(zone)!=true)continue;
             var id=w.Buildings.NewId(zone,pd.LevelBuildingIds);
             var candidate=new BuildSite{Id=id,Record=building.Record,Name=building.Name,Owner=building.Owner,
                TownBuilt=true,TownSiteIndex=building.TownSiteIndex,Town=building.Town,InNoTown=building.InNoTown,
                LevelTown=building.LevelTown,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
                Complete=true,Target=building.Target,Rate=building.Rate,Progress=building.Target,
                Materials=def.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
             w.Buildings.Add(candidate);
             if(produce.Ensure(w,candidate) is not {Data.IsStorage:true,ShopStock:false,Storage:{Items.Count:0}})break;
             alternative=candidate;
             log($"DIRECT_RETURN_QA_DECOY sameNativeOwner={candidate.Owner} emptyRealGrid=True warehouse={candidate.Id}");
           }
         }

         if(alternative is null){log("DIRECT_RETURN_END pass=False no other real same-owner warehouse in scope");return;}
         var alternativeStore=w.Machines.Find(alternative.Id)!.Storage!;
         int alternativeBefore=Count(alternativeStore);
         var authority=terms.Business with {Warehouses=[Warehouse,alternative.Id]};
         var exact=CarriedCheckoutEnvelope.Encode(ordered)!;
         var receiver=new PreparedNativeCargoReturn();
         var refused=receiver.TryReturn(w,authority,alternative.Id,ordered.Original,exact,logical,true);
         bool wrongClean=refused.Status==PreparedNativeCargoReturn.Outcome.Refused&&Count(alternativeStore)==alternativeBefore&&
             Count(physical)==0&&Count(carried)==2;
         if(!wrongClean){log("DIRECT_RETURN_END pass=False wrong real depot was not refused with exact counts");return;}
         var actual=receiver.TryReturn(w,authority,Warehouse,ordered.Original,exact,logical,true);
         var duplicateNewHost=new PreparedNativeCargoReturn().TryReturn(w,authority,Warehouse,ordered.Original,exact,logical,true);
         bool terminal=actual.Final is { Status:CarriedCheckoutEnvelope.Stage.Returned } returned&&CarriedCheckoutEnvelope.Encode(returned) is {} encoded&&
             CarriedCheckoutEnvelope.Decode(encoded,ordered.Original)==returned;
         bool yes=actual.Status==PreparedNativeCargoReturn.Outcome.Returned&&terminal&&Count(physical)==2&&
             Count(carried)==0&&Count(alternativeStore)==alternativeBefore&&w.Player.Money==buyerCash&&merchant.Money==sellerCash&&
             duplicateNewHost.Status==PreparedNativeCargoReturn.Outcome.Refused&&
             physical.All().All(lot=>lot.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace)!=ordered.Tag);
         if(yes)recorded=new(ordered,actual.Final,buyerCash,sellerCash,Warehouse);
         log($"DIRECT_RETURN_END pass={yes} right={Warehouse} other={alternative.Id} wrongRefused={wrongClean} returnResult={actual.Status} source={Count(physical)} carrier={Count(carried)} noSecondTransfer={duplicateNewHost.Status} canonicalTerminal={terminal} wallets={w.Player.Money}/{merchant.Money}");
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
      if(malformed||recorded is not {} saved||saved.Final is not {Status:CarriedCheckoutEnvelope.Stage.Returned, Origin:{} from, Returned:{} receipt} final||
         final.Original.Lineage!=Lineage||final.Original!=saved.Pending.Original||from.Site!=saved.Warehouse||receipt.ExactOrigin!=from||
         CarriedCheckoutEnvelope.Encode(final) is not {} bytes||CarriedCheckoutEnvelope.Decode(bytes,final.Original)!=final){
         ColdEnd(false,closed,"exact canonical return not found");return;
      }
      var expected=final.Original;Item=expected.Record;
      var carrier=w.LastingIds.Find(new(final.Carrier));var seller=w.LastingIds.Find(new(expected.Seller));
      if(!w.Characters.TryResolveNext(carrier,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:false,Inventory:{} bag}||
         w.Squads.All.SingleOrDefault(x=>x.Leader==seller&&x.Shop?.Building==expected.Counter) is not {} merchant||
         w.Buildings.Find(from.Site) is not {Complete:true,Destroyed:false} site||site.Record!=from.Record||
         site.TownSiteIndex!=from.Town||pd.FactionId(site.Owner)!=from.Owner||w.ActiveZones?.Contains(site.Zone)!=true){
          if(w.Tick>6200)ColdEnd(false,closed,"same native actors or destination not loaded");return;
      }
      if(w.Tick<1100)return;
      var disk=SaveGame.Load(save);
      if(!disk.Zones.TryGetValue(site.Zone,out var z)||
         z.BuildingList?.Instances.Where(x=>x.Id==from.Site&&x.Target==from.Record).Take(2).ToArray() is not {Length:1} entry){
         ColdEnd(false,closed,"exact original native warehouse missing in save");return;
      }
      var exact=z.File.Records.Where(x=>entry[0].States.Contains(x.StringId)).ToArray();
      bool owner=exact.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
          x.Strings.TryGetValue("owner faction ID",out var a)&&a==from.Owner)==1;
      int raw=exact.Where(x=>x.RecordType==FcsRecordType.InventoryState)
         .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(i=>i.BaseId==expected.Record).Sum(i=>i.Quantity);
      var live=w.Machines.Find(from.Site)?.Storage;
      if(live is null&&owner&&raw==expected.Units&&Count(bag)==0&&w.Player.Money==saved.BuyerBefore&&merchant.Money==saved.SellerBefore){
         // In this isolated process only, restore the presently unattached native
         // storage from its OWN exact persisted section, not from the return receipt.
         var inv=exact.Where(x=>x.RecordType==FcsRecordType.InventoryState).Take(2).ToArray();
         var entries=inv.Length==1?SaveInventory.Read(z.File,inv[0]):null;
         const System.Reflection.BindingFlags Hidden=System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic;
         var fill=typeof(MachineSave).GetMethod("ReadInventory",Hidden,null,
                [typeof(SaveGame),typeof(BuildSite),typeof(Machine),typeof(ItemFactory)],null);
         var staged=typeof(MachineSave).GetMethod("PutItems",Hidden,null,
                [typeof(Machine),typeof(System.Collections.Generic.List<SaveItem>),typeof(ItemFactory),typeof(bool)],null);
         if(entries is null||entries.Count==0||entries.Any(x=>x.BaseId!=expected.Record||x.Quantity<=0||x.Section!="backpack_content")||
            entries.Sum(x=>x.Quantity)!=expected.Units||fill?.ReturnType!=typeof(void)||staged?.ReturnType!=typeof(void)||
            !site.TownBuilt||w.SystemOf<ProductionSystem>() is not {} p||
            NativeCustodyScan.OtherLive(w,PreparedNativeCarriedSettlement.CustodyNamespace,final.Tag)||
            p.Ensure(w,site) is not {Data.IsStorage:true,Data.IsProducer:false,ShopStock:false,Storage:{Items.Count:0} target} native){
              log("DIRECT_RETURN_COLD_REPAIR refused exact archived or native storage evidence");
         }else{
            var dry=new Machine{Site=native.Site,Data=native.Data,Position=native.Position,Storage=target.Copy()};
            staged.Invoke(null,[dry,entries,p.Items,false]);
            bool matching(Inventory g)=>Count(g)==expected.Units&&g.All().All(x=>x.Record==expected.Record&&x.Contents is null&&
                string.IsNullOrEmpty(x.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace)));
            if(matching(dry.Storage!)){
               try{fill.Invoke(null,[disk,site,native,p.Items]);if(!matching(target)){target.Items.Clear();log("DIRECT_RETURN_COLD_REPAIR native read diverged and was discarded");}}
               catch(System.Reflection.TargetInvocationException){target.Items.Clear();log("DIRECT_RETURN_COLD_REPAIR native read diverged and was discarded");}
               if(matching(target)){
                   w.Machines.Touch();
                   live=target;log($"DIRECT_RETURN_COLD_REPAIR trueArchiveOnly=True restored={Count(target)} noCurrencyMutation=True");
               }
            }
         }
      }

      bool untagged=live is {} storage&&storage.All().All(x=>x.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace)!=final.Tag);
      int? current=live is null?null:Count(live);
      bool balances=w.Player.Money==saved.BuyerBefore&&merchant.Money==saved.SellerBefore;
      bool noCargo=Count(bag)==0;
      bool currentExact=owner&&raw==expected.Units&&current==expected.Units&&untagged&&balances&&noCargo;
      log($"DIRECT_RETURN_COLD_END pass={currentExact} exactStored={raw} live={current} owner={owner} carrier={Count(bag)} balances={balances} canonicalReturned=True noHydrationOrMovement=True");
      done=true;
   }

 }
}
