using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Dormant authoritative reader for the exact M03 3+2 pilot. Never produces
/// consent, a price cap, a command, or a receipt. Still needs an independently
/// verified save lineage and the already scoped read-only receipt kernel.
internal sealed partial class NativeShelfLiveSampler(string save,string independentlyVerifiedLineage):NativeShelfSerialInputsHost.IBridge
{
    // Native value retained intact. Record value equality delegates to the
    // real InventoryItemToken equality; no JSON, hash, or name substitution.
    internal sealed record NativeTokenIdentity(InventoryItemToken Token):NativeShelfLegProvenance.IExactRowToken
    {
       public int Index=>Token.Index;
       public string Record=>Token.Record;
       public int Quantity=>Token.Quantity;
    }
    const BindingFlags Any=BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic;
    static readonly FieldInfo? MarketCache=typeof(TradeSystem).GetField("_market",BindingFlags.Instance|BindingFlags.NonPublic);
    static readonly PropertyInfo? Filters=typeof(World).GetProperty("TradePriceFilters",Any);
    static readonly PropertyInfo? Active=Filters?.PropertyType.GetProperty("Active",Any);
    static readonly MethodInfo? IntoWorn=typeof(TradeSystem).GetMethod("IntoWornBag",Any,null,[typeof(Inventory),typeof(ItemInstance)],null);
    static readonly MethodInfo? Place=typeof(TradeSystem).GetMethod("Place",Any,null,[typeof(Inventory),typeof(ItemInstance),typeof(int),typeof(bool)],null);
    static readonly MethodInfo? MainClosed=typeof(InventoryCommands).GetMethod("MainClosed",Any,null,[typeof(CharacterCold)],null);
    sealed record Bound(ManagedCatalogNativeFooter.NativeMount Window,NativeShelfPurchaseReceipt.Mounted Receipt,
        Inventory Projection,Inventory Depot,Inventory? Worn,object ShelfIdentity);
    sealed record Issued(NativeShelfSerialInputsHost.Sample Sample,Bound Topology,NativeShelfPurchaseReceipt.Visible Rendered,ItemInstance Pattern);
    readonly List<Issued> issued=[];
    Bound? prior;
    long proofTick=-1;

    static bool Text(string x,int max)=>x is {Length:>0}&&x.Length<=max&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool Direct(MethodInfo? m,Type type,bool isStatic)=>
       m is not null&&m.ReturnType==type&&m.IsStatic==isStatic&&Harmony.GetPatchInfo(m) is null;
    static bool NoPriceFilters(World w)=>
       Filters is not null&&Active?.PropertyType==typeof(bool)&&
       Direct(Filters.GetMethod,Filters.PropertyType,false)&&Direct(Active.GetMethod,typeof(bool),false)&&
       Filters.GetValue(w) is {} filters&&Active.GetValue(filters) is false;
    bool Scope(World w,TradeSystem trade)=>
       w.Characters.Phase==TablePhase.Inputs&&w.Tick>=0&&ReferenceEquals(w.SystemOf<TradeSystem>(),trade)&&
       w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&
       Text(independentlyVerifiedLineage,512)&&RetailScope.Normalize(save)==save&&
       string.Equals(RetailScope.Normalize(w.Start.SaveFolder),save,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)&&
       w.Players.Seats[0].Held is null&&NoPriceFilters(w);

    Bound? Bind(World w,TradeSystem trade,NativeShelfPurchaseReceipt.Visible exact,out CharacterCold? buyer)
    {
       buyer=null;
       if(!ReferenceEquals(exact.World,w)||ManagedCatalogNativeFooter.ReadNativeMount(w,exact.Epoch) is not {} mount||
          NativeShelfPurchaseReceipt.BindObserved(w,trade,exact) is not {} native||
          !NativeShelfPurchaseReceipt.NativeBuyer(w,native,mount,out buyer)||
          native.Rights.WarehouseSites is not [var site]||
          NativeShelfPurchaseReceipt.Projection(native) is not {} projection||
          w.Machines.Find(site) is not {Data.IsStorage:true,ShopStock:false,Storage:{} depot})return null;
       var worn=native.Bag.Backpack?.Contents;
       var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
       if(!seen.Add(native.Bag)||(worn is not null&&!seen.Add(worn))||
          !seen.Add(projection)||!seen.Add(depot)||native.Fixtures.Any(g=>!seen.Add(g)||
             g.Backpack is not null)||depot.Backpack is not null)return null;
       // Identity object is reused only while ordered real fixture references,
       // exact native seat/window and both inventories/purses are unchanged.
       var b=new Bound(mount,native,projection,depot,worn,new object());
       return prior is {} old&&SameTopology(old,b)?b with {ShelfIdentity=old.ShelfIdentity}:b;
    }
    static bool SameTopology(Bound a,Bound b)=>
       ReferenceEquals(a.Window.SessionIdentity,b.Window.SessionIdentity)&&ReferenceEquals(a.Window.Window,b.Window.Window)&&
       ReferenceEquals(a.Window.Seat,b.Window.Seat)&&a.Window.Epoch==b.Window.Epoch&&
       a.Receipt.Rights==b.Receipt.Rights&&a.Receipt.Buyer==b.Receipt.Buyer&&a.Receipt.Seller==b.Receipt.Seller&&
       a.Receipt.BuyerStable==b.Receipt.BuyerStable&&a.Receipt.SellerStable==b.Receipt.SellerStable&&
       ReferenceEquals(a.Receipt.Bag,b.Receipt.Bag)&&ReferenceEquals(a.Worn,b.Worn)&&
       ReferenceEquals(a.Receipt.Shop,b.Receipt.Shop)&&ReferenceEquals(a.Receipt.Purse,b.Receipt.Purse)&&
       ReferenceEquals(a.Receipt.Payee,b.Receipt.Payee)&&ReferenceEquals(a.Projection,b.Projection)&&
       ReferenceEquals(a.Depot,b.Depot)&&a.Receipt.Fixtures.SequenceEqual(b.Receipt.Fixtures,ReferenceEqualityComparer.Instance);
    static NativeShelfBuySelection.Mounted Identity(Bound b)=>
       new(b.Window.Seat,b.Window.Seat,b.Receipt.Purse,b.Receipt.Payee,b.ShelfIdentity,b.Depot,1,true,false);

    static bool ClearPricePatches(Market market,TradeSystem trade)
    {
       // In addition to the native active filter registry, the exact price
       // entry points can never be Harmony-replaced for this narrow pilot.
       return market.GetType()==MarketCache?.FieldType&&
          market.GetType().GetMethods(Any).Where(m=>m.Name is "StackPrice" or "UnitPrice")
             .All(m=>Harmony.GetPatchInfo(m) is null)&&
          trade.GetType().GetMethods(Any).Where(m=>m.Name is "MarketPrice" or "Price" or "Buy")
             .All(m=>Harmony.GetPatchInfo(m) is null);
    }

    static int NativeFit(Inventory bag,ItemInstance lot,CharacterCold buyer)
    {
       // Native Meitou 0.36 PutBought for Section=null, Equip=false chooses
       // IntoWornBag then Place. These helpers touch only supplied Inventory
       // and item, so run on independent detached copies and never PutBought
       // (which can edit live equipment/receipts).
       if(!Direct(IntoWorn,typeof(int),true)||!Direct(Place,typeof(int),true)||!Direct(MainClosed,typeof(bool),true)||
          MainClosed!.Invoke(null,[buyer]) is not bool mainClosed||
          bag.All().Any(x=>x.Record==lot.Record))return 0;
       var liveWorn=bag.Backpack?.Contents;
       var copy=bag.Copy();
       var detachedWorn=copy.Backpack?.Contents;
       var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
       var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
       var list=new[]{bag,liveWorn,copy,detachedWorn}.OfType<Inventory>();
       if((liveWorn is null)!=(detachedWorn is null)||list.Any(g=>!grids.Add(g)||g.Items.Any(i=>!items.Add(i)))||
          PlainGoodsIdentity.CopyExact(lot) is not {} whole)return 0;
       whole.Quantity=3;
       if(IntoWorn!.Invoke(null,[copy,whole]) is not int fitted||fitted is <0 or >3)return 0;
       if(fitted==3)return CountNew(copy,lot)==3?3:0;
       if(PlainGoodsIdentity.CopyExact(lot) is not {} rest)return 0;
       rest.Quantity=3-fitted;
       if(Place!.Invoke(null,[copy,rest,3-fitted,mainClosed]) is not int next||next<0||next>3-fitted)return 0;
       return CountNew(copy,lot)==fitted+next?fitted+next:0;
       static long? CountNew(Inventory g,ItemInstance sample)=>NativeShelfPurchaseReceipt.Count(g,sample);
    }

    public NativeShelfSerialInputsHost.Sample? ReadBefore(World w,TradeSystem trade)
    {
       try{
          if(!Scope(w,trade)||NativeShelfPurchaseReceipt.ReadRendered() is not {} paint||
             paint.UiTick!=w.Tick||paint.FrameRevision<=0||
             Bind(w,trade,paint,out var buyer) is not {} b||buyer is null||
             trade.PublishTrade() is not {Held:null} view||
             MarketCache?.FieldType!=typeof(Market)||MarketCache.GetValue(trade) is not Market market||
             !ClearPricePatches(market,trade))return null;
          var matches=paint.Rows.Where(x=>x is {Shelf:3,Depot:2}&&x.NativeRow.Quantity==3).Take(2).ToArray();
          if(matches is not [var witness])return null;
          var native=witness.NativeRow;
          if(native.BuybackUnits!=0||view.Stock.Where(x=>x.Index==native.Index||x.Token==native.Token).Take(2).ToArray()
              is not [var now]||now!=native||native.Index<0||native.Index>=b.Projection.Items.Count||
             b.Projection.Items[native.Index] is not {} row||!NativeMergedStockRows.Match(now,row)||
             !string.IsNullOrEmpty(row.Tags)||row.Mark!=StolenMark.None||
             PreparedNativeCarriedSettlement.Variant(row)!=witness.Variant||
             PlainGoodsIdentity.CopyExact(row) is not {} pattern||
             NativeShelfPurchaseReceipt.Stock(w,b.Receipt,pattern) is not (3,2)||
             NativeShelfPurchaseReceipt.Count(b.Depot,pattern)!=2||
             NativeShelfPurchaseReceipt.Count(b.Receipt.Bag,pattern) is not {} owned||
             owned<0||view.PlayerMoney!=b.Receipt.Purse.Money||view.ShopMoney!=b.Receipt.Payee.Money)return null;
          var single=pattern.WithQuantity(1);
          long unit=market.StackPrice(single,false,b.Receipt.Shop.Terms,b.Receipt.Payee.Faction),
               quote=market.StackPrice(pattern.WithQuantity(3),false,b.Receipt.Shop.Terms,b.Receipt.Payee.Faction);
          if(unit is <=0 or >1000000||unit!=native.UnitPrice||quote!=3*unit||view.PlayerMoney<quote||
             view.ShopMoney<0||view.ShopMoney>long.MaxValue-quote||NativeFit(b.Receipt.Bag,pattern,buyer)!=3||
             !NoPriceFilters(w)||!ReferenceEquals(paint,NativeShelfPurchaseReceipt.ReadRendered()))return null;
          // Native InventoryItemToken does not reliably round-trip through
          // JSON; preserve the real typed token in both fences, not its index.
          var rights=b.Receipt.Rights;
          var session=new NativeShelfLegProvenance.Session(w,b.Window.Window,save,independentlyVerifiedLineage,
             rights.Business,rights.CounterKey,rights.OwnerRecord,rights.WarehouseSites[0],b.Receipt.BuyerStable,b.Receipt.SellerStable,0,b.Window.Epoch);
          var source=new NativeShelfLegProvenance.Source(session,native.Record,witness.Variant);
          var stamp=new NativeShelfLegProvenance.Stamp(source,w.Tick,paint.FrameRevision,owned,3,2,view.PlayerMoney,view.ShopMoney,false);
          var choice=new NativeShelfBuySelection.Basis(NativeShelfBuySelection.Purpose.PreviewOnly,source,Identity(b),
              b.Receipt.Buyer.Character,b.Receipt.Seller.Character,native.Token,paint.FrameRevision,true,false,3,owned,3,2,
              view.PlayerMoney,view.ShopMoney,quote,0,3,true,true);
          var sample=new NativeShelfSerialInputsHost.Sample(new(choice,w.Tick,w.Tick),stamp,
             new(native.Index,"native-typed",paint.FrameRevision,new NativeTokenIdentity(native.Token)),b.Receipt.Buyer,b.Receipt.Seller,native,b.Window.SessionIdentity);
          if(proofTick!=w.Tick||prior is {} last&&!SameTopology(last,b)){issued.Clear();proofTick=w.Tick;}
          if(issued.Count>=4)return null;
          prior=b;issued.Add(new(sample,b,paint,pattern));
          return sample;
       }catch(Exception e) when(e is InvalidOperationException or ArgumentException or TargetInvocationException or NotSupportedException)
       {return null;}
    }

    public NativeShelfSerialInputsHost.Post? ReadAfter(World w,TradeSystem trade,NativeShelfSerialInputsHost.Sample before)
    {
       try{
          if(!Scope(w,trade)||w.Tick!=proofTick||issued.SingleOrDefault(x=>ReferenceEquals(x.Sample,before)) is not {} own||
             Bind(w,trade,own.Rendered,out _) is not {} now||!SameTopology(now,own.Topology)||
             NativeShelfPurchaseReceipt.Stock(w,now.Receipt,own.Pattern) is not {} stock||
             NativeShelfPurchaseReceipt.Count(now.Depot,own.Pattern)!=stock.Depot||
             NativeShelfPurchaseReceipt.Count(now.Receipt.Bag,own.Pattern) is not {} owned||
             trade.PublishTrade() is not {Held:null} view||
             view.PlayerMoney!=now.Receipt.Purse.Money||view.ShopMoney!=now.Receipt.Payee.Money||
             view.PlayerMoney<0||view.ShopMoney<0)return null;
          // No lookup of the purchased row here. The after state is bound by
          // unchanged open native window, actors, purses, and physical grids.
          // FrameRevision remains the prepublication series until next observed
          // catalogue frame; no fabricated revision increase is evidence.
          var result=before.Stamp with {Tick=w.Tick,BuyerUnits=owned,Shelf=stock.Shelf,Depot=stock.Depot,
             BuyerCats=view.PlayerMoney,SellerCats=view.ShopMoney};
          return new(result,Identity(now),now.Window.SessionIdentity);
       }catch(Exception e) when(e is InvalidOperationException or ArgumentException or TargetInvocationException or NotSupportedException)
       {return null;}
    }

    public NativeShelfSerialInputsHost.Explicit? TakeExplicit(NativeShelfSerialInputsHost.Sample exact)=>null;
}
