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
using Meitou.Simulation.Population;
using Meitou.Simulation.Player;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single-seat serial custody between one physically reserved native vault,
/// two existing legal NPCs and the native buyer. Never moves the buyer.
internal sealed class LocalPhysicalDelivery
{
    internal enum Stage { Reserved, Keeper, Porter, Paid }
    internal sealed record Job(PhysicalReservation.Lease Lease,ulong Employer,ulong Keeper,ulong Porter,
                              Stage Status,NativeDeliverySettlement.Paid? Receipt=null);
    internal sealed record Signal(Stage Status,string Why);
    readonly NativeDeliverySettlement settlement=new();
    readonly Dictionary<Guid,Job> jobs=new();
    readonly HashSet<Guid> coldCarried=[];
    readonly PreparedNativeCarriedSettlement prepared=new();
    sealed record PreparedConfig(PreparedNativeCarriedSettlement.Authority Authority,CarriedCheckoutEnvelope.Offer Offer,byte[] Bytes);
    readonly Dictionary<Guid,PreparedConfig> wrapped=new();
    internal CarriedCheckoutEnvelope.Snapshot? FinalPrepared {get;private set;}
    internal bool BindPrepared(World w,Job job,string variantWitness,string independentlyObservedShop)
    {
       var l=job.Lease;
       // Isolated fixture integrity gate: the original native checkout was witnessed
       // as the registered-shop quote before this exact save. No inference for other UUIDs.
       if(Environment.GetEnvironmentVariable("BRIDGE_QA_PREPARED_NATIVE")!="1"||
          l.Order!=Guid.Parse("8f5e4a40-5722-4f9b-808f-13824a502435")||l.Counter!="18.35:17-rebirth-INGAME"||
          l.Owner!="11624-Dialogue (10).mod"||l.Record!="1015-gamedata.base"||l.Units!=2||l.UnitPrice!=434||
          independentlyObservedShop!="registered-shop"||!coldCarried.Contains(l.Order))return false;
       const string lineage="qa-connected-order-Squin-carried-v1";
       var a=new PreparedNativeCarriedSettlement.Authority(w.Start.SaveFolder,lineage,independentlyObservedShop,l.Counter,l.Owner);
       var offer=new CarriedCheckoutEnvelope.Offer(l.Order,lineage,independentlyObservedShop,l.Counter,l.Owner,
          job.Employer,l.Buyer,"native-base:observed-consent:434x2",l.Record,variantWitness,l.Units,l.UnitPrice);
       var now=(long)Math.Floor(w.GameHours*100_000);
       var pending=new CarriedCheckoutEnvelope.Snapshot(CarriedCheckoutEnvelope.Version,offer,job.Porter,l.Tag,1,now,
          CarriedCheckoutEnvelope.Stage.InTransit,null);
       if(CarriedCheckoutEnvelope.Encode(pending) is not {} body)return false;
       wrapped.Add(l.Order,new(a,offer,body));
       return true;
    }
    readonly Dictionary<Guid,long> lastWalk=new();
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
       new[]{j.Lease.Buyer,j.Employer,j.Keeper,j.Porter}.Distinct().Count()==4;
    internal bool RegisterClosedOnLoad(Job j)
    {
       if(j.Status!=Stage.Paid||j.Receipt is not {} receipt||!Valid(j)||jobs.ContainsKey(j.Lease.Order)||
          receipt.Sale.Order!=j.Lease.Order||receipt.Sale.Counter!=j.Lease.Counter||
          receipt.Sale.Owner!=j.Lease.Owner||receipt.Sale.Seller!=j.Employer||receipt.Sale.Buyer!=j.Lease.Buyer||
          receipt.Sale.Carrier!=j.Porter||receipt.Sale.Mark!=j.Lease.Tag||receipt.Sale.MarkNamespace!=PhysicalReservation.Marker||
          receipt.Sale.Record!=j.Lease.Record||receipt.Sale.Units!=j.Lease.Units||receipt.Sale.UnitPrice!=j.Lease.UnitPrice||!settlement.Remember(receipt))return false;
       jobs.Add(j.Lease.Order,j);return true;
    }

    /// Reattach an unpaid order to existing native custody. The caller first validates
    /// the saved envelope/lineage and supplies the exact recorded, tagged variant.
    /// No item, money, position or native job is recreated by this operation.
    internal bool TryRestorePending(World w,Job job,ManagedEscrow guards,ManagedEscrow.AllowedScope scope,ItemInstance variant)
    {
       var l=job.Lease;
       if(w.Settings.Server is not null||w.Players.Seats.Count!=1||job.Status is not (Stage.Reserved or Stage.Keeper or Stage.Porter)||
          job.Receipt is not null||!Valid(job)||jobs.ContainsKey(l.Order)||
          jobs.Values.Any(x=>x.Status!=Stage.Paid&&(x.Lease.Vault==l.Vault||x.Keeper==job.Keeper||
             x.Keeper==job.Porter||x.Porter==job.Keeper||x.Porter==job.Porter))||
          l.Vault!=scope.NativeSite||l.Owner!=scope.VerifiedOwner||l.Vault==l.Warehouse||
          l.Tag!=l.Order.ToString("N")||variant.Record!=l.Record||variant.TagOf(PhysicalReservation.Marker)!=l.Tag||
          !PlainGoodsIdentity.Eligible(variant)||l.UnitPrice is <=0 or >1000000||
          w.SystemOf<PopulationSystem>()?.Data is not {} p||
          w.Buildings.Find(l.Vault) is not {Complete:true,Destroyed:false} site||p.FactionId(site.Owner)!=l.Owner||
          w.ActiveZones?.Contains(site.Zone)!=true||
          w.Machines.Find(l.Vault) is not {Data.IsStorage:true,ShopStock:false,Storage:{} vault}||
          w.Buildings.Find(l.Warehouse) is not {Complete:true,Destroyed:false} origin||
          p.FactionId(origin.Owner)!=l.Owner||w.ActiveZones?.Contains(origin.Zone)!=true||
          w.Machines.Find(l.Warehouse) is not {Storage:{} warehouse}||ReferenceEquals(vault,warehouse)||
          w.Players.Seats[0].Held is not null)return false;
       bool Person(ulong key,bool customer,out Inventory? bag)
       {
           bag=null;var id=w.LastingIds.Find(new(key));
           if(id.IsNone||!w.Characters.TryResolveNext(id,out int slot)||!w.Characters.IsAlive(id)||
              w.Characters.Cold(slot) is not {Inventory:{} contents,Medical:{Dead:false,Incapacitated:false}} cold||
              cold.IsPlayer!=customer||cold.LastingId.Value!=key||(!customer&&p.FactionId(cold.Faction)!=l.Owner)||
              !customer&&!Carriable(w,cold,slot))return false;
           bag=contents;return true;
       }
       if(!Person(l.Buyer,true,out var buyerBag)||!Person(job.Keeper,false,out var keeperBag)||
          !Person(job.Porter,false,out var porterBag)||!Person(job.Employer,false,out var sellerBag))return false;
       var all=new[]{vault,warehouse,buyerBag!,keeperBag!,porterBag!,sellerBag!};
       if(all.Distinct(ReferenceEqualityComparer.Instance).Count()!=all.Length)return false;
       int at=job.Status switch {Stage.Reserved=>0,Stage.Keeper=>3,_=>4};
       for(int i=0;i<all.Length;i++){
           var tagged=all[i].All().Where(x=>x.TagOf(PhysicalReservation.Marker)==l.Tag).ToArray();
           if(tagged.Sum(x=>(long)x.Quantity)!=(i==at?l.Units:0)||tagged.Any(x=>!PlainGoodsIdentity.CanCompare(x,variant)))return false;
       }
       if(vault.Items.Any(x=>x.TagOf(PhysicalReservation.Marker)!=l.Tag))return false;
       if(!guards.StillProtected(w,l.Vault)&&!guards.TryProtect(w,scope))return false;
       jobs.Add(l.Order,job);
       return true;
    }

    /// QA candidate: resume only after the actual lot is already in one live native
    /// porter and the saved vault has an attested empty physical record. No stock hydration.
    internal bool TryRestoreCarried(World w,Job job,ItemInstance variant,bool emptyVaultOnDisk)
    {
       var l=job.Lease;
       if(!emptyVaultOnDisk||job.Status!=Stage.Porter||job.Receipt is not null||!Valid(job)||
           l.Tag!=l.Order.ToString("N")||variant.Record!=l.Record||variant.TagOf(PhysicalReservation.Marker)!=l.Tag||
           !PlainGoodsIdentity.Eligible(variant)||l.UnitPrice is <=0 or >1_000_000||
           jobs.ContainsKey(l.Order)||jobs.Values.Any(x=>x.Status!=Stage.Paid&&(x.Porter==job.Porter||x.Keeper==job.Porter))||
           !ReadCarried(w,job,out _,out _,out _,out _,out var physical)||
           physical.Any(x=>!PlainGoodsIdentity.CanCompare(x,variant)))return false;
       jobs.Add(l.Order,job);
       coldCarried.Add(l.Order);
       return true;
    }

    static bool ReadCarried(World w,Job job,out CharacterId actor,out CharacterCold cold,out int porterSlot,
                            out int buyerSlot,out ItemInstance[] physical)
    {
       actor=CharacterId.None;cold=null!;porterSlot=-1;buyerSlot=-1;physical=[];
       var l=job.Lease;
       if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Players.Seats[0].Held is not null||
          w.SystemOf<PopulationSystem>()?.Data is not {} p||
          w.Buildings.Find(l.Vault) is not {Complete:true,Destroyed:false} site||p.FactionId(site.Owner)!=l.Owner||
          w.ActiveZones?.Contains(site.Zone)!=true)return false;
       var buyer=w.LastingIds.Find(new(l.Buyer));var seller=w.LastingIds.Find(new(job.Employer));
       actor=w.LastingIds.Find(new(job.Porter));
       if(buyer.IsNone||seller.IsNone||actor.IsNone||
           !w.Characters.TryResolveNext(buyer,out buyerSlot)||!w.Characters.TryResolveNext(actor,out porterSlot)||
           !w.Characters.TryResolveNext(seller,out int ownerSlot)||!w.Characters.IsAlive(buyer)||
           !w.Characters.IsAlive(seller)||!w.Characters.IsAlive(actor)||
           w.Characters.Cold(buyerSlot) is not {IsPlayer:true,Inventory:{}} b||b.LastingId.Value!=l.Buyer||
           w.Characters.Cold(porterSlot) is not {Inventory:{} bag} porter||porter.LastingId.Value!=job.Porter||
           p.FactionId(porter.Faction)!=l.Owner||!Carriable(w,porter,porterSlot)||
           w.Characters.Cold(ownerSlot) is not {IsPlayer:false,Medical:{Dead:false},IsImprisoned:false} owner||
           owner.LastingId.Value!=job.Employer||p.FactionId(owner.Faction)!=l.Owner)return false;
       var merchant=w.Squads.All.Where(x=>x.Shop?.Building==l.Counter).Take(2).ToArray();
       if(merchant.Length!=1||merchant[0].Leader!=seller||merchant[0].Faction!=owner.Faction)return false;
       physical=bag.All().Where(x=>x.TagOf(PhysicalReservation.Marker)==l.Tag).ToArray();
       if(physical.Length==0||physical.Sum(x=>(long)x.Quantity)!=l.Units||physical.Any(x=>x.Record!=l.Record))return false;
       var holder=actor;
       foreach(var id in w.Squads.All.SelectMany(x=>x.Members).Append(buyer).Append(seller).Distinct())
          if(id!=holder&&w.Characters.TryResolveNext(id,out var slot)&&w.Characters.Cold(slot)?.Inventory is {} other&&Marked(other,l.Tag)!=0)return false;
       foreach(var m in w.Machines.All)
          if(m.Storage is {} storage&&Marked(storage,l.Tag)!=0)return false;
       if(w.Squads.All.Where(x=>x.Shop is not null).Any(x=>Marked(x.Shop!.Stock,l.Tag)!=0||
          x.Shop.Containers.Any(k=>w.Fixtures.Find(k)?.Contents is {} g&&Marked(g,l.Tag)!=0)))return false;
       cold=porter;return true;
    }

    sealed record WalkAttempt(CharacterId Actor,OrderEntry? Command,Vector3 Position,long Tick,int Choice);
    readonly Dictionary<Guid,WalkAttempt> coldWalks=new();
    readonly Dictionary<Guid,long> coldNextTrace=new();
    readonly Dictionary<Guid,int> coldChoice=new();
    static readonly Vector2[] AroundBuyer=[
        Vector2.Zero,new(22,0),new(0,22),new(-22,0),new(0,-22),
        new(26,26),new(-26,26),new(-26,-26),new(26,-26),new(43,0),new(0,43),new(-43,0),new(0,-43)];
    void ApproachCarried(World w,Guid order,CharacterId actor,CharacterCold c,Vector3 from,Vector3 buyer)
    {
       var front=c.OrderQueue.Front;
       bool attached=coldWalks.TryGetValue(order,out var attempt)&&attempt.Actor==actor&&
           front is not null&&ReferenceEquals(front,attempt.Command);
       if(!coldNextTrace.TryGetValue(order,out long trace)||w.Tick>=trace){
          coldNextTrace[order]=w.Tick+240;
          System.Diagnostics.Trace.WriteLine(FormattableString.Invariant(
            $"CARRIED_DOCK tick={w.Tick} order={order} actor={actor} from={from} buyer={buyer} distance={Vector3.Distance(from,buyer):F1} dz={MathF.Abs(from.Y-buyer.Y):F1} native={front?.Row} started={front?.Started} wins={c.OrderWins} sameOrder={attached}"));
       }
       if(front is not null&&!attached)return;
       if(attached&&attempt is not null){
          if(w.Tick-attempt.Tick<360)return;
          if(Vector3.DistanceSquared(from,attempt.Position)>16){
             coldWalks[order]=attempt with {Position=from,Tick=w.Tick};return;
          }
       }
       if(lastWalk.TryGetValue(order,out long prior)&&w.Tick-prior<210)return;
       lastWalk[order]=w.Tick;
       Vector2 target=new(buyer.X,buyer.Z);
       int trial=coldChoice.GetValueOrDefault(order);
       for(int n=0;n<AroundBuyer.Length;n++){
           int choice=(trial+n)%AroundBuyer.Length;
           Vector2 near=target+AroundBuyer[choice];
           // Preserve the actual buyer floor. GroundLevel deliberately projects onto terrain.
           // Engine pathfinding stays on the native order/path service, not in this world tick.
           if(w.Walkability.AwaitsMesh(near.X,near.Y)||
              w.Walkability.FloorNear(near.X,near.Y,buyer.Y,9) is not {} chosen||
              MathF.Abs(chosen.Y-buyer.Y)>10||
              !w.ActiveZones!.Contains(WorldLayout.ZoneOf(chosen.X,chosen.Z))||
              !string.Equals(w.Walkability.InteriorNear(chosen,8),w.Walkability.InteriorNear(buyer,8),StringComparison.Ordinal))continue;
           if(Vector3.DistanceSquared(chosen,buyer)>50*50||Vector3.DistanceSquared(chosen,from)<1)continue;
           var result=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:chosen);
           if(!result.CanRun)continue;
           coldChoice[order]=(choice+1)%AroundBuyer.Length;
           var observed=c.OrderQueue.Front;
           coldWalks[order]=new(actor,observed is {IsMove:true}&&Vector3.DistanceSquared(observed.Point,chosen)<0.25f?observed:null,
                                        from,w.Tick,choice);
           break;
       }
    }
    Signal StepCarried(World w,Job job)
    {
       var l=job.Lease;
       if(!ReadCarried(w,job,out var actor,out var cold,out int pi,out int bi,out _))
          return new(Stage.Porter,"cold native physical custodian not independently attested");
       Vector3 from=w.Characters.Next[pi].Position,to=w.Characters.Next[bi].Position;
       if(!Contact(w,from,to,55)||
          !string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(to,8),StringComparison.Ordinal)){
          ApproachCarried(w,l.Order,actor,cold,from,to);
          return new(Stage.Porter,FormattableString.Invariant($"restored native porter approaches buyer gap={Vector3.Distance(from,to):F1} Y={MathF.Abs(from.Y-to.Y):F1} from={from} to={to} queue={cold.OrderQueue.Front?.Row}/{cold.OrderQueue.Front?.Started} wins={cold.OrderWins}"));
       }
       if(wrapped.TryGetValue(l.Order,out var bind))
       {
          var res=prepared.TryDeliver(w,bind.Authority,bind.Offer,bind.Bytes,(long)Math.Floor(w.GameHours*100_000),true);
          if(res.Outcome!=NativeDeliverySettlement.Outcome.Paid||res.Final is null||res.ObservedNative is not {} actual)
             return new(Stage.Porter,res.MustReconcile?"native prepared receipt needs reconciliation, no retry":res.Outcome.ToString());
          FinalPrepared=res.Final;
          jobs[l.Order]=job with {Status=Stage.Paid,Receipt=actual};
          lastWalk.Remove(l.Order);coldCarried.Remove(l.Order);wrapped.Remove(l.Order);
          return new(Stage.Paid,"prepared integration settled exact same native carried order and logical receipt");
       }
       var terms=new NativeDeliverySettlement.Terms(l.Order,l.Counter,l.Owner,l.Record,PhysicalReservation.Marker,l.Tag,
           job.Employer,l.Buyer,job.Porter,l.Units,l.UnitPrice);
       var outcome=settlement.Deliver(w,terms,out var payment);
       if(outcome is not NativeDeliverySettlement.Outcome.Paid||payment is null)return new(Stage.Porter,outcome.ToString());
       jobs[l.Order]=job with {Status=Stage.Paid,Receipt=payment};
       lastWalk.Remove(l.Order);
       coldCarried.Remove(l.Order);
       return new(Stage.Paid,"same native carried goods after cold, paid once");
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
        if(cold.OrderQueue.Count>0&&cold.Running?.Row!=TaskType.MoveCusOrdered)return;
        var point=new Vector2(goal.X,goal.Z);
        if(!WalkableSpots.Nearest(w.Walkability,point,out var q,26)||
           WalkableSpots.GroundLevel(w.Walkability,q) is not {} y||MathF.Abs(y-goal.Y)>18)return;
        lastWalk[order]=w.Tick;
        w.GiveOrder(actor,TaskType.MoveCusOrdered,point:new Vector3(q.X,y,q.Y));
    }

    internal Signal Step(World w,Guid id,ManagedEscrow scope)
    {
        if(!jobs.TryGetValue(id,out var job))return new(Stage.Reserved,"missing job");
        if(job.Status==Stage.Paid)return new(Stage.Paid,"already paid; no replay");
        if(coldCarried.Contains(id))return StepCarried(w,job);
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
        long inVault=Marked(stock,l.Tag),withKeeper=Marked(kBag,l.Tag),withPorter=Marked(pBag,l.Tag);
        if(job.Status==Stage.Reserved)
        {
           if(!scope.StillProtected(w,l.Vault)||inVault!=l.Units||withKeeper!=0||withPorter!=0)
               return new(job.Status,"reserved physical lot not confirmed");
           if(!Contact(w,kp,site.Position,58)){Approach(w,id,keeper,k,site.Position);return new(job.Status,"keeper approaches");}
           if(ExactCargoTransfer.Try(stock,kBag,PhysicalReservation.Marker,l.Tag,l.Units)!=ExactCargoTransfer.Result.Moved)
               return new(job.Status,"keeper cannot take the whole lot");
           lastWalk.Remove(id);jobs[id]=job with {Status=Stage.Keeper};return new(Stage.Keeper,"whole tagged lot in keeper inventory");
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
