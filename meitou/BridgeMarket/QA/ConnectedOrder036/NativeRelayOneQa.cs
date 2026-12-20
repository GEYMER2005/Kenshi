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
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="relay_one")
       c.AddSystem("spec4-b3-live-relay",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string ShopSite="18.35:17-rebirth-INGAME", Depot="2-zone18.35-INGAME", Water="1914-gamedata.base";
   bool prepared,done;
   long first,next,lastOrder;
   int stage;
   const ulong K=3681820066925510661UL, P=3681820066925510662UL;
   Vector3 goal;
   void End(string s){log("B3_RELAY_END "+s);done=true;}
   static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water&&i.Contents is null).Sum(i=>(long)i.Quantity);
   static bool MoveOne(Inventory from,Inventory to)
   {
     var lot=from.Items.FirstOrDefault(x=>x.Record==Water&&x.Contents is null&&x.Quantity>0);
     return lot is not null&&InventoryTransfer.TryMove(from,lot,to,1);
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
       if(w.Machines.Find(Depot) is null)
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
         log($"B3_RELAY_DEPOT exactDisk={Count(m.Storage!)} owner={site.Owner} once=True");
       }
     }
     if(w.Tick<3000||pop.StatusOf(247).ToString()!="Loaded"||w.ActiveZones?.Contains(site.Zone)!=true)return;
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
       if(Count(stock)!=1||Count(kb)!=0||Count(pb)!=0){End("not the exact single real lot");return;}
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
       log($"B3_RELAY_START tick={first} keeper={K} porter={P} native={order} store=1 keeperBag=0 porterBag=0; player/wallet untouched");
       return;
     }
     if(w.Tick-first>=8700){End($"timeout stage={stage} store={Count(stock)} keeper={Count(kb)} porter={Count(pb)}");return;}
     if(stage==0 && Vector3.Distance(kp,site.Position)<=65){
       if(Count(stock)!=1||Count(kb)!=0||Count(pb)!=0||!MoveOne(stock,kb)||Count(stock)!=0||Count(kb)!=1)
          {End("exact physical pickup refused");return;}
       stage=1;
       log($"B3_RELAY_PICK tick={w.Tick} actionDistance={Vector3.Distance(kp,site.Position):F1} store=0 keeperBag=1 porterBag=0");
     }
     if(stage==1){
       if(Vector3.Distance(kp,pp)<=55){
         if(Count(stock)!=0||Count(kb)!=1||Count(pb)!=0||!MoveOne(kb,pb)||Count(kb)!=0||Count(pb)!=1)
            {End("exact physical handoff refused");return;}
         End($"pass=True tick={w.Tick} handoffDistance={Vector3.Distance(kp,pp):F1} store=0 keeperBag=0 porterBag=1 payerUntouched=True");return;
       }
       if(w.Tick-lastOrder>=240&&pt is ("MoveCusOrdered" or "Shopping" or "StayInHome" or "RelaxInTownPackage" or "none"))
       {
          bool changed=lastOrder==0||Vector3.Distance(goal,kp)>50||pt!="MoveCusOrdered";
          if(changed){goal=kp;lastOrder=w.Tick;var move=w.GiveOrder(porter,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:goal); log($"B3_RELAY_FOLLOW tick={w.Tick} native={move}");}
       }
     }
     if(w.Tick>=next){next=w.Tick+600;log(FormattableString.Invariant($"B3_RELAY_SAMPLE tick={w.Tick} phase={stage} keeperTask={kt} porterTask={pt} store={Count(stock)} keeperBag={Count(kb)} porterBag={Count(pb)} kToDepot={Vector3.Distance(kp,site.Position):F1} kToP={Vector3.Distance(kp,pp):F1}"));}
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
