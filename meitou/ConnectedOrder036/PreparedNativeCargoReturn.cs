using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only returns a checked unpaid lot to its approved, actually reached native warehouse.
/// Does not move the actor, refund, buy, call restock, or synthesize missing goods.
internal sealed class PreparedNativeCargoReturn
{
    internal enum Outcome { Returned, Refused, AwaitingContact, NoCapacity, Reconcile, Prepared }
    internal sealed record Receipt(Guid Order,string Lineage,string OriginalSite,ulong Carrier,string Record,int Units,long LogicalTick);
    internal sealed record Answer(Outcome Status,Receipt? Result=null,CarriedCheckoutEnvelope.Snapshot? Final=null);
    readonly System.Collections.Generic.HashSet<Guid> completed=[];
    internal Answer Preview(World w,PreparedNativeCarriedSettlement.Authority authority,string originalWarehouse,
          CarriedCheckoutEnvelope.Offer expected,ReadOnlyMemory<byte> exactPendingBody,long logicalTick,
          bool independentlyAuthorizedUnpaidReturnWithSamePhysicalClaim) =>
          Check(w,authority,originalWarehouse,expected,exactPendingBody,logicalTick,independentlyAuthorizedUnpaidReturnWithSamePhysicalClaim,false);
    internal Answer TryReturn(World w,PreparedNativeCarriedSettlement.Authority authority,string originalWarehouse,
          CarriedCheckoutEnvelope.Offer expected,ReadOnlyMemory<byte> exactPendingBody,long logicalTick,
          bool independentlyAuthorizedUnpaidReturnWithSamePhysicalClaim) =>
          Check(w,authority,originalWarehouse,expected,exactPendingBody,logicalTick,independentlyAuthorizedUnpaidReturnWithSamePhysicalClaim,true);
    Answer Check(World w,PreparedNativeCarriedSettlement.Authority authority,string originalWarehouse,
          CarriedCheckoutEnvelope.Offer expected,ReadOnlyMemory<byte> exactPendingBody,long logicalTick,
          bool independentlyAuthorizedUnpaidReturnWithSamePhysicalClaim,bool commit)
    {
       Answer Stop(Outcome x)=>new(x);
       if(!independentlyAuthorizedUnpaidReturnWithSamePhysicalClaim||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          w.Players.Seats[0].Held is not null||w.ActiveZones is not {} active||
          w.SystemOf<PopulationSystem>()?.Data is not {} p||
          string.IsNullOrWhiteSpace(authority.ExactSaveFolder)||!Path.IsPathFullyQualified(authority.ExactSaveFolder)||
          !string.Equals(w.Start.SaveFolder,authority.ExactSaveFolder,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
          authority.Lineage!=expected.Lineage||authority.Business!=expected.Business||authority.Counter!=expected.Counter||authority.Owner!=expected.Owner||
          authority.Warehouses is not {Count:>0 and <=64} places||places.Distinct(StringComparer.Ordinal).Count()!=places.Count||
          !places.Contains(originalWarehouse,StringComparer.Ordinal)||
          CarriedCheckoutEnvelope.Decode(exactPendingBody,expected) is not {Status:CarriedCheckoutEnvelope.Stage.InTransit} pending||
          pending.Origin is not {} origin||origin.Site!=originalWarehouse||origin.Owner!=expected.Owner||
          logicalTick<pending.Tick||completed.Contains(expected.Order)||
          w.Buildings.Find(originalWarehouse) is not {Complete:true,Destroyed:false} site||
          p.FactionId(site.Owner)!=origin.Owner||site.Record!=origin.Record||site.TownSiteIndex!=origin.Town||!active.Contains(site.Zone)||
          w.Machines.Find(originalWarehouse) is not {Data.IsStorage:true,ShopStock:false,Storage:{} store})return Stop(Outcome.Refused);
       var worker=w.LastingIds.Find(new(pending.Carrier));
       if(worker.IsNone||!w.Characters.TryResolveNext(worker,out int slot)||!w.Characters.IsAlive(worker)||
          w.Characters.Cold(slot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag} holder||
          holder.LastingId.Value!=pending.Carrier||holder.Faction!=site.Owner||
          holder.InCombat||holder.Fleeing||holder.IsImprisoned||!holder.Carrying.IsNone||!holder.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,slot)||
          ReferenceEquals(bag,store)||ReferenceEquals(bag.Backpack?.Contents,store)||
          w.Squads.All.Where(x=>x.Shop is not null).Any(x=>ReferenceEquals(x.Shop!.Stock,store)||
             x.Shop.Containers.Any(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,store))))return Stop(Outcome.Refused);
       Vector3 from=w.Characters.Next[slot].Position,to=site.Position;
       if(Vector3.DistanceSquared(from,to)>55*55||MathF.Abs(from.Y-to.Y)>18||
          !active.Contains(WorldLayout.ZoneOf(from.X,from.Z))||
          !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(to,8),StringComparison.Ordinal))
            return Stop(Outcome.AwaitingContact);
       const string ns=PreparedNativeCarriedSettlement.CustodyNamespace;
       var current=bag.All().Where(x=>x.TagOf(ns)==pending.Tag).ToArray();
       if(current.Sum(x=>(long)x.Quantity)!=expected.Units||
          current.Any(x=>x.Record!=expected.Record||!w.Machines.Find(originalWarehouse)!.Data.TakesByHand(x.Record,x.Type)||
               PreparedNativeCarriedSettlement.Variant(x)!=expected.Variant)||
          store.All().Any(x=>x.TagOf(ns)==pending.Tag)||NativeCustodyScan.OtherLive(w,ns,pending.Tag,slot))return Stop(Outcome.Refused);
       var receipt=new Receipt(expected.Order,expected.Lineage,originalWarehouse,pending.Carrier,expected.Record,expected.Units,logicalTick);
       var final=CarriedCheckoutEnvelope.CloseReturned(pending,new(origin,pending.Carrier,logicalTick,expected.Units));
       if(final is null||CarriedCheckoutEnvelope.Encode(final) is null)return Stop(Outcome.Refused);
       if(!commit)
          return ExactCargoTransfer.Preview(bag,store,ns,pending.Tag,expected.Units)==ExactCargoTransfer.Result.Prepared
             ? new(Outcome.Prepared,receipt,final):Stop(Outcome.NoCapacity);
       var moved=ExactCargoTransfer.Try(bag,store,ns,pending.Tag,expected.Units);
       if(moved!=ExactCargoTransfer.Result.Moved)
          return Stop(moved==ExactCargoTransfer.Result.Diverged?Outcome.Reconcile:Outcome.NoCapacity);
       foreach(var i in store.All().Where(x=>x.TagOf(ns)==pending.Tag))i.SetTag(ns,"");
       completed.Add(expected.Order);
       w.Machines.Touch();
       return new(Outcome.Returned,receipt,final);
    }
}
