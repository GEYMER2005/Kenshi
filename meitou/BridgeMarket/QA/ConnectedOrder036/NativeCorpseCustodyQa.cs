using System;
using System.IO;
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
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")is ("relay_corpse_negative" or "relay_loss_negative"))
       c.AddSystem("native-remainder-qa",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem,IModSaveData
 {
   const string ShopSite="18.35:17-rebirth-INGAME", Depot="2-zone18.35-INGAME", Water="1914-gamedata.base";
   sealed record SavedLease(int Version,string Order,ulong Seller,ulong Buyer,int Units,long BuyerCats,long SellerCats,long BuyerGoods,long UnitPrice,string Shop,string Item,int Phase=0,ulong Keeper=0,ulong Porter=0);
   SavedLease? claim;
   bool invalidClaim;
   public void Read(Stream input)
   {
     try { claim=System.Text.Json.JsonSerializer.Deserialize<SavedLease>(input); }
     catch(System.Text.Json.JsonException) { invalidClaim=true; }
   }
   public void Write(Stream output)=>System.Text.Json.JsonSerializer.Serialize(output,claim);
   bool prepared,done;
   string Mode=>Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")??"";
   bool coldRun=>true;
   bool induced;
   long inducedAt;
   static long BuyerCount(Inventory g)=>Count(g)+(g.Backpack?.Contents is {} worn?Count(worn):0);
   long first,next,lastOrder;
   int stage;
   ulong K,P;
   long lastScout;
   Vector3 goal;
   void End(string s){log("B3_JOIN_END "+s);done=true;}
   static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water&&i.Contents is null).Sum(i=>(long)i.Quantity);
   static bool MoveTwo(Inventory from,Inventory to)
   {
     if(ReferenceEquals(from,to)||BuyerCount(from)<2)return false;
     bool TryMovePair(Inventory input,Inventory output)
     {
       for(int n=0;n<2;n++)
       {
          var grid=input;
          var lot=grid.Items.FirstOrDefault(x=>x.Record==Water&&x.Contents is null&&x.Quantity>0);
          if(lot is null&&input.Backpack?.Contents is {} worn)
          { grid=worn; lot=grid.Items.FirstOrDefault(x=>x.Record==Water&&x.Contents is null&&x.Quantity>0); }
          if(lot is null||!InventoryTransfer.TryMove(grid,lot,output,1))return false;
       }
       return true;
     }
     var beforeFrom=from.Copy();var beforeTo=to.Copy();
     var fromCount=BuyerCount(from);var toCount=BuyerCount(to);
     var x=from.Copy();var y=to.Copy();
     if(!TryMovePair(x,y)||BuyerCount(x)!=fromCount-2||BuyerCount(y)!=toCount+2)return false;
     try { if(TryMovePair(from,to)&&BuyerCount(from)==fromCount-2&&BuyerCount(to)==toCount+2)return true; }
     catch(InvalidOperationException){ }
     from.Items.Clear();from.Items.AddRange(beforeFrom.Items);
     to.Items.Clear();to.Items.AddRange(beforeTo.Items);
     return false;
   }
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>() is not {} pop||w.SystemOf<ProductionSystem>() is not {} p||
       pop.Data.Sites.Count<=247||pop.Data.FactionOfSite(247)!=23){End("wrong host town");return;}
     if(w.Buildings.Find(Depot) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Complete:true,Record:"5351-furniture_otto.mod"} site)
       {End("no exact existing depot");return;}
     if(!prepared)
     {
       prepared=true;
       if(invalidClaim){End("invalid native payload");return;}
       if(claim is not {Version:2,Units:2,Seller:>0,Buyer:>0,BuyerGoods:3,UnitPrice:>0 and <=1000000,Shop:ShopSite,Item:Water} q||!Guid.TryParse(q.Order,out _)){End("invalid exact reserve evidence");return;}
       if(w.Machines.Find(Depot) is null&&!coldRun)
       {
         var g=SaveGame.Load(save);
         if(!g.Zones.TryGetValue(site.Zone,out var z)||z.BuildingList?.Instances.FirstOrDefault(b=>b.Id==Depot&&b.Target==site.Record) is not {} inst)
           {End("no exact depot disk record");return;}
         var disk=z.File.Records.Where(x=>inst.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
           .SelectMany(x=>SaveInventory.Read(z.File,x)).ToArray();
         var owners=z.File.Records.Where(x=>inst.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.GamestateBuilding&&
             x.Strings.GetValueOrDefault("owner faction ID")==pop.Data.FactionId(site.Owner)).ToArray();
         if(owners.Length!=1||disk.Length==0||disk.Any(x=>x.BaseId!=Water||x.Quantity<=0))
           {End("disk owner or exact plain water inventory not attested");return;}
         if(p.Ensure(w,site) is not {Storage:{Items.Count:0}} m){End("no exact empty live store");return;}
         TownMachineSave.Restorer(g,pop.Data.Items)(new TownBuilding(site.Id,site.Record,site.Name,site.Position,0,false,false,[]){Zone=site.Zone},m);
         if(Count(m.Storage!)!=disk.Sum(x=>(long)x.Quantity)){End("persisted stock did not recover intact");return;}
         log($"B3_JOIN_DEPOT exactDisk={Count(m.Storage!)} owner={site.Owner} once=True");
       }
     }
     if(w.Tick<3000||pop.StatusOf(247).ToString()!="Loaded"||w.ActiveZones?.Contains(site.Zone)!=true)return;
     if(claim is not {} a){End("no verified reserve");return;}
     var buyer=w.LastingIds.Find(new(a.Buyer)); var seller=w.LastingIds.Find(new(a.Seller));
     var shops=w.Squads.All.Where(x=>x.Faction==23&&x.Shop?.Building==ShopSite&&x.Leader==seller).Take(2).ToArray();
     if(!w.Characters.TryResolveNext(buyer,out var bi)||w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag}||
        shops.Length!=1||!w.Characters.IsAlive(buyer)||!w.Characters.IsAlive(seller)){End("order actor mismatch; no movement");return;}
     if(coldRun){
        var keeperActor=w.LastingIds.Find(new(a.Keeper));
        var cargoActor=w.LastingIds.Find(new(a.Porter));
        long ownedK=w.Characters.TryResolveNext(keeperActor,out var i1)&&w.Characters.Cold(i1)?.Inventory is {} kb2?BuyerCount(kb2):-1;
        long ownedP=w.Characters.TryResolveNext(cargoActor,out var i2)&&w.Characters.Cold(i2)?.Inventory is {} pb2?BuyerCount(pb2):-1;
        bool buyerUnchanged=BuyerCount(bag)==a.BuyerGoods&&w.Player.Money==a.BuyerCats&&shops[0].Money==a.SellerCats;
        bool registered=!cargoActor.IsNone&&w.Characters.IsAlive(cargoActor);
        bool? dead=w.Characters.TryResolveNext(cargoActor,out var vitalsSlot)?w.Characters.Cold(vitalsSlot)?.Medical?.Dead:null;
        bool alive=registered&&dead==false;
        if(!induced){
          if(a.Phase!=2||ownedK!=0||ownedP!=2||!buyerUnchanged||!alive)
          {End($"loss injection refused: phase={a.Phase} keeper={ownedK} porter={ownedP} alive={alive} walletsUnchanged={buyerUnchanged}");return;}
          if(Mode=="relay_corpse_negative")w.Commands.Enqueue(new DebugKill([cargoActor]){Tick=w.Tick+1});
          else w.Commands.Enqueue(new DebugStripItems(cargoActor,false){Tick=w.Tick+1});
          induced=true;inducedAt=w.Tick;
          log($"B3_JOIN_QA_NEGATIVE queued={Mode} order={a.Order} verifiedBeforeCargo={ownedP}");
          return;
        }
        if(w.Tick<=inducedAt+3)return;
        if(w.Tick<=inducedAt+180&&(Mode=="relay_corpse_negative"?alive:ownedP==2))return;
        if(Mode=="relay_corpse_negative")
         End($"corpse pass={registered&&dead==true&&ownedP==2&&buyerUnchanged} alive={alive} registered={registered} nativeDead={dead} exactCorpseCargo={ownedP} keeper={ownedK} playerGoods={BuyerCount(bag)} buyerCats={w.Player.Money} sellerCats={shops[0].Money}; no replacement");
        else
         End($"loss injection pass={alive&&ownedP==0&&buyerUnchanged} alive={alive} currentCargo={ownedP} keeper={ownedK} playerGoods={BuyerCount(bag)} buyerCats={w.Player.Money} sellerCats={shops[0].Money}; native QA inventory destruction, no replacement");
        return;
     }
     if((a.Phase!=0&&a.Phase!=stage)||a.BuyerGoods!=BuyerCount(bag)||w.Player.Money!=a.BuyerCats||shops[0].Money!=a.SellerCats)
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
       first=w.Tick;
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
       claim=a with {Phase=1,Keeper=K,Porter=P};
       if(Mode=="relay_hold_keeper"){End($"custody capture pass=True order={a.Order} phase=1 keeper={BuyerCount(kb)} porter={BuyerCount(pb)} depot={Count(stock)}");return;}
       log($"B3_JOIN_PICK tick={w.Tick} actionDistance={Vector3.Distance(kp,site.Position):F1} store=0 keeperBag=2 porterBag=0");
     }
     if(stage==2){
       var bp=w.Characters.Next[bi].Position;
       float distance=Vector3.Distance(pp,bp);
       if(distance<=55){
         long cost=a.UnitPrice*a.Units;
         if(Count(stock)!=0||BuyerCount(kb)!=0||BuyerCount(pb)!=2||cost>w.Player.Money||shops[0].Money>long.MaxValue-cost)
            {End("physical custody or funds failed; no charge");return;}
         if(!MoveTwo(pb,bag)){End("buyer cannot receive both, retained by porter; no charge");return;}
         if(BuyerCount(pb)!=0||BuyerCount(bag)!=a.BuyerGoods+2){End("native settlement visibility mismatch; no charge");return;}
         w.Player.Money-=cost;shops[0].Money+=cost;
         claim=a with {Phase=3};
         End($"paid pass=True tick={w.Tick} order={a.Order} playerGoods={BuyerCount(bag)} paid={cost} buyerCats={w.Player.Money} sellerCats={shops[0].Money} depot=0 keeper=0 porter=0 distance={distance:F1}");
         return;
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
             }
          }
       }
       return;
     }
     if(stage==1){
       if(Vector3.Distance(kp,pp)<=55){
         log($"B3_JOIN_HANDOFF_CHECK tick={w.Tick} stock={Count(stock)} keeper={BuyerCount(kb)} porter={BuyerCount(pb)} porterGrid={pb.Width}x{pb.Height} backpack={pb.Backpack is not null} keeperStacks={string.Join(",",kb.Items.Where(i=>i.Record==Water).Select(i=>i.Quantity))}");
         if(Count(stock)!=0||BuyerCount(kb)!=2||BuyerCount(pb)!=0){End("keeper-to-porter custody input mismatch");return;}
         if(!MoveTwo(kb,pb)){End("keeper-to-porter accepted space below 2 units; stock stays with keeper");return;}
         if(BuyerCount(kb)!=0||BuyerCount(pb)!=2){End("keeper-to-porter custody output mismatch");return;}
         stage=2;lastOrder=0;
         claim=a with {Phase=2,Keeper=K,Porter=P};
         if(Mode=="relay_hold_porter"){End($"custody capture pass=True order={a.Order} phase=2 keeper={BuyerCount(kb)} porter={BuyerCount(pb)} depot={Count(stock)}");return;}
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
