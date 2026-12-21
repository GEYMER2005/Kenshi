using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

internal sealed partial class NativeShelfLiveSampler
{
   // UI fact only. Caller must independently match this identity to an
   // explicit decision. Clock and publication generation are not in it.
   internal sealed record RenderedIdentity(World World,object NativeSession,object NativeWindow,PlayerSeat Seat,long Epoch,
       CharacterId Buyer,CharacterId Seller,TradeItemView ExactRow,string Variant);
   internal sealed record PhysicalLot(Inventory Grid,ItemInstance NativeIdentity,string Variant,int Quantity,
                                     int X,int Y,string Section);
   internal sealed record PhysicalGrid(Inventory Identity,IReadOnlyList<PhysicalLot> Lots);
   // Exact same-invocation read, not a future receipt/order capability or
   // an invented between-tick physical generation. Never hand live refs to UI.
   internal sealed record CurrentPhysical(World World,long ObservedWorldTick,object NativeSession,object NativeWindow,PlayerSeat Seat,
       object BuyerPurseIdentity,object SellerPurseIdentity,ulong BuyerStable,ulong SellerStable,
       InventoryItemToken NativeToken,TradeItemView CurrentRow,string Variant,
       IReadOnlyList<PhysicalGrid> Shelves,PhysicalGrid Depot,PhysicalGrid BuyerMain,PhysicalGrid? BuyerWorn,
       long Shelf,long DepotUnits,long BuyerUnits,long BuyerCats,long SellerCats,long Unit,long Stack,long Fit);
   internal sealed record CurrentReading(CurrentPhysical? Observed,string Stage)
   {
      internal static CurrentReading Fail(string stage)=>new(null,stage);
   }

   /// This creates an identity echo for QA/testing, never an approved choice.
   /// Native dispatch integration must be given the exact user-approved echo.
   internal static RenderedIdentity? EchoRendered(World w)
   {
      try{
         if(NativeShelfPurchaseReceipt.ReadRendered() is not {} p||!ReferenceEquals(p.World,w)||
            ManagedCatalogNativeFooter.ReadNativeMount(w,p.Epoch) is not {} m)return null;
         var shown=p.Rows.Where(x=>x is {Shelf:3,Depot:2}&&x.NativeRow.Quantity==3&&x.NativeRow.BuybackUnits==0&&Text(x.Variant,4096)).Take(2).ToArray();
         if(shown is not [var choice]||!ReferenceEquals(p,NativeShelfPurchaseReceipt.ReadRendered()))return null;
         return new(w,m.SessionIdentity,m.Window,m.Seat,m.Epoch,p.Buyer,p.Seller,choice.NativeRow,choice.Variant);
      }catch(Exception e)when(e is InvalidOperationException or ArgumentException or TargetInvocationException)
      {return null;}
   }

   /// Designed for call inside the existing serial native Inputs prefix before
   /// original. The QA witness can call it at End in the same normal table,
   /// but QA then does not attest order relative to native TradeSystem.Inputs.
   /// No purpose override, cap, command, receipt, consent or queue.
   internal CurrentReading ReadMountedCurrent(World w,TradeSystem trade,RenderedIdentity chosen)
   {
      try{
         if(!Scope(w,trade))return CurrentReading.Fail("live-scope-or-filters");
         if(!ReferenceEquals(chosen.World,w)||ManagedCatalogNativeFooter.ReadNativeMount(w,chosen.Epoch) is not {} surface||
            !ReferenceEquals(surface.SessionIdentity,chosen.NativeSession)||!ReferenceEquals(surface.Window,chosen.NativeWindow)||
            !ReferenceEquals(surface.Seat,chosen.Seat))return CurrentReading.Fail("real-session-remounted");
         if(trade.PublishTrade() is not {Held:null} active||active.Customer!=chosen.Buyer||active.Trader!=chosen.Seller)
            return CurrentReading.Fail("real-native-customer-or-seller");
         // A local description for the shared native Bind kernel. No reliance
         // on a currently available rendered packet, and no publication.
         var current=new NativeShelfPurchaseReceipt.Visible(w,surface.Epoch,w.Tick,active.Customer,active.Trader,[]);
         if(Bind(w,trade,current,out var buyer) is not {} b||buyer is null)
            return CurrentReading.Fail("native-buyer-seller-seat-purse-bind");
         var rows=active.Stock.Where(x=>x.Index==chosen.ExactRow.Index||x.Token==chosen.ExactRow.Token).Take(2).ToArray();
         if(rows is not [var row]||row!=chosen.ExactRow||row.Token!=chosen.ExactRow.Token||
            row.Quantity!=3||row.BuybackUnits!=0||row.Index<0||row.Index>=b.Projection.Items.Count||
            b.Projection.Items[row.Index] is not {} item||!NativeMergedStockRows.Match(row,item)||
            !string.IsNullOrEmpty(item.Tags)||item.Mark!=StolenMark.None||
            PreparedNativeCarriedSettlement.Variant(item)!=chosen.Variant||
            PlainGoodsIdentity.CopyExact(item) is not {} sample)
            return CurrentReading.Fail("exact-typed-token-or-variant-changed");
         if(NativeShelfPurchaseReceipt.Stock(w,b.Receipt,sample) is not (3,2)||
            NativeShelfPurchaseReceipt.Count(b.Depot,sample)!=2||
            NativeShelfPurchaseReceipt.Count(b.Receipt.Bag,sample) is not {} owned)
            return CurrentReading.Fail("physical-source-3-2-not-attested");
         if(active.PlayerMoney!=b.Receipt.Purse.Money||active.ShopMoney!=b.Receipt.Payee.Money||
            MarketCache?.FieldType!=typeof(Market)||MarketCache.GetValue(trade) is not Market market||!ClearPricePatches(market,trade))
            return CurrentReading.Fail("native-purse-parity-or-filter-free-price-seam");
         long unit=market.StackPrice(sample.WithQuantity(1),false,b.Receipt.Shop.Terms,b.Receipt.Payee.Faction),
              stack=market.StackPrice(sample.WithQuantity(3),false,b.Receipt.Shop.Terms,b.Receipt.Payee.Faction);
         if(unit is <=0 or >1000000||unit!=row.UnitPrice||stack!=3*unit||
            active.PlayerMoney<stack||active.ShopMoney<0||active.ShopMoney>long.MaxValue-stack)
            return CurrentReading.Fail("native-stack-price-or-cash-bound");
         int fit=NativeFit(b.Receipt.Bag,sample,buyer);
         if(fit!=3)return CurrentReading.Fail("native-detached-placement");
         var shelf=b.Receipt.Fixtures.Select(g=>Grid(g,sample,chosen.Variant)).ToArray();
         if(shelf.Any(x=>x is null)||Grid(b.Depot,sample,chosen.Variant) is not {} depot||
            Grid(b.Receipt.Bag,sample,chosen.Variant) is not {} main)
            return CurrentReading.Fail("exact-physical-lot-membership");
         var worn=b.Worn is null?null:Grid(b.Worn,sample,chosen.Variant);
         if((b.Worn is null)!=(worn is null)||
            shelf.OfType<PhysicalGrid>().Sum(x=>x.Lots.Sum(y=>(long)y.Quantity))!=3||
            depot.Lots.Sum(x=>(long)x.Quantity)!=2||
            main.Lots.Sum(x=>(long)x.Quantity)+(worn?.Lots.Sum(x=>(long)x.Quantity)??0)!=owned||
            !NoPriceFilters(w)||ManagedCatalogNativeFooter.ReadNativeMount(w,chosen.Epoch) is not {} still||
            !ReferenceEquals(still.SessionIdentity,chosen.NativeSession))
            return CurrentReading.Fail("exact-physical-lot-count-or-session-drift");
         return new(new(w,w.Tick,surface.SessionIdentity,surface.Window,surface.Seat,
            b.Receipt.Purse,b.Receipt.Payee,b.Receipt.BuyerStable,b.Receipt.SellerStable,row.Token,row,chosen.Variant,
            Array.AsReadOnly(shelf.OfType<PhysicalGrid>().ToArray()),depot,main,worn,
            3,2,owned,active.PlayerMoney,active.ShopMoney,unit,stack,fit),"native-current-verified");
      }catch(Exception e)when(e is InvalidOperationException or ArgumentException or TargetInvocationException or NotSupportedException)
      {return CurrentReading.Fail("native-snapshot-exception:"+e.GetBaseException().GetType().Name);}
   }

   static PhysicalGrid? Grid(Inventory grid,ItemInstance sample,string variant)
   {
      if(grid.Items.Count>4096)return null;
      var lots=new List<PhysicalLot>();
      var seen=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
      foreach(var item in grid.Items){
         if(!seen.Add(item))return null;
         if(item.Record!=sample.Record)continue;
         if(!PlainGoodsIdentity.CanCompare(item,sample)||PreparedNativeCarriedSettlement.Variant(item)!=variant)return null;
         lots.Add(new(grid,item,variant,item.Quantity,item.X,item.Y,item.Section??""));
      }
      return new(grid,Array.AsReadOnly(lots.ToArray()));
   }

   // Detects exact drift between two observations, not between-observation
   // ABA. A later handoff still needs a real physical mutation revision.
   internal static bool SameObservedPhysical(CurrentPhysical a,CurrentPhysical b)
   {
      static bool GridEqual(PhysicalGrid a,PhysicalGrid b)=>ReferenceEquals(a.Identity,b.Identity)&&
         a.Lots.Count==b.Lots.Count&&a.Lots.Zip(b.Lots).All(x=>ReferenceEquals(x.First.NativeIdentity,x.Second.NativeIdentity)&&
             x.First.Quantity==x.Second.Quantity&&x.First.Variant==x.Second.Variant&&x.First.X==x.Second.X&&x.First.Y==x.Second.Y&&
             x.First.Section==x.Second.Section);
      return ReferenceEquals(a.World,b.World)&&ReferenceEquals(a.NativeSession,b.NativeSession)&&
         ReferenceEquals(a.NativeWindow,b.NativeWindow)&&ReferenceEquals(a.Seat,b.Seat)&&
         ReferenceEquals(a.BuyerPurseIdentity,b.BuyerPurseIdentity)&&ReferenceEquals(a.SellerPurseIdentity,b.SellerPurseIdentity)&&
         a.BuyerStable==b.BuyerStable&&a.SellerStable==b.SellerStable&&a.NativeToken==b.NativeToken&&a.CurrentRow==b.CurrentRow&&
         a.Variant==b.Variant&&a.Shelf==b.Shelf&&a.DepotUnits==b.DepotUnits&&a.BuyerUnits==b.BuyerUnits&&
         a.BuyerCats==b.BuyerCats&&a.SellerCats==b.SellerCats&&a.Unit==b.Unit&&a.Stack==b.Stack&&a.Fit==b.Fit&&
         a.Shelves.Count==b.Shelves.Count&&a.Shelves.Zip(b.Shelves).All(x=>GridEqual(x.First,x.Second))&&
         GridEqual(a.Depot,b.Depot)&&GridEqual(a.BuyerMain,b.BuyerMain)&&
         (a.BuyerWorn is {} aw?b.BuyerWorn is {} bw&&GridEqual(aw,bw):b.BuyerWorn is null);
   }
}
