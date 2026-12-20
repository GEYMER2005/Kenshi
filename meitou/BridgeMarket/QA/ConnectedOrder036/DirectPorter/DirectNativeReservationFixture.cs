using System;
using System.IO;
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
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="direct_native_reservation")
      ctx.AddSystem("direct-native-reservation-fixture",_=>new Check(ctx.Log,p),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save):ITickSystem {
   const string Counter="18.35:17-rebirth-INGAME", Warehouse="5-zone18.35-INGAME";
   const string Item="1015-gamedata.base", Building="14394-Newwworld.mod";
   Inventory? physical;
   long buyerCash,sellerCash,readyAt,next;
   bool requested,done;
   CharacterId porter=CharacterId.None;
   PreparedNativeCarriedReservation? reserve;
   PreparedNativeCarriedReservation.Terms? terms;
   long retry;
   const string Lineage="qa-direct-ribs-frozen-physical-stock";
   int Count(Inventory x)=>x.All().Where(i=>i.Record==Item).Sum(i=>i.Quantity);
   public void SlowWorld(World w){
      if(done||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save||
         w.SystemOf<TradeSystem>() is not {} trade||w.SystemOf<PopulationSystem>()?.Data is not {} pd||
         w.SystemOf<ProductionSystem>() is not {} produce||w.SystemOf<ConstructionSystem>() is not {} build)return;
      next=w.Tick+20;
      var matches=w.Squads.All.Where(x=>x.Shop?.Building==Counter).Take(2).ToArray();
      var buyer=w.Players.Seats[0].Selection.FirstOrDefault();
      if(matches is not [{Shop:{} shop} merchant]||!w.Characters.TryResolveNext(buyer,out int bi)||
         !w.Characters.TryResolveNext(merchant.Leader,out int si)||w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag})return;
      var buyerAt=w.Characters.Next[bi].Position;
      var sellerAt=w.Characters.Next[si].Position;
      if(Vector3.Distance(buyerAt,sellerAt)>84)return;
      if(physical is null){
         int shelf=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).Where(a=>a is not null).Sum(a=>Count(a!));
         if(Count(bag)!=2||shelf!=0||w.Player.Money!=95||shop.Containers.Count==0||build.Data(Building) is not {} data||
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
             if(id!=Warehouse){done=true;log($"CATALOG_RELEASE_END pass=False exact authorized QA key mismatch received={id}");return;}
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
         foreach(var item in bag.Items.Where(x=>x.Record==Item).ToArray())
            if(!InventoryTransfer.TryMove(bag,item,siteInventory,item.Quantity)){done=true;log("CATALOG_RELEASE_END pass=False QA setup did not move physical items");return;}
         physical=siteInventory;
         buyerCash=w.Player.Money;sellerCash=merchant.Money;
         w.Machines.Touch();
         log($"CATALOG_RELEASE_QA_SOURCE market={Counter} nativeDepot={Warehouse} sourceBag=2->{Count(bag)} exactNativeDepot={Count(physical)} nativeCash={buyerCash}/{sellerCash} liveSetupOnly=True");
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
            var governor=new PreparedNativeCarriedSettlement.Authority(save,Lineage,quote.Business,Counter,licence.OwnerRecord);
            terms=new(governor,Warehouse,selected,quote.Variant.Copy(),pid);
            reserve=new(w);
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
            log($"DIRECT_RESERVE_END pass=False nativeAuthorityOutcome={assigned.Outcome} visibleStore={Count(physical)} wallets={w.Player.Money}/{merchant.Money}");return;
         }
         var duplicate=reserve.TryLoad(terms,logical,true);
         int held=carried.All().Where(x=>x.Record==Item&&x.TagOf(PreparedNativeCarriedSettlement.CustodyNamespace)==ordered.Tag).Sum(x=>x.Quantity);
         bool pass=Count(physical)==0&&held==2&&duplicate.Outcome!=PreparedNativeCarriedReservation.Outcome.Reserved&&
                 w.Player.Money==buyerCash&&merchant.Money==sellerCash;
         log($"DIRECT_RESERVE_END pass={pass} sameNativeLot=2 store=2->{Count(physical)} porter=0->{held} noSyntheticVault=True noDebit=True duplicateRejected=True");
         return;
      }
      if(!requested){requested=true;trade.Inputs(w,[new OpenTrade(buyer,merchant.Leader){Tick=w.Tick}]);}
   }
 }
}
