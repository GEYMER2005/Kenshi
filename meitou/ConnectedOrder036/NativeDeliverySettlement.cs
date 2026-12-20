using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Completes one exact marked consignment, not a quote or an arrival flag.
/// Called serially at physical contact. No repurchase, fallback SKU or
/// automatic resume on unknown saved state.
internal sealed class NativeDeliverySettlement
{
    internal sealed record Terms(Guid Order,string Counter,string Owner,string Record,string MarkNamespace,string Mark,
        ulong Seller,ulong Buyer,ulong Carrier,int Units,long UnitPrice);
    internal sealed record Paid(Terms Sale,long Tick,long BuyerBefore,long BuyerAfter,long SellerBefore,long SellerAfter);
    readonly Dictionary<Guid,Paid> completed=new();
    internal IReadOnlyList<Paid> Receipts=>completed.Values.ToArray();
    internal enum Outcome { Paid, Refused, AwaitingContact, NoFunds, NoCapacity, AlreadyPaid, Prepared }

    static bool Valid(Terms t)=>t.Order!=Guid.Empty&&!string.IsNullOrWhiteSpace(t.Counter)&&
        !string.IsNullOrWhiteSpace(t.Owner)&&!string.IsNullOrWhiteSpace(t.Record)&&
        !string.IsNullOrWhiteSpace(t.MarkNamespace)&&!string.IsNullOrWhiteSpace(t.Mark)&&
        t.Seller!=0&&t.Buyer!=0&&t.Carrier!=0&&t.Seller!=t.Buyer&&t.Carrier!=t.Seller&&t.Carrier!=t.Buyer&&
        t.Units is >=1 and <=4096&&t.UnitPrice is >=1 and <=1000000;

    internal bool Remember(Paid bill)
    {
       var t=bill.Sale;
       if(!Valid(t)||bill.Tick<0||completed.ContainsKey(t.Order))return false;
       long cost=t.Units*t.UnitPrice;
       if(bill.BuyerBefore<cost||bill.SellerBefore<0||bill.SellerBefore>long.MaxValue-cost||
          bill.BuyerAfter!=bill.BuyerBefore-cost||bill.SellerAfter!=bill.SellerBefore+cost)return false;
       completed.Add(t.Order,bill);
       return true;
    }

    internal Outcome Preview(World w,Terms t) => Check(w,t,out _,false);
    internal Outcome Deliver(World w,Terms t,out Paid? bill) => Check(w,t,out bill,true);
    Outcome Check(World w,Terms t,out Paid? bill,bool commit)
    {
       bill=null;
       if(!Valid(t)||w.Settings.Server is not null||w.Players.Seats.Count!=1||
          w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} zones||
          p.Items.Info(t.Record) is null)return Outcome.Refused;
       if(completed.TryGetValue(t.Order,out var previous))
       {
          if(previous.Sale!=t)return Outcome.Refused;
          bill=previous;return Outcome.AlreadyPaid;
       }
       var buyer=w.LastingIds.Find(new(t.Buyer));var seller=w.LastingIds.Find(new(t.Seller));var carrier=w.LastingIds.Find(new(t.Carrier));
       if(buyer.IsNone||seller.IsNone||carrier.IsNone||
          !w.Characters.TryResolveNext(buyer,out int bi)||!w.Characters.TryResolveNext(carrier,out int ci)||
          !w.Characters.TryResolveNext(seller,out int si)||
          !w.Characters.IsAlive(buyer)||!w.Characters.IsAlive(carrier)||!w.Characters.IsAlive(seller)||
          w.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag}||
          w.Characters.Cold(ci) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} carry} cc||
          w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false}} sellerIdentity||
          cc.InCombat||cc.Fleeing||cc.IsImprisoned||!cc.Carrying.IsNone||!cc.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,ci)||
          p.FactionId(cc.Faction)!=t.Owner||cc.Faction!=sellerIdentity.Faction||
          w.Squads.Find(sellerIdentity.SquadId) is not {} payee||payee.Leader!=seller||payee.Shop?.Building!=t.Counter||payee.Faction!=cc.Faction)
           return Outcome.Refused;
       var b=w.Characters.Next[bi].Position;
       var c=w.Characters.Next[ci].Position;
       if(!zones.Contains(WorldLayout.ZoneOf(b.X,b.Z))||!zones.Contains(WorldLayout.ZoneOf(c.X,c.Z))||
          MathF.Abs(b.Y-c.Y)>22||Vector3.DistanceSquared(b,c)>55*55)return Outcome.AwaitingContact;
       long price=t.Units*t.UnitPrice;
       if(w.Player.Money<price||payee.Money<0||payee.Money>long.MaxValue-price)return Outcome.NoFunds;
       var actual=carry.All().Where(i=>i.TagOf(t.MarkNamespace)==t.Mark).ToArray();
       if(actual.Length==0||actual.Sum(i=>(long)i.Quantity)!=t.Units||actual.Any(i=>i.Record!=t.Record)||
          bag.All().Any(i=>i.TagOf(t.MarkNamespace)==t.Mark))return Outcome.Refused;
       if(!commit)return ExactCargoTransfer.Try(carry.Copy(),bag.Copy(),t.MarkNamespace,t.Mark,t.Units)==ExactCargoTransfer.Result.Moved?Outcome.Prepared:Outcome.NoCapacity;
       var preCarry=carry.Copy();var preBuyer=bag.Copy();
       if(ExactCargoTransfer.Try(carry,bag,t.MarkNamespace,t.Mark,t.Units)!=ExactCargoTransfer.Result.Moved)return Outcome.NoCapacity;
       var delivered=bag.All().Where(i=>i.TagOf(t.MarkNamespace)==t.Mark).ToArray();
       if(delivered.Sum(i=>(long)i.Quantity)!=t.Units||delivered.Any(i=>i.Record!=t.Record)||
          carry.All().Any(i=>i.TagOf(t.MarkNamespace)==t.Mark))
       {
          carry.Items.Clear();carry.Items.AddRange(preCarry.Items);
          bag.Items.Clear();bag.Items.AddRange(preBuyer.Items);
          return Outcome.Refused;
       }
       var result=new Paid(t,w.Tick,w.Player.Money,w.Player.Money-price,payee.Money,payee.Money+price);
       foreach(var i in delivered)i.SetTag(t.MarkNamespace,"");
       completed.Add(t.Order,result);
       w.Player.Money=result.BuyerAfter;payee.Money=result.SellerAfter;
       bill=result;
       return Outcome.Paid;
    }
}
