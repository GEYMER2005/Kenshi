using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_procurement_handoff")
       c.AddSystem("spec4-native-procurement-handoff",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITradeObserver
 {
   bool done;
   int stage;
   long start,phaseAt,buyerBefore,sellerBefore,bagBefore;
   string? target,sku,counter;
   CharacterId buyer,seller;
   TradeSale? received;
   void Enter(int n,long tick){stage=n;phaseAt=tick;}
   void End(string s){log("PROCURE_CLOSE_END "+s);done=true;}
   static long Count(Inventory g,string product)=>g.All().Where(x=>x.Record==product).Sum(x=>(long)x.Quantity);
   public void Traded(World w,in TradeSale sale)
   {
     if(stage==2&&sale.Kind==TradeSaleKind.WindowBuy&&!sale.Buyback&&sale.Delivered&&
        sale.Buyer.Character==buyer&&sale.Seller.Character==seller&&sale.Record==sku&&sale.Units==1)
        received=sale;
   }
   public void SlowWorld(World w)
   {
     if(done||w.Tick<1200||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<TradeSystem>() is not {} trade||w.SystemOf<PopulationSystem>()?.Data is not {} data){End("native systems absent");return;}
     if(stage==0){
        buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(buyer.IsNone||!w.Characters.TryResolveNext(buyer,out var i)||
           w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{},InCombat:false})return;
        var owning=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Complete&&!s.Destroyed&&w.ActiveZones?.Contains(s.Zone)==true&&
            w.Machines.Find(s.Id) is {Data.IsStorage:true,Storage:{}}).OrderBy(s=>s.Id,StringComparer.Ordinal).ToArray();
        foreach(var site in owning)
        {
           var owner=data.FactionId(site.Owner);
           var q=w.Machines.Find(site.Id)?.Storage;
           if(string.IsNullOrEmpty(owner)||q is null||q.Items.Count!=1||q.Items[0].Quantity!=1||!PlainGoodsIdentity.Eligible(q.Items[0]))continue;
           string wanted=q.Items[0].Record;
           var offers=ProcurementDiscovery.Scan(w,new(site.Id,owner,wanted,1,w.Player.Money));
           foreach(var o in offers.Offers.Where(x=>x.Distance<=950))
           {
              var vendor=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==o.Counter&&x.Faction!=w.Player.Faction&&
                 w.Characters.TryResolveNext(x.Leader,out int c)&&w.Characters.Cold(c) is {IsPlayer:false,Medical:{Dead:false}});
              if(vendor is null)continue;
              target=site.Id;sku=wanted;counter=o.Counter;seller=vendor.Leader;start=w.Tick;
              w.Commands.Enqueue(new OpenTrade(buyer,seller){Tick=w.Tick+1});
              log($"PROCURE_CLOSE_PLAN tick={w.Tick} physicalDestination={target} actualExistingRecord={sku} vendor={counter} nativeBaseHint={o.NativeBaseTotal} amount=1; warehouse short of QA target=2");
              Enter(1,w.Tick);return;
           }
        }
        if(w.Tick>3500)End("no verified compatible supplier for live destination stock");
        return;
     }
     if(w.Tick-start>15000){End($"native route timed out stage={stage}");return;}
     if(sku is null||target is null||w.Buildings.Find(target) is not {Complete:true,Destroyed:false} home||home.Owner!=w.Player.Faction||
        w.Machines.Find(target)?.Storage is not {} store||!w.Characters.TryResolveNext(buyer,out var bi)||
        w.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag}){End("buyer/destination no longer qualified");return;}
     var vendorNow=w.Squads.All.Where(x=>x.Leader==seller&&x.Shop?.Building==counter).Take(2).ToArray();
     if(vendorNow.Length!=1){End("seller no longer uniquely qualified");return;}
     var here=w.Characters.Next[bi].Position;
     if(stage==1){
        if(trade.PublishTrade(w,w.Players.Seats[0]) is not {} view||view.Trader!=seller||view.Customer!=buyer)return;
        var rows=view.Stock.Where(x=>x.Record==sku&&x.Quantity>=1&&x.UnitPrice>0).Take(2).ToArray();
        if(rows.Length!=1||rows[0].UnitPrice>w.Player.Money){End("native quote is not uniquely affordable");return;}
        if(Count(store,sku)!=1){End("destination changed before the purchase");return;}
        buyerBefore=w.Player.Money;sellerBefore=vendorNow[0].Money;bagBefore=Count(bag,sku);
        var row=rows[0];Enter(2,w.Tick);
        trade.Inputs(w,[new BuyItem(row.Token,1){Tick=w.Tick,Into=buyer}]);
        return;
     }
     if(stage==2){
        if(received is not {} sale){if(w.Tick-phaseAt>180)End("native trade emitted no delivered sale receipt");return;}
        if(Count(bag,sku)!=bagBefore+1||Count(store,sku)!=1||sale.Price<=0||buyerBefore-w.Player.Money!=sale.Price||
           vendorNow[0].Money-sellerBefore!=sale.Price){End("native purchase did not conserve units and both wallets");return;}
        log($"PROCURE_CLOSE_PURCHASE tick={w.Tick} item={sku} recipient={bagBefore}->{Count(bag,sku)} paid={sale.Price} destinationUnchanged=True");
        w.Commands.Enqueue(new CloseTrade(){Tick=w.Tick+1});
        var pos=new Vector2(home.Position.X+20,home.Position.Z+8);
        if(!WalkableSpots.Nearest(w.Walkability,pos,out var pt,24)||WalkableSpots.GroundLevel(w.Walkability,pt) is not {} y)
        {End("destination has no verified walkable point");return;}
        var walk=w.GiveOrder(buyer,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:new Vector3(pt.X,y,pt.Y));if(!walk.CanRun){End("native walk to paid cargo destination refused");return;}
        Enter(3,w.Tick);return;
     }
     if(stage==3){
        if(Vector3.Distance(here,home.Position)>55)return;
        var item=bag.All().FirstOrDefault(q=>q.Record==sku);
        if(item is null||Count(bag,sku)!=bagBefore+1||Count(store,sku)!=1){End("cargo diverged before native unload");return;}
        var token=new InventoryItemToken(-1,item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality);
        w.Defer(new PutInMachine(buyer,token,target,-1,X:-1,Count:1){Tick=w.Tick+1});
        Enter(4,w.Tick);return;
     }
     if(stage==4&&Count(bag,sku)==bagBefore&&Count(store,sku)==2&&received is {} paid&&
        buyerBefore-w.Player.Money==paid.Price&&vendorNow[0].Money-sellerBefore==paid.Price)
        {End($"pass=True item={sku} paid={paid.Price} physicalCarrier=+1->0 relative depot=1->2 buyerCats={w.Player.Money} nativePut=True");return;}
     if(stage==4&&w.Tick-phaseAt>180)End("native unload did not reconcile or payment changed");
   }
 }
}
