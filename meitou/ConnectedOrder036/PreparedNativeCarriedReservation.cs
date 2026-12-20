using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only loads a consented order when the assigned live porter actually meets the
/// authorized physical store. No default activation, period refill, debit, or
/// materialization from a saved order. One instance belongs to one native world.
internal sealed class PreparedNativeCarriedReservation
{
    const string Marker=PreparedNativeCarriedSettlement.CustodyNamespace;
    internal sealed record Terms(PreparedNativeCarriedSettlement.Authority Business,string Warehouse,
        CarriedCheckoutEnvelope.Offer TaggedOffer,ItemInstance QuotedUnmarkedVariant,ulong AssignedPorter,
        long AcceptedLogicalTick,long PickupExpiryLogicalTick);
    internal enum Outcome { Prepared, Reserved, Invalid, AwaitingContact, NoStock, NoCapacity }
    internal sealed record Result(Outcome Outcome,CarriedCheckoutEnvelope.Snapshot? Physical);
    readonly World world;
    readonly HashSet<Guid> completed=[];
    internal PreparedNativeCarriedReservation(World scopedWorld)=>world=scopedWorld;

    // A true claim attests the exact authorized live approval and durable order ledger:
    // this UUID is new for this lineage, never pending or terminal in another custodian.
    internal Result Preview(Terms t,long logicalTick,bool alreadyAuthorized) => Check(t,logicalTick,alreadyAuthorized,false);
    internal Result TryLoad(Terms t,long logicalTick,bool alreadyAuthorized) => Check(t,logicalTick,alreadyAuthorized,true);
    Result Check(Terms t,long logicalTick,bool consentAndClaimWereIndependentlyVerified,bool commit)
    {
       Result Stop(Outcome x)=>new(x,null);
       var w=world;
       var a=t.Business;
       var quote=t.TaggedOffer;
       if(!consentAndClaimWereIndependentlyVerified||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          w.Players.Seats[0].Held is not null||w.SystemOf<PopulationSystem>()?.Data is not {} p||
          w.ActiveZones is not {} active||t.AcceptedLogicalTick<0||logicalTick<t.AcceptedLogicalTick||
          t.PickupExpiryLogicalTick<=logicalTick||t.PickupExpiryLogicalTick-t.AcceptedLogicalTick>100_000||
          completed.Contains(quote.Order)||
          string.IsNullOrWhiteSpace(a.ExactSaveFolder)||!Path.IsPathFullyQualified(a.ExactSaveFolder)||
          !string.Equals(a.ExactSaveFolder,w.Start.SaveFolder,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
          a.Business!=quote.Business||a.Lineage!=quote.Lineage||a.Counter!=quote.Counter||a.Owner!=quote.Owner||
          a.Warehouses is not {Count:>0 and <=64} authorized||
          authorized.Distinct(StringComparer.Ordinal).Count()!=authorized.Count||
          !authorized.Contains(t.Warehouse,StringComparer.Ordinal)||
          !PlainGoodsIdentity.Eligible(t.QuotedUnmarkedVariant)||!string.IsNullOrEmpty(t.QuotedUnmarkedVariant.TagOf(Marker))||
          t.QuotedUnmarkedVariant.Record!=quote.Record||
          w.Buildings.Find(t.Warehouse) is not {Complete:true,Destroyed:false} depot||
          p.FactionId(depot.Owner)!=a.Owner||!active.Contains(depot.Zone)||
          w.Machines.Find(t.Warehouse) is not {Data.IsStorage:true,ShopStock:false,Storage:{} source})return Stop(Outcome.Invalid);
       var nativeShop=w.Squads.All.Where(x=>x.Shop?.Building==a.Counter).Take(2).ToArray();
       var buyer=w.LastingIds.Find(new(quote.Buyer));var seller=w.LastingIds.Find(new(quote.Seller));
       var porter=w.LastingIds.Find(new(t.AssignedPorter));
       if(nativeShop.Length!=1||nativeShop[0].Leader!=seller||nativeShop[0].Faction!=depot.Owner||
          buyer.IsNone||seller.IsNone||porter.IsNone||!w.Characters.IsAlive(buyer)||!w.Characters.IsAlive(seller)||!w.Characters.IsAlive(porter)||
          !w.Characters.TryResolveNext(buyer,out var b)||!w.Characters.TryResolveNext(seller,out var s)||
          !w.Characters.TryResolveNext(porter,out var c)||w.Characters.Cold(b) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false}} buyerState||
          buyerState.LastingId.Value!=quote.Buyer||w.Characters.Cold(s) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} sellerState||
          sellerState.LastingId.Value!=quote.Seller||sellerState.Faction!=depot.Owner||
          w.Characters.Cold(c) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} receiver} carrier||
          carrier.LastingId.Value!=t.AssignedPorter||carrier.Faction!=depot.Owner||carrier.IsImprisoned||
          carrier.InCombat||carrier.Fleeing||!carrier.Carrying.IsNone||!carrier.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,c)||
          !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[b].Position.X,w.Characters.Next[b].Position.Z))||
          !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[s].Position.X,w.Characters.Next[s].Position.Z))||
          !NativeCustodyScan.CanEnterUnguardedPorterInventory(p,carrier,t.QuotedUnmarkedVariant)||
          ReferenceEquals(receiver,source)||ReferenceEquals(receiver.Backpack?.Contents,source)||
          w.Squads.All.Where(x=>x.Shop is not null).Any(x=>ReferenceEquals(x.Shop!.Stock,source)||
            x.Shop.Containers.Any(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,source))))return Stop(Outcome.Invalid);
       var from=w.Characters.Next[c].Position;
       if(!active.Contains(WorldLayout.ZoneOf(from.X,from.Z))||Vector3.DistanceSquared(from,depot.Position)>55*55||
          MathF.Abs(from.Y-depot.Position.Y)>18||
          !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(depot.Position,8),StringComparison.Ordinal))
            return Stop(Outcome.AwaitingContact);
       var key=quote.Order.ToString("N");
       var navSample=t.QuotedUnmarkedVariant.Copy();
       navSample.SetTag(Marker,key);
       if(PreparedNativeCarriedSettlement.Variant(navSample)!=quote.Variant)return Stop(Outcome.Invalid);
       var recorded=new CarriedCheckoutEnvelope.Snapshot(CarriedCheckoutEnvelope.Version,quote,t.AssignedPorter,key,0,logicalTick,
                  CarriedCheckoutEnvelope.Stage.InTransit,null,new(depot.Id,depot.Record,quote.Owner,depot.TownSiteIndex));
       if(CarriedCheckoutEnvelope.Encode(recorded) is null||NativeCustodyScan.OtherLive(w,Marker,key))return Stop(Outcome.Invalid);
       long Stock(Inventory g)=>g.Items.Where(x=>string.IsNullOrEmpty(x.TagOf(Marker))&&
          PlainGoodsIdentity.CanCompare(t.QuotedUnmarkedVariant,x)).Sum(x=>(long)x.Quantity);
       long initial=Stock(source);
       if(initial<quote.Units)return Stop(Outcome.NoStock);
       bool Load(Inventory f,Inventory to){
          int todo=quote.Units;
          foreach(var i in f.Items.Where(x=>string.IsNullOrEmpty(x.TagOf(Marker))&&
                     PlainGoodsIdentity.CanCompare(t.QuotedUnmarkedVariant,x)).ToArray()){
             int count=Math.Min(todo,i.Quantity);
             var marked=i.WithQuantity(count);marked.SetTag(Marker,key);
             if(!to.Add(marked))return false;
             if(count==i.Quantity)f.Remove(i);else i.Quantity-=count;
             todo-=count;if(todo==0)break;
          }
          var check=to.All().Where(i=>i.TagOf(Marker)==key).ToArray();
          return todo==0&&Stock(f)==initial-quote.Units&&check.Sum(i=>(long)i.Quantity)==quote.Units&&
                   check.All(i=>PreparedNativeCarriedSettlement.Variant(i)==quote.Variant);
       }
       if(!Load(source.Copy(),receiver.Copy()))return Stop(Outcome.NoCapacity);
       if(!commit)return new(Outcome.Prepared,recorded);
       var sourceBefore=source.Copy();var receiverBefore=receiver.Copy();
       bool changed=false;
       try{
          if(!Load(source,receiver))return Stop(Outcome.NoCapacity);
          changed=true;
          completed.Add(quote.Order);
          w.Machines.Touch();
          return new(Outcome.Reserved,recorded);
       }catch(InvalidOperationException){return Stop(Outcome.NoCapacity);}
       finally{
          if(!changed){
             source.Items.Clear();source.Items.AddRange(sourceBefore.Items);
             receiver.Items.Clear();receiver.Items.AddRange(receiverBefore.Items);
          }
       }
    }
}
