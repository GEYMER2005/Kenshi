using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single serial physical reservation for one fully attested, dedicated vault.
///
/// Do not call from a renderer, stock finder or trade observer. No money or
/// shop cells change. A hold is the stamped real units, not an available-count
/// entry. Only the exact successful checkout's serial adapter calls Reserve.
internal sealed class PhysicalReservation
{
    internal const string Marker="connected-order-custody";
    internal sealed record Lease(Guid Order,string Counter,string Warehouse,string Vault,string Owner,ulong Buyer,
          int Units,long UnitPrice,string Tag,string Record);
    readonly Dictionary<Guid,Lease> leases=new();

    sealed record AcceptedSupply(Guid Id,string Business,string CounterKey,ulong BuyerStable,int Deferred,
                                 long UnitPrice,long Deadline,ItemInstance Variant);
    internal Lease? Reserve(World w,NativeOfferBinding.Offer quote,ManagedBusinessStock.Authority scope,
                            ManagedEscrow access,string warehouse,string vault)
        => ReservePhysical(w,new(quote.Id,quote.Business,quote.CounterKey,quote.BuyerStable,quote.Deferred,
               quote.UnitPrice,quote.Deadline,quote.Variant),scope,access,warehouse,vault);

    /// The requester already passed an exact one-use warehouse-only affirmative confirmation.
    internal Lease? ReserveWarehouseOnly(World w,WarehouseOnlyQuote.Offer quote,ManagedBusinessStock.Authority scope,
                            ManagedEscrow access,string warehouse,string vault)
        => ReservePhysical(w,new(quote.Id,quote.Business,quote.CounterKey,quote.BuyerStable,quote.Units,
               quote.Unit,quote.Deadline,quote.Variant),scope,access,warehouse,vault);

    Lease? ReservePhysical(World w,AcceptedSupply quote,ManagedBusinessStock.Authority scope,
                            ManagedEscrow access,string warehouse,string vault)
    {
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||quote.Id==Guid.Empty||leases.ContainsKey(quote.Id)||
           quote.CounterKey!=scope.CounterKey||quote.Business!=scope.Business||quote.BuyerStable==0||
           quote.Deferred is <1 or >4096||quote.UnitPrice<=0||quote.UnitPrice>1000000||w.Tick>quote.Deadline||
           warehouse==vault||!scope.WarehouseSites.Contains(warehouse,StringComparer.Ordinal)||
           !scope.EscrowSites.Contains(vault,StringComparer.Ordinal)||!access.StillProtected(w,vault)||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||
           w.Buildings.Find(warehouse) is not {Complete:true,Destroyed:false} fromSite||
           p.FactionId(fromSite.Owner)!=scope.OwnerRecord||w.ActiveZones?.Contains(fromSite.Zone)!=true||
           w.Buildings.Find(vault) is not {Complete:true,Destroyed:false} vaultSite||
           p.FactionId(vaultSite.Owner)!=scope.OwnerRecord||w.ActiveZones?.Contains(vaultSite.Zone)!=true||
           w.Machines.Find(warehouse) is not {Storage:{},ShopStock:false} fromMachine||
           fromMachine.Storage is not {} from||w.Machines.Find(vault) is not {Storage:{Items.Count:0}} toMachine||
           toMachine.Storage is not {} to||ReferenceEquals(from,to))return null;
        var evidence=ManagedBusinessStock.Read(w,scope);
        if(!evidence.Attested||evidence.Stock?.Rows.Any(row=>PlainGoodsIdentity.CanCompare(row.Variant,quote.Variant)&&row.Depot>=quote.Deferred)!=true)return null;
        if(!toMachine.Data.TakesByHand(quote.Variant.Record,quote.Variant.Type))return null;
        string tag=quote.Id.ToString("N");
        bool Transfer(Inventory x,Inventory y)
        {
            int need=quote.Deferred;
            foreach(var lot in x.Items.ToArray())
            {
                if(need==0)break;
                if(lot.Mark!=StolenMark.None||!string.IsNullOrEmpty(lot.TagOf(Marker))||!PlainGoodsIdentity.CanCompare(lot,quote.Variant))continue;
                int count=Math.Min(need,lot.Quantity);
                var part=lot.Copy();part.Quantity=count;part.SetTag(Marker,tag);
                int prior=y.Items.Where(i=>i.TagOf(Marker)==tag).Sum(i=>i.Quantity);
                if(!y.Add(part)||y.Items.Where(i=>i.TagOf(Marker)==tag).Sum(i=>i.Quantity)!=prior+count)return false;
                if(count==lot.Quantity)x.Remove(lot);else lot.Quantity-=count;
                need-=count;
            }
            return need==0&&y.Items.All(i=>i.TagOf(Marker)==tag)&&y.Items.Sum(i=>i.Quantity)==quote.Deferred;
        }
        var original=from.Copy();var empty=to.Copy();
        if(!Transfer(from.Copy(),to.Copy()))return null;
        var result=new Lease(quote.Id,quote.CounterKey,warehouse,vault,scope.OwnerRecord,quote.BuyerStable,
            quote.Deferred,quote.UnitPrice,tag,quote.Variant.Record);
        bool applied=false;
        try
        {
            if(Transfer(from,to)){leases.Add(result.Order,result);w.Machines.Touch();applied=true;return result;}
        }
        catch(Exception e) when(e is InvalidOperationException or ArgumentException){}
        finally
        {
            if(!applied){from.Items.Clear();from.Items.AddRange(original.Items);to.Items.Clear();to.Items.AddRange(empty.Items);}
        }
        return null;
    }
}