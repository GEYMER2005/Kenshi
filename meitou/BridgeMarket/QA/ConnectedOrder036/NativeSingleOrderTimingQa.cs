using System;
using System.IO;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")is ("relay_alt_paid" or "relay_alt_paid_cold"))
       c.AddSystem("native-remainder-qa",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem,IModSaveData,IWorldReady
 {
   const string ShopSite="18.35:17-rebirth-INGAME",Custody="bridge-managed-alt-shipment";
   string Depot="",Sku="";
   const string QaLockerRecord="14394-Newwworld.mod";
   sealed record SavedLease(int Version,string Order,ulong Seller,ulong Buyer,int Units,long BuyerCats,long SellerCats,long BuyerGoods,long UnitPrice,string Shop,string Item,int Phase=0,string NativeDepot="",ulong Keeper=0,ulong Porter=0);
   SavedLease? claim;
   bool invalidClaim, ownProfile;
   long clockBase;
   int profileTicks;
   TimeSpan cpuStart;
   double[]? beforePhases;
   public void Ready(World w,bool fromSave)
   {
     if(fromSave&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)&&!w.Profile.Enabled&&!coldRun)
     {
        ownProfile=true;
        w.Profile.Enabled=true;
     }
   }
   void BenchmarkStart(World w)
   {
     clockBase=Stopwatch.GetTimestamp();
     using(var proc=Process.GetCurrentProcess())cpuStart=proc.TotalProcessorTime;
     if(!ownProfile)return;
     var snapshot=w.Profile;
     beforePhases=snapshot.PhaseMs.ToArray();profileTicks=snapshot.Ticks;
   }
   void BenchmarkEnd(World w)
   {
     if(clockBase==0)return;
     using(var proc=Process.GetCurrentProcess())
        log(FormattableString.Invariant($"C3_ONE_ORDER_TIMING realActiveOrders=1 completeOrders=1 nativeElapsedTicks={w.Tick-first} wallSeconds={Stopwatch.GetElapsedTime(clockBase).TotalSeconds:F3} cpuProcessSeconds={(proc.TotalProcessorTime-cpuStart).TotalSeconds:F3} heapBytes={GC.GetTotalMemory(false)} noGpu=True excludesStartup=True"));
     if(!ownProfile||beforePhases is null){log("C3_PROFILE unavailable; host retained ownership");return;}
     var actual=w.Profile;
     var ticks=actual.Ticks-profileTicks;
     if(ticks<=0){log("C3_PROFILE unavailable; host counters rolled up or reset");return;}
     var phases=actual.PhaseMs.Zip(beforePhases,(n,b)=>n-b).ToArray();
     var phase=string.Join(",",phases.Select((d,i)=>TickProfile.PhaseNames[i]+"="+(d/ticks).ToString("F4",CultureInfo.InvariantCulture)));
     log(FormattableString.Invariant($"C3_ONE_NATIVE_MEASURE realActiveOrders=1 completeOrders=1 profiledTicks={ticks} nativeMsPerTick={phases.Sum()/ticks:F4} wallSeconds={Stopwatch.GetElapsedTime(clockBase).TotalSeconds:F3} heapBytes={GC.GetTotalMemory(false)} perPhase={phase} noGpu=True excludesStartup=True"));
   }
   public void Read(Stream input)
   {
     try { claim=System.Text.Json.JsonSerializer.Deserialize<SavedLease>(input); }
     catch(System.Text.Json.JsonException) { invalidClaim=true; }
   }
   public void Write(Stream output)=>System.Text.Json.JsonSerializer.Serialize(output,claim);
   bool prepared,done;
   bool coldRun=>Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="relay_alt_paid_cold";
   long BuyerCount(Inventory g)=>Count(g)+(g.Backpack?.Contents is {} worn?Count(worn):0);
   long first,next,lastOrder,lastStageTwoSample;
   bool meetTried;
   int stage;
   ulong K,P;
   long lastScout;
   Vector3 goal;
   void End(string s){log("B3_JOIN_END "+s);done=true;}
   long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Sku&&i.Contents is null).Sum(i=>(long)i.Quantity);
   bool MoveTwo(Inventory from,Inventory to) => claim is {} a&&ExactCargoTransfer.Try(from,to,Custody,a.Order,2)==ExactCargoTransfer.Result.Moved;
   public void SlowWorld(World w)
   {
     if(done)return;
     try { Run(w); }
     catch(Exception e) { End($"phase={stage} type={e.GetType().Name} message={e.Message} site={e.TargetSite?.Name}"); }
   }
   void Run(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>() is not {} pop||w.SystemOf<ProductionSystem>() is not {} p||
       pop.Data.Sites.Count<=247||pop.Data.FactionOfSite(247)!=23){End("wrong host town");return;}
     if(!prepared)
     {
       if(invalidClaim){End("invalid native payload");return;}
       if(claim is not {Version:2,Units:2,Seller:>0,Buyer:>0,BuyerGoods:3,UnitPrice:>0 and <=1000000,Shop:ShopSite,Item:{Length:>0}} q||
          q.Item=="1914-gamedata.base"||!Guid.TryParse(q.Order,out _)){End("invalid exact alternate reserve evidence");return;}
       Sku=q.Item;
       if(coldRun)
       {
          Depot=q.NativeDepot;K=q.Keeper;P=q.Porter;
          if(string.IsNullOrWhiteSpace(Depot)||K==0||P==0){End("no saved last custody identities");return;}
       }
       else
       {
          var expected=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Record==QaLockerRecord&&!s.TownBuilt&&s.Complete&&!s.Destroyed&&
                           w.Machines.Find(s.Id) is {Data.IsStorage:true,Storage:{} bag,ShopStock:false}&&Count(bag)==2&&bag.Items.Sum(x=>x.Quantity)==2).Take(2).ToArray();
          if(expected.Length!=1){End("could not uniquely identify physical editor QA escrow (no fallback, no hydration)");return;}
          var target=expected[0];
          var disk=SaveGame.Load(save);
          if(!disk.Zones.TryGetValue(target.Zone,out var z)||z.BuildingList?.Instances.SingleOrDefault(x=>x.Id==target.Id&&x.Target==target.Record) is not {} inst)
          {End("no exact native saved QA escrow");return;}
          var list=z.File.Records.Where(x=>inst.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
                     .SelectMany(x=>SaveInventory.Read(z.File,x)).ToArray();
          if(list.Length==0||list.Any(x=>x.BaseId!=Sku)||list.Sum(x=>x.Quantity)!=2){End("disk cannot attest the same two units");return;}
          Depot=target.Id;claim=q with { NativeDepot=Depot };
          log($"B3_JOIN_ALT_ATTEST sameNative={Depot} exactDisk=2 verifiedLive=2 QAconsentForCityDelivery=True hydration=False");
       }
       prepared=true;
     }
     if(w.Buildings.Find(Depot) is not {Complete:true,Destroyed:false} site||site.Owner!=w.Player.Faction||
        site.Record!=QaLockerRecord||w.Machines.Find(Depot) is not {Storage:{},ShopStock:false})
       {End("no exact native player-owned QA escrow");return;}
     if(w.Tick<3000||pop.StatusOf(247).ToString()!="Loaded"||w.ActiveZones?.Contains(site.Zone)!=true)
     {if(stage>0&&w.Tick%600==0)log($"B3_JOIN_PAUSED tick={w.Tick} stage={stage} town={pop.StatusOf(247)} zone={w.ActiveZones?.Contains(site.Zone)}");return;}
     if(claim is not {} a){End("no verified reserve");return;}
     var buyer=w.LastingIds.Find(new(a.Buyer)); var seller=w.LastingIds.Find(new(a.Seller));
     var shops=w.Squads.All.Where(x=>x.Faction==23&&x.Shop?.Building==ShopSite&&x.Leader==seller).Take(2).ToArray();
     if(!w.Characters.TryResolveNext(buyer,out var bi)||w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag}||
        shops.Length!=1||!w.Characters.IsAlive(buyer)||!w.Characters.IsAlive(seller)){End("order actor mismatch; no movement");return;}
     if(coldRun){
        long due=a.UnitPrice*a.Units;
        int? NPC(ulong id)=>w.LastingIds.Find(new(id)) is var who&&w.Characters.TryResolveNext(who,out int k)&&w.Characters.Cold(k)?.Inventory is {} inv?(int)BuyerCount(inv):null;
        bool pass=a.Phase==3&&BuyerCount(bag)==a.BuyerGoods+a.Units&&w.Player.Money==a.BuyerCats-due&&shops[0].Money==a.SellerCats+due&&
             w.Machines.Find(Depot)?.Storage is {} empty&&Count(empty)==0&&NPC(a.Keeper)==0&&NPC(a.Porter)==0;
        End($"cold pass={pass} order={a.Order} phase={a.Phase} playerGoods={BuyerCount(bag)} buyerCats={w.Player.Money} sellerCats={shops[0].Money}; no mutations");
        return;
     }
     if(a.Phase!=0||a.BuyerGoods!=BuyerCount(bag)||w.Player.Money!=a.BuyerCats||shops[0].Money!=a.SellerCats)
       {End($"order balances diverged phase={a.Phase} playerGoods={BuyerCount(bag)}/{a.BuyerGoods} buyerCats={w.Player.Money}/{a.BuyerCats} sellerCats={shops[0].Money}/{a.SellerCats}; no movement");return;}
     if(coldRun){End("unexpected cold flow");return;}
     if(K==0||P==0){
       if(w.Tick-lastScout<120)return;
       lastScout=w.Tick;
       var helpers=w.Squads.All.Where(s=>s.Faction==23&&s.Shop is null).SelectMany(s=>s.Members).Distinct()
          .Select(id=>(id,slot:w.Characters.TryResolveNext(id,out var n)?n:-1))
          .Where(x=>x.slot>=0&&x.id!=seller&&w.Characters.IsAlive(x.id)&&
             w.Characters.Cold(x.slot) is {IsPlayer:false,Faction:23,InCombat:false,Fleeing:false,IsImprisoned:false,Inventory:{} inv} c&&
             c.OrderQueue.Count==0&&Count(inv)==0&&
             !Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,x.slot)&&
             Vector3.Distance(w.Characters.Next[x.slot].Position,site.Position)<=700)
          .Select(x=>(stable:w.LastingIds.GetOrGive(x.id).Value,role:w.Characters.Cold(x.slot)?.Running?.Row.ToString()??"none",
             distance:Vector3.Distance(w.Characters.Next[x.slot].Position,site.Position)))
          .Where(x=>x.stable!=0).OrderBy(x=>x.distance).ToArray();
       K=helpers.Where(x=>x.role=="RelaxInTownPackage").Select(x=>x.stable).FirstOrDefault();
       P=helpers.Where(x=>x.stable!=K&&x.role is ("Shopping" or "StayInHome" or "RelaxInTownPackage" or "none")).Select(x=>x.stable).FirstOrDefault();
       if(K==0||P==0){K=P=0;if(w.Tick>=6900)End("no safe local role pair: "+string.Join(",",helpers.Take(15).Select(x=>x.role)));return;}
       log($"B3_JOIN_CREW tick={w.Tick} keeper={K} porter={P} individually live and in safe tasks, no spawn");
     }
     var keeper=w.LastingIds.Find(new(K));var porter=w.LastingIds.Find(new(P));
     if(keeper==porter||!w.Characters.TryResolveNext(keeper,out var ki)||!w.Characters.TryResolveNext(porter,out var pi)||
        !w.Characters.IsAlive(keeper)||!w.Characters.IsAlive(porter)||
        w.Characters.Cold(ki) is not {IsPlayer:false,Faction:23,InCombat:false,Fleeing:false,Inventory:{} kb} kc||
        w.Characters.Cold(pi) is not {IsPlayer:false,Faction:23,InCombat:false,Fleeing:false,Inventory:{} pb} pc||
        kc.IsImprisoned||pc.IsImprisoned||Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,ki)||Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,pi))
        {if(first!=0||w.Tick>=4800)End("exact crew not live and safe; no replacement");return;}
     if(w.Machines.Find(Depot)?.Storage is not {} stock){End("no physical storage");return;}
     var kp=w.Characters.Next[ki].Position;var pp=w.Characters.Next[pi].Position;
     var kt=kc.Running?.Row.ToString()??"none";var pt=pc.Running?.Row.ToString()??"none";
     if(first==0){
       if(Count(stock)!=2||BuyerCount(kb)!=0||BuyerCount(pb)!=0){End("not the exact reserved quantity");return;}
       if(kt!="RelaxInTownPackage"||pt is not ("Shopping" or "StayInHome" or "RelaxInTownPackage" or "none")||
          kc.OrderQueue.Count!=0||pc.OrderQueue.Count!=0){if(w.Tick>=5400)End($"occupied native role keeper={kt} porter={pt}");return;}
       var physical=stock.Items.Where(i=>i.Record==Sku).ToArray();
       if(physical.Length==0||physical.Any(x=>!PlainGoodsIdentity.CanCompare(physical[0],x)||!string.IsNullOrEmpty(x.TagOf(Custody)))){End("reserved variant not exact");return;}
       foreach(var i in physical)i.SetTag(Custody,a.Order);
       first=w.Tick;BenchmarkStart(w);
       var centre=new Vector2(site.Position.X,site.Position.Z);
       bool found=false;
       foreach(var (x,z) in new[]{(40f,25f),(-40f,25f),(40f,-25f),(-40f,-25f)}){
         if(!WalkableSpots.Nearest(w.Walkability,centre+new Vector2(x,z),out var xy,30)||WalkableSpots.GroundLevel(w.Walkability,xy) is not {} y)continue;
         var g=new Vector3(xy.X,y,xy.Y);if(Vector3.Distance(g,site.Position)>61||Vector3.Distance(kp,g)<60)continue;
         goal=g;found=true;break;
       }
       if(!found){End("no measured keeper target");return;}
       var order=w.GiveOrder(keeper,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:goal);
       log($"B3_JOIN_START tick={first} keeper={K} porter={P} native={order} order={a.Order} store=2 keeperBag=0 porterBag=0; player/wallet untouched");
       return;
     }
     if(w.Tick-first>=8700){End($"timeout stage={stage} store={Count(stock)} keeper={BuyerCount(kb)} porter={BuyerCount(pb)}");return;}
     if(stage==0 && Vector3.Distance(kp,site.Position)<=65){
       if(Count(stock)!=2||BuyerCount(kb)!=0||BuyerCount(pb)!=0||!MoveTwo(stock,kb)||Count(stock)!=0||BuyerCount(kb)!=2)
          {End("exact physical pickup refused");return;}
       stage=1;
       log($"B3_JOIN_PICK tick={w.Tick} actionDistance={Vector3.Distance(kp,site.Position):F1} store=0 keeperBag=2 porterBag=0");
     }
     if(stage==2){
       var bp=w.Characters.Next[bi].Position;
       float distance=Vector3.Distance(pp,bp);
       if(w.Tick-lastStageTwoSample>=300){
          lastStageTwoSample=w.Tick;
          log($"B3_JOIN_STAGE_TWO tick={w.Tick} porterRole={pt} gap={distance:F1} buyer={bp} porter={pp}");
       }
       if(distance<=55){
         long cost=a.UnitPrice*a.Units;
         if(Count(stock)!=0||BuyerCount(kb)!=0||BuyerCount(pb)!=2||cost>w.Player.Money||shops[0].Money>long.MaxValue-cost)
            {End("physical custody or funds failed; no charge");return;}
         log($"B3_JOIN_FINAL_ATTEMPT tick={w.Tick} distance={distance:F1} buyer={w.Player.Money} seller={shops[0].Money} carrying={BuyerCount(pb)} owned={BuyerCount(bag)}");
         if(!MoveTwo(pb,bag)){End("buyer cannot receive both, retained by porter; no charge");return;}
         if(BuyerCount(pb)!=0||BuyerCount(bag)!=a.BuyerGoods+2){End("native settlement visibility mismatch; no charge");return;}
         log($"B3_JOIN_FINAL_TRANSFER tick={w.Tick} carrying={BuyerCount(pb)} owned={BuyerCount(bag)}");
         var got=bag.All().Where(i=>i.TagOf(Custody)==a.Order).ToArray();
         if(got.Sum(i=>i.Quantity)!=2){End("receipt destination lost the lease mark");return;}
         foreach(var item in got)item.SetTag(Custody,"");
         w.Player.Money-=cost;
         log($"B3_JOIN_FINAL_DEBIT tick={w.Tick} cats={w.Player.Money}");
         shops[0].Money+=cost;
         log($"B3_JOIN_FINAL_CREDIT tick={w.Tick} cats={shops[0].Money}");
         claim=a with {Phase=3,Keeper=K,Porter=P};
         BenchmarkEnd(w);
         End($"paid pass=True tick={w.Tick} order={a.Order} playerGoods={BuyerCount(bag)} paid={cost} buyerCats={w.Player.Money} sellerCats={shops[0].Money} depot=0 keeper=0 porter=0 distance={distance:F1}");
         return;
       }
       if(!meetTried){
          meetTried=true;
          var centre=new Vector2(site.Position.X,site.Position.Z);
          foreach(var (x,z) in new[]{(40f,25f),(-40f,25f),(40f,-25f),(-40f,-25f)}){
             if(!WalkableSpots.Nearest(w.Walkability,centre+new Vector2(x,z),out var xy,30)||WalkableSpots.GroundLevel(w.Walkability,xy) is not {} y)continue;
             var meeting=new Vector3(xy.X,y,xy.Y);
             if(Vector3.Distance(meeting,site.Position)>61||Vector3.Distance(meeting,bp)<60)continue;
             var reply=w.GiveOrder(buyer,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:meeting);
             log($"B3_JOIN_FIXTURE_BUYER_ORDER tick={w.Tick} native={reply} meeting={meeting}");
             break;
          }
       }
       if(w.Tick-lastOrder>=240&&pt is ("MoveCusOrdered" or "Shopping" or "StayInHome" or "RelaxInTownPackage" or "none")){
          bool changed=lastOrder==0||Vector3.Distance(goal,bp)>45||pt!="MoveCusOrdered";
          if(changed){
             lastOrder=w.Tick;
             var where=new Vector2(bp.X,bp.Z);
             if(WalkableSpots.Nearest(w.Walkability,where,out var xy,30)&&WalkableSpots.GroundLevel(w.Walkability,xy) is {} y){
                goal=new Vector3(xy.X,y,xy.Y);
                var follow=w.GiveOrder(porter,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:goal);
                log($"B3_JOIN_BUYER_APPROACH tick={w.Tick} distance={distance:F1} native={follow}");
             } else log($"B3_JOIN_BUYER_PATH_UNAVAILABLE tick={w.Tick} at={bp}");
          }
       }
       return;
     }
     if(stage==1){
       if(Vector3.Distance(kp,pp)<=55){
         log($"B3_JOIN_HANDOFF_CHECK tick={w.Tick} stock={Count(stock)} keeper={BuyerCount(kb)} porter={BuyerCount(pb)} porterGrid={pb.Width}x{pb.Height} backpack={pb.Backpack is not null} keeperStacks={string.Join(",",kb.Items.Where(i=>i.Record==Sku).Select(i=>i.Quantity))}");
         if(Count(stock)!=0||BuyerCount(kb)!=2||BuyerCount(pb)!=0){End("keeper-to-porter custody input mismatch");return;}
         if(!MoveTwo(kb,pb)){End("keeper-to-porter accepted space below 2 units; stock stays with keeper");return;}
         if(BuyerCount(kb)!=0||BuyerCount(pb)!=2){End("keeper-to-porter custody output mismatch");return;}
         stage=2;lastOrder=0;
         log($"B3_JOIN_PORTER tick={w.Tick} order={a.Order} handoffDistance={Vector3.Distance(kp,pp):F1} store=0 keeperBag=0 porterBag=2 payerUntouched=True");
         return;
       }
       if(w.Tick-lastOrder>=240&&pt is ("MoveCusOrdered" or "Shopping" or "StayInHome" or "RelaxInTownPackage" or "none"))
       {
          bool changed=lastOrder==0||Vector3.Distance(goal,kp)>50||pt!="MoveCusOrdered";
          if(changed){goal=kp;lastOrder=w.Tick;var move=w.GiveOrder(porter,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:goal); log($"B3_JOIN_FOLLOW tick={w.Tick} native={move}");}
       }
     }
     if(w.Tick>=next){next=w.Tick+600;log(FormattableString.Invariant($"B3_JOIN_SAMPLE tick={w.Tick} phase={stage} keeperTask={kt} porterTask={pt} store={Count(stock)} keeperBag={BuyerCount(kb)} porterBag={BuyerCount(pb)} kToDepot={Vector3.Distance(kp,site.Position):F1} kToP={Vector3.Distance(kp,pp):F1}"));}
   }
 }
}
internal static class InventoryTransfer
{
    enum Placement { None, Native, MainGrid }
    static long CountRecord(Inventory grid,string record) =>
        LocalCount(grid,record)+(grid.Backpack?.Contents is {} worn && !ReferenceEquals(worn,grid)
          ? LocalCount(worn,record) : 0L);
    static long LocalCount(Inventory grid,string record) =>
        grid.Items.Where(i=>i.Record==record).Sum(i=>(long)i.Quantity);

    static ItemInstance CopyUnits(ItemInstance lot,int units)
    {
        var copy=lot.Copy();
        copy.Quantity=units;
        copy.Section="main";
        return copy;
    }

    static Placement Plan(Inventory destination,ItemInstance lot,int units)
    {
        long before=CountRecord(destination,lot.Record);
        var trial=destination.Copy();
        bool accepted=trial.Add(CopyUnits(lot,units));
        long delta=CountRecord(trial,lot.Record)-before;
        if(accepted && delta==units)return Placement.Native;
        if(!accepted || delta>=units)return Placement.None;

        // Meitou combines charges by deleting the incoming partially used kit.
        // For a counted move, put that one kit into an actual free main-grid cell.
        // Restrict explicit placement to this proven charged-item behavior.
        if(delta!=0 || units!=1 || lot.Charges<=0 || lot.MaxCharges<=1 ||
           lot.Contents is not null || !float.IsFinite(lot.Charges) || !float.IsFinite(lot.MaxCharges))
            return Placement.None;
        var grid=destination.Copy();
        return PlaceKit(grid,CopyUnits(lot,1)) &&
            CountRecord(grid,lot.Record)==before+1 ? Placement.MainGrid : Placement.None;
    }

    static bool PlaceKit(Inventory grid,ItemInstance kit)
    {
        if(kit.Width<=0 || kit.Height<=0 || grid.LimitOf(kit)<1 ||
           !grid.FindCell("main",kit.Width,kit.Height,out int x,out int y) ||
           !grid.IsFree("main",x,y,kit.Width,kit.Height))return false;
        kit.X=x;kit.Y=y;
        grid.Items.Add(kit);
        if(!grid.IsFree("main",x,y,kit.Width,kit.Height))return true;
        grid.Items.Remove(kit);
        return false;
    }

    internal static int TryMoveUpTo(Inventory source, ItemInstance lot, Inventory destination, int units)
    {
        if (units <= 0 || !source.Items.Any(item => ReferenceEquals(item, lot)) ||
            ReferenceEquals(source, destination)) return 0;
        int low=0, high=Math.Min(units,lot.Quantity);
        while(low<high)
        {
            int middle=low+(int)(((long)high-low+1)/2);
            if(Plan(destination,lot,middle)!=Placement.None)low=middle;
            else high=middle-1;
        }
        return low>0 && TryMove(source,lot,destination,low) ? low : 0;
    }

    // One serial simulation phase: destination and source must not mutate between steps.
    internal static bool TryMove(Inventory source, ItemInstance lot, Inventory destination, int units)
    {
        if(ReferenceEquals(source,destination) || units<=0 || units>lot.Quantity ||
           !source.Items.Any(item=>ReferenceEquals(item,lot)))return false;
        var mode=Plan(destination,lot,units);
        if(mode==Placement.None)return false;
        long before=CountRecord(destination,lot.Record);
        var moved=CopyUnits(lot,units);
        bool applied=mode==Placement.Native ? destination.Add(moved) : PlaceKit(destination,moved);
        if(!applied || CountRecord(destination,lot.Record)-before!=units)
            throw new InvalidOperationException("The destination diverged from its measured transfer plan.");
        if(units==lot.Quantity)source.Remove(lot);
        else lot.Quantity-=units;
        return true;
    }
}

