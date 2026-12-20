using HarmonyLib;
using Meitou.Simulation.Player;

using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using LivingEconomyBridge.ConnectedOrder;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(mode is not ("escrow_manual_control" or "escrow_manual_guarded")||
      Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is not {} path||!Path.IsPathFullyQualified(path)||
      Path.GetFileName(path)!="Bridge-QA-Limits")return;
   var observation=new Probe(path,c.Log,mode=="escrow_manual_guarded");
   if(!NativeFoodArrivalGuard.Install(c,observation.BlocksFood)){c.LogError("MANUAL_VAULT_END failure food signature");return;}
   if(!NativePrivateVaultAccess.Install(c,observation.BlocksManual)){c.LogError("MANUAL_VAULT_END failure manual signature");return;}
   activeProbe=observation;
   var held=typeof(ProductionSystem).Assembly.GetType("Meitou.Simulation.Player.HeldItems",false);
   var place=held?.GetMethod("Place",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(World),typeof(PlayerSeat),typeof(PlaceHeld)],null);
   var witness=typeof(LimitsProbe).GetMethod(nameof(ObserveExactPlace),BindingFlags.Static|BindingFlags.NonPublic);
   if(place is null||witness is null){c.LogError("MANUAL_VAULT_END immediate witness unavailable");return;}
   c.Harmony.Patch(place,prefix:new HarmonyMethod(typeof(LimitsProbe).GetMethod(nameof(ObserveExactPlaceStart),BindingFlags.Static|BindingFlags.NonPublic)!){priority=Priority.First},postfix:new HarmonyMethod(witness));
   c.AddSystem("spec4-manual-vault",_=>observation,SystemAnchor.End);
 }
 static Probe? activeProbe;
 static void ObserveExactPlaceStart(World __0,PlayerSeat __1,PlaceHeld __2)=>activeProbe?.WitnessStart(__0,__1,__2);
 static void ObserveExactPlace(World __0,PlayerSeat __1,PlaceHeld __2)=>activeProbe?.Witness(__0,__1,__2);
 sealed class Probe(string save,Action<string> log,bool guarded):ITickSystem,IStorageFilter
 {
   const string Site="1-zone18.35-INGAME", Tag="bridge-spec4-two-buyers",Sku="42334-changes_otto.mod";
   readonly ManagedEscrow service=new();
   static readonly MethodInfo? Reach=typeof(ProductionSystem).GetMethod("Reach",BindingFlags.Instance|BindingFlags.NonPublic,null,
              [typeof(World),typeof(CharacterId),typeof(string),typeof(bool),typeof(CharacterCold).MakeByRefType()],null);
   bool armed,done,walk;
   long due,baseCash;
   string? token;
   int phase;
   string? swapSku; int swapX,swapY,swapLeaseUnits,swapOwn0;
   public bool Allows(World w,CharacterId actor,string site,StorageUse use,string? record)=>service.Allows(w,actor,site,use,record);
   internal bool BlocksFood(World w,CharacterId actor,string site)=>armed&&site==Site&&!Allows(w,actor,site,StorageUse.Take,null);
   internal bool BlocksManual(World w,string site)=>guarded&&BlocksFood(w,CharacterId.None,site);
   void End(string s){log("MANUAL_VAULT_END "+s);done=true;}
   static InventoryItemToken ItemToken(Inventory g,ItemInstance item)=>new(g.Items.IndexOf(item),item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality);
   int Leased(Inventory inv)=>inv.All().Where(i=>i.TagOf(Tag)==token).Sum(i=>i.Quantity);
   bool witnessSeen,immediatePass,hadNativeHeld;
   public void WitnessStart(World w,PlayerSeat seat,PlaceHeld place)
   {
     if(done||phase!=5||place.Serial!=103||place.Into!=ItemOwner.AtSite(Site)||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     hadNativeHeld=seat.Held is {} native&&native.From.Holder==ItemHolder.Character&&native.Item.Record==swapSku&&native.Item.Quantity==1;
     log($"MANUAL_VAULT_NATIVE_PRE seen={hadNativeHeld} seatSerial={seat.HeldSerial}");
   }
   public void Witness(World w,PlayerSeat seat,PlaceHeld place)
   {
     if(done||witnessSeen||phase!=5||place.Serial!=103||place.Into!=ItemOwner.AtSite(Site)||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||w.Machines.Find(Site) is not {Storage:{} grid})return;
     witnessSeen=true;
     var cursor=seat.Held;
     var kept=grid.Items.SingleOrDefault(x=>x.Section=="main"&&x.X==swapX&&x.Y==swapY);
     immediatePass=guarded?Leased(grid)==4&&cursor is null&&kept?.TagOf(Tag)==token
       :Leased(grid)==4-swapLeaseUnits&&cursor is not null&&cursor.Item.TagOf(Tag)==token&&cursor.Item.Quantity==swapLeaseUnits&&
        cursor.From==ItemOwner.AtSite(Site)&&kept is not null&&kept.Record==swapSku&&string.IsNullOrEmpty(kept.TagOf(Tag));
     log($"MANUAL_VAULT_NATIVE_WITNESS pass={immediatePass} guarded={guarded} rawSerial={place.Serial} seatSerial={seat.HeldSerial} vault={Leased(grid)} cursor={cursor?.Item.Record}/{cursor?.Item.Quantity} cell={kept?.Record} tag={kept?.TagOf(Tag)}");
   }
   public void SlowWorld(World w)
   {
     if(done||w.Tick<2||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.Tick>3500){End($"pass=False timeout stage={phase} guarded={guarded}");return;}
     if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ProductionSystem>() is not {} prod||
        w.Buildings.Find(Site) is not {Complete:true,Destroyed:false} site||w.ActiveZones?.Contains(site.Zone)!=true||
        w.Machines.Find(Site) is not {Storage:{} grid} m||
        p.FactionId(site.Owner) is not {} owner)return;
     var seat=w.Players.Seats[0];
     var who=seat.Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(who,out int slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag})return;
     if(!armed)
     {
       token=grid.Items.SingleOrDefault(x=>x.Record==Sku&&!string.IsNullOrEmpty(x.TagOf(Tag)))?.TagOf(Tag);
       if(string.IsNullOrEmpty(token)||Leased(grid)!=4||!service.TryProtect(w,new ManagedEscrow.AllowedScope(Site,owner,save)))
       {End("pass=False could not qualify exact vault");return;}
       armed=true;baseCash=w.Player.Money;
     }
     if(w.Tick<due)return;
     if(phase==0)
     {
       if(Reach?.Invoke(prod,[w,who,Site,true,null]) is not Machine reachable||!ReferenceEquals(reachable,m))
       {
          if(!walk)
          {
             walk=true;
             var q=new Vector2(site.Position.X,site.Position.Z);
             var root=w.Characters.Next[slot].Position;
             var path=new Vector2(root.X-q.X,root.Z-q.Y);
             if(path.LengthSquared()>1)q+=Vector2.Normalize(path)*21;
             if(!WalkableSpots.Nearest(w.Walkability,q,out var point,14)||WalkableSpots.GroundLevel(w.Walkability,point) is not {} y)
             {End("pass=False QA cannot approach vault");return;}
             var native=w.GiveOrder(who,TaskType.MoveCusOrdered,point:new Vector3(point.X,y,point.Y));
             log($"MANUAL_VAULT_MOVING {native}");
          }
          return;
       }
       phase=3;due=w.Tick+4;return;
     }
     if(phase==3)
     {
       if(seat.Held is not null||Leased(grid)!=4||site.Owner!=w.Player.Faction||!ReferenceEquals(Reach?.Invoke(prod,[w,who,Site,false,null]),m))
       {End("pass=False incoming swap preconditions/reach");return;}
       var dst=grid.Items.FirstOrDefault(x=>x.Section=="main"&&x.TagOf(Tag)==token);
       if(dst is null){End("pass=False no reserved main-grid cell");return;}
       bool Fits(ItemInstance x)=> x.Width>0&&x.Height>0&&x.Width<=dst.Width&&x.Height<=dst.Height&&
          x.Contents is null&&!x.Death&&!x.LockedOn&&string.IsNullOrEmpty(x.TagOf(Tag))&&!InventoryCommands.Stackable(x,dst)&&
          m.Data.TakesByHand(x.Record,x.Type)&&grid.LimitOf(x)>=1;
       var src=bag.Items.FirstOrDefault(x=>x.Section=="main"&&x.Quantity>0&&Fits(x));
       if(src is null)
       {
          // A single real incoming inventory item for QA only. The swap/return is native.
          var sameSku=p.Items.Create(Sku,1);
          var seeded=sameSku is not null&&Fits(sameSku)&&bag.HasRoomFor(sameSku)?sameSku:p.Db.Records.Values.Where(x=>x.Type==Meitou.Data.Fcs.FcsRecordType.Item&&x.StringId!=Sku)
             .Take(1200).Select(x=>p.Items.Create(x.StringId,1)).FirstOrDefault(x=>x is not null&&Fits(x)&&bag.HasRoomFor(x));
          if(seeded is not null&&bag.Add(seeded)){
             src=bag.Items.FirstOrDefault(x=>x.Section=="main"&&x.Record==seeded.Record&&Fits(x));
             log($"MANUAL_VAULT_SWAP_QA_FUEL sku={seeded.Record} qty=1");
          }
       }
       if(src is null){End("pass=False no existing suitable incoming item");return;}
       (swapSku,swapX,swapY,swapLeaseUnits)=(src.Record,dst.X,dst.Y,dst.Quantity);
       swapOwn0=bag.All().Where(x=>x.Record==swapSku&&string.IsNullOrEmpty(x.TagOf(Tag))).Sum(x=>x.Quantity);
       bool Covers(ItemInstance x)=>x.Section=="main"&&swapX<x.X+x.Width&&x.X<swapX+src.Width&&swapY<x.Y+x.Height&&x.Y<swapY+src.Height;
       var under=grid.Items.Where(Covers).ToArray();
       if(swapX<0||swapY<0||swapX+src.Width>grid.Width||swapY+src.Height>grid.Height||under.Length!=1||
          under[0].TagOf(Tag)!=token||under[0].Quantity!=swapLeaseUnits)
       {End("pass=False exact collision not found");return;}
       // Queue both real native commands in the same world-input phase so an asynchronous
       // front-end cursor repair cannot run between the source lift and target placement.
       w.Commands.Enqueue(new LiftItem(who,ItemOwner.Of(who),ItemToken(bag,src),1){Serial=102,Tick=w.Tick+1});
       w.Commands.Enqueue(new PlaceHeld(ItemOwner.AtSite(Site),"main",swapX,swapY){Serial=103,Tick=w.Tick+1});
       phase=5;due=w.Tick+3;
       log($"MANUAL_VAULT_SWAP_SUBMIT sku={swapSku} x={swapX} y={swapY} hitUnits={swapLeaseUnits} placeSerial=103 sameNativeTick=True");
       return;
     }

     int inv=bag.All().Where(x=>x.Record==swapSku&&string.IsNullOrEmpty(x.TagOf(Tag))).Sum(x=>x.Quantity);
     var cursor=seat.Held;
     var cell=grid.Items.SingleOrDefault(x=>x.Section=="main"&&x.X==swapX&&x.Y==swapY);
     bool outcome=guarded
      ? Leased(grid)==4&&cursor is null&&cell?.TagOf(Tag)==token&&inv==swapOwn0
      : Leased(grid)==4-swapLeaseUnits&&cursor is not null&&cursor.Item.TagOf(Tag)==token&&cursor.Item.Quantity==swapLeaseUnits&&cursor.From==ItemOwner.AtSite(Site)&&cell is not null&&cell.Record==swapSku&&string.IsNullOrEmpty(cell.TagOf(Tag))&&inv==swapOwn0-1;
     End($"pass={witnessSeen&&hadNativeHeld&&immediatePass&&w.Player.Money==baseCash} settledAfterUi={outcome} guarded={guarded} swapSerial={seat.HeldSerial} vault={Leased(grid)} cursor={cursor?.Item.Record}/{cursor?.Item.Quantity} ordinaryOwn={inv} cell={cell?.Record} cash={w.Player.Money}");
   }
 }
}