using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single-seat serial custody between one physically reserved native vault,
/// two existing legal NPCs and the native buyer. Never moves the buyer.
internal sealed class LocalPhysicalDelivery(Action<string>? navigationTrace=null)
{
    internal enum Stage { Reserved, Keeper, Porter, Paid }
    internal sealed record Job(PhysicalReservation.Lease Lease,ulong Employer,ulong Keeper,ulong Porter,
                              Stage Status,NativeDeliverySettlement.Paid? Receipt=null,bool DirectPorter=false);
    internal sealed record Signal(Stage Status,string Why);
    readonly NativeDeliverySettlement settlement=new();
    readonly Dictionary<Guid,Job> jobs=new();
    readonly Dictionary<Guid,long> lastWalk=new();
    readonly Dictionary<Guid,(CharacterId Actor,OrderEntry Entry)> testedMoves=new();
    internal bool OwnCurrentMove(Guid order,CharacterId actor,CharacterCold? cold)=>
       cold is {OrderWins:true,OrderMove:true,Running:{Row:TaskType.MoveCusOrdered}}&&
       cold.OrderQueue.Front is { IsMove:true, Started:true } front&&
       testedMoves.TryGetValue(order,out var issued)&&actor==issued.Actor&&ReferenceEquals(issued.Entry,front);
    internal IReadOnlyList<Job> Jobs=>jobs.Values.ToArray();
    internal bool Add(Job job)
    {
        if(job.Status!=Stage.Reserved||job.Receipt is not null||!Valid(job)||jobs.ContainsKey(job.Lease.Order)||
           jobs.Values.Any(x=>x.Status!=Stage.Paid&&(x.Lease.Vault==job.Lease.Vault||x.Keeper==job.Keeper||
              x.Keeper==job.Porter||x.Porter==job.Keeper||x.Porter==job.Porter)))return false;
        jobs.Add(job.Lease.Order,job);
        return true;
    }
    static bool Valid(Job j)=>j.Lease.Order!=Guid.Empty&&j.Lease.Units is >0 and <=4096&&
       !string.IsNullOrWhiteSpace(j.Lease.Record)&&j.Lease.Buyer>0&&j.Employer>0&&j.Keeper>0&&j.Porter>0&&
       (j.DirectPorter ? j.Keeper==j.Porter&&new[]{j.Lease.Buyer,j.Employer,j.Porter}.Distinct().Count()==3
                       : new[]{j.Lease.Buyer,j.Employer,j.Keeper,j.Porter}.Distinct().Count()==4);
    internal bool RegisterClosedOnLoad(Job j)
    {
       if(j.Status!=Stage.Paid||j.Receipt is not {} receipt||!Valid(j)||jobs.ContainsKey(j.Lease.Order)||
          receipt.Sale.Order!=j.Lease.Order||receipt.Sale.Counter!=j.Lease.Counter||
          receipt.Sale.Owner!=j.Lease.Owner||receipt.Sale.Seller!=j.Employer||receipt.Sale.Buyer!=j.Lease.Buyer||
          receipt.Sale.Carrier!=j.Porter||receipt.Sale.Mark!=j.Lease.Tag||receipt.Sale.MarkNamespace!=PhysicalReservation.Marker||
          receipt.Sale.Record!=j.Lease.Record||receipt.Sale.Units!=j.Lease.Units||receipt.Sale.UnitPrice!=j.Lease.UnitPrice||!settlement.Remember(receipt))return false;
       jobs.Add(j.Lease.Order,j);return true;
    }

    static long Marked(Inventory b,string key)=>b.All().Where(x=>x.TagOf(PhysicalReservation.Marker)==key).Sum(x=>(long)x.Quantity);
    static bool Carriable(World w,CharacterCold c,int slot)=>!c.IsPlayer&&!c.Fleeing&&!c.InCombat&&!c.IsImprisoned&&
       c.Medical is {Dead:false,Incapacitated:false}&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&!CarrySystem.Asleep(w.Characters,slot);

    static bool Contact(World w,Vector3 a,Vector3 b,float distance)
    {
       return w.ActiveZones is {} active&&active.Contains(WorldLayout.ZoneOf(a.X,a.Z))&&
          active.Contains(WorldLayout.ZoneOf(b.X,b.Z))&&MathF.Abs(a.Y-b.Y)<=22&&
          Vector3.DistanceSquared(a,b)<=distance*distance;
    }

    void Approach(World w,Guid order,CharacterId actor,CharacterCold cold,Vector3 goal)
    {
        if(lastWalk.TryGetValue(order,out long prior)&&w.Tick-prior<240)return;
        // Never interrupt an unrelated native managed order or mutate positions.
        // Let the engine finish its own active order; never replace progress with another queued move.
        if(cold.OrderQueue.Count>0)return;
        lastWalk[order]=w.Tick;
        if(!w.Characters.TryResolveNext(actor,out var ix))return;
        var at=w.Characters.Next[ix].Position;
        var point=new Vector2(goal.X,goal.Z);
        var offsets=new[]{Vector2.Zero,new Vector2(18,0),new Vector2(0,18),new Vector2(-18,0),new Vector2(0,-18),
                         new Vector2(21,21),new Vector2(-21,-21)};
        int attempted=0;
        foreach(var offset in offsets)
        {
           if(!WalkableSpots.Nearest(w.Walkability,point+offset,out var q,14)||
              WalkableSpots.GroundLevel(w.Walkability,q) is not {} y||MathF.Abs(y-goal.Y)>15||
              Vector2.DistanceSquared(q,point)>42*42||
              w.ActiveZones?.Contains(WorldLayout.ZoneOf(q.X,q.Y))!=true)continue;
           // Do not assume a nearest tile to a target is reachable from this carrier.
           var result=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:new Vector3(q.X,y,q.Y));
           attempted++;
           navigationTrace?.Invoke(FormattableString.Invariant($"NATIVE_ROUTE step={w.Tick} order={order} who={actor} distance={Vector3.Distance(at,goal):F1} goalY={goal.Y:F1} nativeY={y:F1} verdict={result}"));
           if(result.CanRun){
              if(cold.OrderQueue.Front is {IsMove:true} f&&Vector3.DistanceSquared(f.Point,new Vector3(q.X,y,q.Y))<0.25f)
                 testedMoves[order]=(actor,f);
              break;
           }
        }
        if(attempted==0)navigationTrace?.Invoke($"NATIVE_ROUTE step={w.Tick} order={order} who={actor} noScopedWalkableDock=True");
    }

    internal Signal Step(World w,Guid id,ManagedEscrow scope)
    {
        if(!jobs.TryGetValue(id,out var job))return new(Stage.Reserved,"missing job");
        if(job.Status==Stage.Paid)return new(Stage.Paid,"already paid; no replay");
        var l=job.Lease;
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||
           w.Buildings.Find(l.Vault)is not {Complete:true,Destroyed:false} site||
           p.FactionId(site.Owner)!=l.Owner||w.ActiveZones?.Contains(site.Zone)!=true||
           w.Machines.Find(l.Vault)is not {Storage:{},ShopStock:false} machine||machine.Storage is not {} stock)
           return new(job.Status,"authoritative vault not active");
        var keeper=w.LastingIds.Find(new(job.Keeper));var porter=w.LastingIds.Find(new(job.Porter));var buyer=w.LastingIds.Find(new(l.Buyer));
        if(keeper.IsNone||porter.IsNone||buyer.IsNone||
           !w.Characters.TryResolveNext(keeper,out int ki)||!w.Characters.TryResolveNext(porter,out int pi)||
           !w.Characters.TryResolveNext(buyer,out int bi)||!w.Characters.IsAlive(keeper)||!w.Characters.IsAlive(porter)||
           !w.Characters.IsAlive(buyer)||w.Characters.Cold(ki)is not {Inventory:{} kBag} k||p.FactionId(k.Faction)!=l.Owner||
           w.Characters.Cold(pi)is not {Inventory:{} pBag} carrier||carrier.Faction!=k.Faction||!Carriable(w,k,ki)||!Carriable(w,carrier,pi))
           return new(job.Status,"actor unavailable; do not replace or repurchase");
        Vector3 kp=w.Characters.Next[ki].Position,pp=w.Characters.Next[pi].Position,bp=w.Characters.Next[bi].Position;
        long inVault=Marked(stock,l.Tag),withKeeper=job.DirectPorter?0:Marked(kBag,l.Tag),withPorter=Marked(pBag,l.Tag);
        if(job.Status==Stage.Reserved)
        {
           if(!scope.StillProtected(w,l.Vault)||inVault!=l.Units||withKeeper!=0||withPorter!=0)
               return new(job.Status,"reserved physical lot not confirmed");
           if(!Contact(w,kp,site.Position,58)){Approach(w,id,keeper,k,site.Position);return new(job.Status,"keeper approaches");}
           if(ExactCargoTransfer.Try(stock,kBag,PhysicalReservation.Marker,l.Tag,l.Units)!=ExactCargoTransfer.Result.Moved)
               return new(job.Status,"keeper cannot take the whole lot");
           lastWalk.Remove(id);
           var after=job.DirectPorter?Stage.Porter:Stage.Keeper;
           jobs[id]=job with {Status=after};
           return new(after,job.DirectPorter?"whole tagged lot in the sole porter inventory":"whole tagged lot in keeper inventory");
        }
        if(job.Status==Stage.Keeper)
        {
           if(inVault!=0||withKeeper!=l.Units||withPorter!=0)
               return new(job.Status,"keeper custody mismatch");
           if(!Contact(w,kp,pp,55)){Approach(w,id,porter,carrier,kp);return new(job.Status,"porter approaches keeper");}
           if(ExactCargoTransfer.Try(kBag,pBag,PhysicalReservation.Marker,l.Tag,l.Units)!=ExactCargoTransfer.Result.Moved)
               return new(job.Status,"porter cannot take the whole lot");
           lastWalk.Remove(id);jobs[id]=job with {Status=Stage.Porter};return new(Stage.Porter,"whole tagged lot in porter inventory");
        }
        if(inVault!=0||withKeeper!=0||withPorter!=l.Units)return new(job.Status,"porter custody mismatch");
        if(!Contact(w,pp,bp,55)){Approach(w,id,porter,carrier,bp);return new(job.Status,"porter approaches unchanged buyer");}
        var actual=pBag.All().Where(i=>i.TagOf(PhysicalReservation.Marker)==l.Tag).Select(i=>i.Record).Distinct(StringComparer.Ordinal).ToArray();
        if(actual is not {Length:1}||actual[0]!=l.Record)return new(job.Status,"ambiguous actual lot");
        var terms=new NativeDeliverySettlement.Terms(l.Order,l.Counter,l.Owner,l.Record,PhysicalReservation.Marker,l.Tag,
           job.Employer,l.Buyer,job.Porter,l.Units,l.UnitPrice);
        var outcome=settlement.Deliver(w,terms,out var payment);
        if(outcome is not NativeDeliverySettlement.Outcome.Paid||payment is null)return new(job.Status,outcome.ToString());
        jobs[id]=job with {Status=Stage.Paid,Receipt=payment};
        scope.ReleaseEmpty(w,l.Vault);
        lastWalk.Remove(id);
        return new(Stage.Paid,"native physical handoff paid once");
    }
}
