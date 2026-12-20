using System;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Serial authority for one interactive checkout. Native preview remains
/// native; only the immediate native portion gets a buying token.
/// No commands, inventory moves or wallet writes in this class.
internal sealed class NativeOfferBinding
{
    internal sealed record Offer(Guid Id,long WindowEpoch,long Deadline,string Business,string CounterKey,
          CharacterId Seller,CharacterId Buyer,ulong SellerStable,ulong BuyerStable,int Row,InventoryItemToken NativeToken,
          ItemInstance Variant,int Immediate,int Deferred,long UnitPrice)
    {
        internal int Units=>Immediate+Deferred;
    }
    internal sealed record Prompt(Guid PromptId,Offer Original,long EarnedNativeTotal);
    Offer? armed;
    Offer? inFlight;
    Prompt? prompt;
    World? owner;
    ManagedBusinessStock.Authority? policy;

    internal void Close()
    {
        armed=null;inFlight=null;prompt=null;owner=null;policy=null;
    }

    static bool ActivePair(World w,CharacterId buyer,CharacterId seller,ulong b,ulong s)
      => buyer!=seller&&b!=0&&s!=0&&w.Characters.TryResolveNext(buyer,out var bi)&&w.Characters.TryResolveNext(seller,out var si)&&
         w.Characters.IsAlive(buyer)&&w.Characters.IsAlive(seller)&&
         w.Characters.Cold(bi) is {IsPlayer:true,Medical:{Dead:false}} bc&&bc.LastingId.Value==b&&
         w.Characters.Cold(si) is {IsPlayer:false,Medical:{Dead:false}} sc&&sc.LastingId.Value==s;

    static bool SamePolicy(ManagedBusinessStock.Authority a,ManagedBusinessStock.Authority b)
       => a.Business==b.Business&&a.CounterKey==b.CounterKey&&a.OwnerRecord==b.OwnerRecord&&
          a.WarehouseSites.Order(StringComparer.Ordinal).SequenceEqual(b.WarehouseSites.Order(StringComparer.Ordinal),StringComparer.Ordinal)&&
          a.EscrowSites.Order(StringComparer.Ordinal).SequenceEqual(b.EscrowSites.Order(StringComparer.Ordinal),StringComparer.Ordinal);

    static bool SeatOwned(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;

    internal Offer? Arm(World w,ManagedBusinessStock.Authority rights,OfferCatalog.Offer offered,
                        CharacterId buyer,CharacterId seller,int nativeRow,int requested,long epoch,long deadline)
    {
        // An open modal or a submitted native receipt cannot be silently replaced.
        if(armed is not null||inFlight is not null||prompt is not null||!SeatOwned(w)||epoch<=0||deadline<=w.Tick||
           deadline-w.Tick>4500||requested is <2 or >4096||
           !PlainGoodsIdentity.Eligible(offered.Variant)||offered.Shelf<=0||offered.Depot<=0||offered.Available<requested||
           w.Players.Seats[0].Held is not null||w.SystemOf<TradeSystem>()?.PublishTrade() is not {} native||
           native.Trader!=seller||native.Customer!=buyer)return null;
        var businesses=w.Squads.All.Where(x=>x.Leader==seller&&x.Shop?.Building==rights.CounterKey).Take(2).ToArray();
        if(businesses.Length!=1||!w.Characters.TryResolveNext(buyer,out var bi)||!w.Characters.TryResolveNext(seller,out var si)||
           w.Characters.Cold(bi) is not {} bc||w.Characters.Cold(si) is not {} sc||
           !ActivePair(w,buyer,seller,bc.LastingId.Value,sc.LastingId.Value))return null;
        var exact=ManagedBusinessStock.Read(w,rights);
        if(!exact.Attested||exact.Stock?.Rows.Where(x=>PlainGoodsIdentity.CanCompare(x.Variant,offered.Variant)).Take(2).ToArray()
              is not {Length:1} rows||rows[0].Shelf!=offered.Shelf||rows[0].Depot!=offered.Depot||
           exact.Stock.Rows.Count(x=>x.Variant.Record==offered.Variant.Record&&x.Variant.MaterialId==offered.Variant.MaterialId)!=1)return null;
        var row=native.Stock.SingleOrDefault(x=>x.Index==nativeRow);
        if(row is null||row.Record!=offered.Variant.Record||row.Material!=offered.Variant.MaterialId||
           row.Quantity<=0||row.Quantity>rows[0].Shelf||row.UnitPrice<=0||row.UnitPrice>1000000||requested<=row.Quantity||
           requested-row.Quantity>rows[0].Depot)return null;
        var quote=new Offer(Guid.NewGuid(),epoch,deadline,rights.Business,rights.CounterKey,seller,buyer,
            sc.LastingId.Value,bc.LastingId.Value,row.Index,row.Token,offered.Variant.Copy(),row.Quantity,requested-row.Quantity,row.UnitPrice);
        owner=w;armed=quote;policy=rights with {WarehouseSites=rights.WarehouseSites.ToArray(),EscrowSites=rights.EscrowSites.ToArray()};
        return quote;
    }

    internal int SubmitNative(World w,Guid offerId,long epoch,out InventoryItemToken? token)
    {
        token=null;
        if(!ReferenceEquals(owner,w)||armed is not {} q||q.Id!=offerId||q.WindowEpoch!=epoch)return 0;
        armed=null;
        if(!SeatOwned(w)||w.Tick>q.Deadline||!ActivePair(w,q.Buyer,q.Seller,q.BuyerStable,q.SellerStable)||
           w.Players.Seats[0].Held is not null||w.SystemOf<TradeSystem>()?.PublishTrade() is not {} trade||
           trade.Customer!=q.Buyer||trade.Trader!=q.Seller)return 0;
        var row=trade.Stock.SingleOrDefault(x=>x.Index==q.Row);
        if(row is null||row.Record!=q.Variant.Record||row.Token!=q.NativeToken||row.Quantity!=q.Immediate||row.UnitPrice!=q.UnitPrice||
           w.Player.Money<q.Immediate*q.UnitPrice||policy is not {} p)return 0;
        var stock=ManagedBusinessStock.Read(w,p);
        if(!stock.Attested||stock.Stock?.Rows.Any(x=>PlainGoodsIdentity.CanCompare(x.Variant,q.Variant)&&x.Shelf>=q.Immediate&&x.Depot>=q.Deferred)!=true)return 0;
        inFlight=q;token=q.NativeToken;
        return q.Immediate;
    }

    internal Prompt? ReceiveExactNative(World w,Guid cause,long epoch,in TradeSale sale,
                                      bool physicalAndVariantVerified,long payerDelta,long vendorDelta)
    {
        if(!ReferenceEquals(owner,w)||inFlight is not {} q||q.Id!=cause||q.WindowEpoch!=epoch)return null;
        // The adapter calls only for its correlated action. Any mismatch ends
        // this checkout; native completed sales are never undone here.
        inFlight=null;
        long required=q.Immediate*q.UnitPrice;
        if(!SeatOwned(w)||w.Tick>q.Deadline||sale.Kind!=TradeSaleKind.WindowBuy||!sale.Delivered||sale.Buyback||
           sale.Record!=q.Variant.Record||sale.Units!=q.Immediate||sale.Price!=required||
           sale.Buyer.Character!=q.Buyer||sale.Seller.Character!=q.Seller||payerDelta!=-required||vendorDelta!=required||
           !physicalAndVariantVerified)return null;
        prompt=new(Guid.NewGuid(),q,required);return prompt;
    }

    /// The caller then attempts the exact physical reservation on the serial
    /// control thread. A retry or failed transfer must not resurrect the modal.
    internal Offer? Accept(World w,Guid dialog,long epoch,bool yes,ManagedBusinessStock.Authority rights)
    {
        if(!ReferenceEquals(owner,w)||prompt is not {} p||p.PromptId!=dialog||p.Original.WindowEpoch!=epoch)return null;
        prompt=null;
        var q=p.Original;
        if(!yes||!SeatOwned(w)||w.Tick>q.Deadline||policy is not {} p0||!SamePolicy(p0,rights)||
           !ActivePair(w,q.Buyer,q.Seller,q.BuyerStable,q.SellerStable)||
           w.SystemOf<TradeSystem>()?.PublishTrade() is not {} trade||trade.Customer!=q.Buyer||trade.Trader!=q.Seller)return null;
        var exact=ManagedBusinessStock.Read(w,rights);
        return exact.Attested&&exact.Stock?.Rows.Any(x=>PlainGoodsIdentity.CanCompare(x.Variant,q.Variant)&&x.Depot>=q.Deferred)==true?q:null;
    }
}