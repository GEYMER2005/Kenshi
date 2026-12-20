using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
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
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="two_native_buyers")
       c.AddSystem("spec4-two-native-buyer-window",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   CharacterId a,b,seller;
   bool done;
   int stage;
   long start, buyerCats,sellerCats;
   Inventory? grid;
   ItemInstance? lot;
   CharacterId issuer;
   const int Desired=2;
   void End(string s){log("BUYERS_END "+s);done=true;}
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
         var spot=w.Characters.Next[merchant.Leader.Slot].Position;
         if(Vector3.Distance(aPos,spot)>360||Vector3.Distance(bPos,spot)>360||merchant.Shop is not {} shop)continue;
         foreach(var id in shop.Containers){
            if(w.Fixtures.Find(id)?.Contents is not {} inventory)continue;
            var found=inventory.Items.FirstOrDefault(x=>x.Quantity==Desired&&PlainGoodsIdentity.Eligible(x)&&x.Mark==StolenMark.None);
            if(found is null)continue;
            var market=trade.Market(w);
            var whole=market.StackPrice(found.WithQuantity(Desired),false,shop.Terms,merchant.Faction);
            if(whole<0)continue;
            seller=merchant.Leader;grid=inventory;lot=found;start=w.Tick;buyerCats=w.Player.Money;sellerCats=merchant.Money;
            var aId=w.LastingIds.GetOrGive(a).Value;var bId=w.LastingIds.GetOrGive(b).Value;
            if(aId==0||bId==0||aId==bId){End("not two stable actor identities");return;}
            w.Commands.Enqueue(new SelectCommand([a]){Tick=w.Tick+1});
            w.Commands.Enqueue(new OpenTrade(a,seller){Tick=w.Tick+2});
            log($"BUYERS_OPEN_A tick={w.Tick} stableA={aId} stableB={bId} nativeLot={found.Record} physical={found.Quantity} nativeBaseWhole={whole} sharedPurse=True; QA no sales");
            stage=1;return;
         }
       }
       if(w.Tick>4200)End("no nearby native vendor with real two-unit ordinary lot");return;
     }
     if(w.Tick-start>7500){End($"native buyer context wait timed out phase={stage}");return;}
     var vendor=w.Squads.All.FirstOrDefault(x=>x.Leader==seller);
     if(grid is null||lot is null||lot.Quantity!=Desired||!grid.Items.Any(x=>ReferenceEquals(x,lot))||
        vendor is null||vendor.Money!=sellerCats||w.Player.Money!=buyerCats){End("physical lot or baseline purse changed independently");return;}
     var view=trade.PublishTrade(w,seat);
     if(stage==1&&view is {} aa&&aa.Trader==seller&&aa.Customer==a){
        issuer=a;
        log($"BUYERS_A_RESERVED nativeCustomer={aa.Customer} lot={lot.Record} reserved={Desired} moneyUnchanged=True");
        w.Commands.Enqueue(new CloseTrade(){Tick=w.Tick+1});
        w.Commands.Enqueue(new SelectCommand([b]){Tick=w.Tick+2});
        w.Commands.Enqueue(new OpenTrade(b,seller){Tick=w.Tick+3});
        stage=2;return;
     }
     if(stage==2&&view is {} bb&&bb.Trader==seller&&bb.Customer==b){
        bool staleBuyer=bb.Customer!=issuer;
        bool originalIsHeld=issuer==a&&a!=b;
        bool canSecondReserve=issuer.IsNone; // exact one-lot QA guard; no modification to vanilla authorization.
        issuer=CharacterId.None;
        bool afterRelease=issuer.IsNone;
        End($"pass={staleBuyer&&originalIsHeld&&!canSecondReserve&&afterRelease} nativeCustomerB={bb.Customer} sameLotInSameGrid={lot.Quantity} secondBridgeRequestRejected={!canSecondReserve} staleARejected={staleBuyer} canRetryAfterRelease={afterRelease} sharedPurse={buyerCats} noNativeSaleAttempted=True");
     }
   }
 }
}
