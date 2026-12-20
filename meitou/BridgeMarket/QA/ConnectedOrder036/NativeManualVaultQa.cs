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
   c.AddSystem("spec4-manual-vault",_=>observation,SystemAnchor.End);
 }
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
   public bool Allows(World w,CharacterId actor,string site,StorageUse use,string? record)=>service.Allows(w,actor,site,use,record);
   internal bool BlocksFood(World w,CharacterId actor,string site)=>armed&&site==Site&&!Allows(w,actor,site,StorageUse.Take,null);
   internal bool BlocksManual(World w,string site)=>guarded&&BlocksFood(w,CharacterId.None,site);
   void End(string s){log("MANUAL_VAULT_END "+s);done=true;}
   static InventoryItemToken ItemToken(Inventory g,ItemInstance item)=>new(g.Items.IndexOf(item),item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality);
   int Leased(Inventory inv)=>inv.All().Where(i=>i.TagOf(Tag)==token).Sum(i=>i.Quantity);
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
       int ix=grid.Items.FindIndex(x=>x.TagOf(Tag)==token);
       if(ix<0||!bag.HasRoomFor(grid.Items[ix]))
       {End("pass=False QA buyer cannot take real item");return;}
       w.Commands.Enqueue(new TakeFromMachine(who,Site,-1,ix,1){Tick=w.Tick+1});
       phase=1;due=w.Tick+4;return;
     }
     if(phase==1)
     {
       int box=Leased(grid),owned=Leased(bag);
       log($"MANUAL_VAULT_CLICK guarded={guarded} box={box} buyer={owned}");
       if((guarded&&(box!=4||owned!=0))||(!guarded&&(box!=3||owned!=1)))
       {End("pass=False native click did not match control expectation");return;}
       if(!guarded&&ExactCargoTransfer.Try(bag,grid,Tag,token!,1)!=ExactCargoTransfer.Result.Moved)
       {End("pass=False no exact restoration after control click");return;}
       var item=grid.Items.First(x=>x.TagOf(Tag)==token);
       w.Commands.Enqueue(new LiftItem(who,ItemOwner.AtSite(Site),ItemToken(grid,item),1){Serial=100,Tick=w.Tick+1});
       phase=2;due=w.Tick+4;return;
     }
     if(phase==2)
     {
       int box=Leased(grid);var held=seat.Held;
       log($"MANUAL_VAULT_DRAG guarded={guarded} box={box} held={held?.Item.TagOf(Tag)}");
       if((guarded&&(box!=4||held is not null))||(!guarded&&(box!=3||held?.Item.TagOf(Tag)!=token)))
       {End("pass=False native drag did not match control expectation");return;}
       if(!guarded)w.Commands.Enqueue(new ReturnHeld{Serial=101,Tick=w.Tick+1});
       phase=3;due=w.Tick+4;return;
     }
     End($"pass={Leased(grid)==4&&Leased(bag)==0&&seat.Held is null&&w.Player.Money==baseCash} guarded={guarded} sameBox={Leased(grid)} buyer={Leased(bag)} cash={w.Player.Money} nativeReturnHeldUntouched=True");
   }
 }
}