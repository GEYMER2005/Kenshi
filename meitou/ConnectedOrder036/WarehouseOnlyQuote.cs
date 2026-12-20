using System;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only quote for physical warehouse-only merchandise.
/// This does not invent a native stock row/token or a native sale receipt.
internal sealed class WarehouseOnlyQuote
{
    internal sealed record Offer(Guid Id,long WindowEpoch,long Deadline,string Business,string CounterKey,
          CharacterId Seller,CharacterId Buyer,ulong SellerStable,ulong BuyerStable,
          ItemInstance Variant,int Units,long Unit,long Total,bool BaseNativePricingOnly);

    static bool ValidScope(World world,CharacterId buyer,CharacterId seller,ulong buyerId,ulong sellerId)
    {
       if(world.Settings.Server is not null||world.Players.Seats.Count!=1||buyer==seller||
          sellerId==0||buyerId==0||!world.Characters.IsAlive(buyer)||!world.Characters.IsAlive(seller)||
          !world.Characters.TryResolveNext(buyer,out int bi)||!world.Characters.TryResolveNext(seller,out int si)||
          world.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}} b||
          world.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} s)return false;
       return b.LastingId.Value==buyerId&&s.LastingId.Value==sellerId&&world.Players.Seats[0].Held is null;
    }

    /// Base game pricing by elected scope. UI must identify it as such unless the
    /// active runtime has independently attested native trade-filter parity.
    internal static Offer? Read(World world,ManagedBusinessStock.Authority rights,ItemInstance variant,int units,
                                long epoch,long expires,bool permitBaseNativePricing)
    {
       if(!permitBaseNativePricing||epoch<=0||expires<=world.Tick||expires-world.Tick>4500||
          units is <1 or >4096||!PlainGoodsIdentity.Eligible(variant)||
          world.SystemOf<TradeSystem>() is not {} trade||trade.PublishTrade() is not {} view||
          !world.Characters.TryResolveNext(view.Customer,out int bi)||!world.Characters.TryResolveNext(view.Trader,out int si)||
          world.Characters.Cold(bi) is not {} buyer||world.Characters.Cold(si) is not {} seller||
          !ValidScope(world,view.Customer,view.Trader,buyer.LastingId.Value,seller.LastingId.Value))return null;
       var shops=world.Squads.All.Where(x=>x.Leader==view.Trader&&x.Shop?.Building==rights.CounterKey).Take(2).ToArray();
       if(shops.Length!=1||shops[0].Shop is not {} shop||view.Stock.Any(x=>x.Record==variant.Record&&x.Material==variant.MaterialId))
           return null;
       var exact=ManagedBusinessStock.Read(world,rights);
       if(!exact.Attested||exact.Stock is not {} catalog||
          catalog.Rows.Where(x=>x.Variant.Record==variant.Record&&x.Variant.MaterialId==variant.MaterialId).Take(2).ToArray()
              is not {Length:1} variants||!PlainGoodsIdentity.CanCompare(variant,variants[0].Variant)||
          variants[0].Shelf!=0||variants[0].Depot<units)return null;
       var physical=variants[0].Variant;
       var market=trade.Market(world);
       long unit=market.StackPrice(physical.WithQuantity(1),false,shop.Terms,shops[0].Faction);
       if(unit is <=0 or >1000000||unit>long.MaxValue/units)return null;
       long total=market.StackPrice(physical.WithQuantity(units),false,shop.Terms,shops[0].Faction);
       if(total!=unit*units||PlainGoodsIdentity.CopyExact(physical) is not {} detached)return null;
       // Existing physical settlement is linear; no silent repricing.
       return new(Guid.NewGuid(),epoch,expires,rights.Business,rights.CounterKey,view.Trader,view.Customer,
                  seller.LastingId.Value,buyer.LastingId.Value,detached,units,unit,total,true);
    }

    internal static bool StillAuthorized(World world,ManagedBusinessStock.Authority authority,Offer old,long currentEpoch,
                                        bool permitBaseNativePricing)
    {
       if(old.Id==Guid.Empty||old.Deadline<=world.Tick||currentEpoch!=old.WindowEpoch||old.Business!=authority.Business||
          old.CounterKey!=authority.CounterKey||!ValidScope(world,old.Buyer,old.Seller,old.BuyerStable,old.SellerStable))return false;
       var current=Read(world,authority,old.Variant,old.Units,currentEpoch,old.Deadline,permitBaseNativePricing);
       return current is not null&&current.Buyer==old.Buyer&&current.Seller==old.Seller&&current.Unit==old.Unit&&
          current.Total==old.Total&&PlainGoodsIdentity.CanCompare(current.Variant,old.Variant);
    }
}
