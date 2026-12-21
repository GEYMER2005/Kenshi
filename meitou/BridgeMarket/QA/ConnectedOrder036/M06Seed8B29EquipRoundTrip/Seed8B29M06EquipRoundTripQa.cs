using System;
using System.IO;
using System.Linq;
using System.Numerics; using System.Security.Cryptography; using System.Collections.Generic;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class Seed8B29M06EquipRoundTripQa:IMod
{
 const string ExpectedSha="8B29A700445E169A5C994A68B38171FC6FA4F4A62C69C879EEF1861FEB008889";
 const string Context="fixtureOnly=True noHydration=True noIdentityMint=True noAppointment=True noSave=True noMedicalAction=True noProductAuthority=True";
 static bool SameSeed(string save){
   try{
     var file=Path.Combine(save,"quick.save");
     if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return false;
     using var input=File.OpenRead(file);
     return Convert.ToHexString(SHA256.HashData(input))==ExpectedSha;
   }catch(IOException){return false;}catch(UnauthorizedAccessException){return false;}
 }
 public void Initialize(ModContext ctx){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var data=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
   if(Environment.GetEnvironmentVariable("BRIDGE_QA_EQUIP_ROUNDTRIP")!="8B29-player659-to-shek664-and-back"||Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="native_8b29_m06_equip_roundtrip"||save is null||data is null||
      !Path.IsPathFullyQualified(save)||!Path.IsPathFullyQualified(data)||Path.GetFileName(save)!="Bridge-QA-Limits"||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(data))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(data)))!.StartsWith("tz06-m06-8b29-equip-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(data,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase)||
      !SameSeed(save))return;
   ctx.AddSystem("native-8b29-m06-equip-roundtrip",_=>new Probe(save,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const ulong PlayerId=3681820066925510659UL, SecondNpc=3681820066925510664UL;
   const string Pack="1012-gamedata.base", Owner="11624-Dialogue (10).mod";
   long next;
   bool ended;
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
        w.Characters.Phase!=TablePhase.SlowWorld||w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active)return;
     next=w.Tick+300;
     if(!SameSeed(save)){ended=true;log($"M06_8B29_REFUSED archiveSHAChanged=True noSnapshot=True {Context}");return;}
     // All duplicate anchors are intentionally counted, not deduplicated. A recursive
     // graph edge repeated from another registry quarantines that subtree.
     var grids=new Dictionary<Inventory,int>(ReferenceEqualityComparer.Instance);
     var items=new Dictionary<ItemInstance,int>(ReferenceEqualityComparer.Instance);
     var visited=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
     int budget=120000;
     bool complete=true;
     void Item(ItemInstance item,int depth){
       if(--budget<0){complete=false;return;}
       items[item]=items.GetValueOrDefault(item)+1;
       if(item.Contents is {} g) Grid(g,depth+1);
     }
     void Grid(Inventory grid,int depth){
       if(--budget<0||depth>8){complete=false;return;}
       grids[grid]=grids.GetValueOrDefault(grid)+1;
       if(!visited.Add(grid)){
          // Even when item iteration is memoized, any repeated parent is relevant
          // to candidate-path uniqueness and never silently ignored below.
          return;
       }
       foreach(var item in grid.Items)Item(item,depth);
     }
     for(int slot=0;slot<w.Characters.Next.Length;slot++){
       if(w.Characters.Cold(slot) is not {} cold)continue;
       if(cold.Inventory is {} g)Grid(g,0);
       if(cold.Mouth is {} mouth)Item(mouth,0);
     }
     foreach(var f in w.Fixtures.All)if(f.Contents is {} g)Grid(g,0);
     foreach(var m in w.Machines.All)if(m.Storage is {} g)Grid(g,0);
     foreach(var squad in w.Squads.All)if(squad.Shop?.Stock is {} g)Grid(g,0);
     foreach(var ground in w.GroundItems.All)Item(ground.Item,0);
     foreach(var seat in w.Players.Seats)if(seat.Held is {} held)Item(held.Item,0);
     if(!complete){log($"WEND_CIV_WORN_WAIT tick={w.Tick} why=live-reference-budget-or-depth unknownNotZero=True {Context}");return;}
     if(!complete){log($"M06_8B29_WAIT tick={w.Tick} why=graph-incomplete noSnapshot=True {Context}");return;}
     if(!Bind(PlayerId,true,out var from,out var source,out var playerActor)||
        !Bind(SecondNpc,false,out var to,out var target,out var npcActor)){
       log($"M06_8B29_EQUIP_WAIT tick={w.Tick} why=stable-actor-or-native-free-state-not-attested {Context}");
       if(w.Tick>=2300)Finish(false,"actor not qualified");return;
     }
     if(ReferenceEquals(source,target)||target.Backpack is not null||source.Backpack is not {Record:Pack,Quantity:1,Section:"backpack_attach",Contents:{} inner} pack||
        pack.Unique||!string.IsNullOrEmpty(pack.Tags)||source.Items.Count(x=>ReferenceEquals(x,pack))!=1||
        items.GetValueOrDefault(pack)!=1||grids.GetValueOrDefault(source)!=1||grids.GetValueOrDefault(target)!=1||
        grids.GetValueOrDefault(inner)!=1||inner.Items.Count!=2||
        inner.Items.Count(x=>x.Record=="1914-gamedata.base")!=1||inner.Items.Count(x=>x.Record=="583-gamedata.base")!=1||
        inner.Items.Any(x=>x.Quantity!=1||x.Contents is not null||!string.IsNullOrEmpty(x.Tags)||items.GetValueOrDefault(x)!=1)){
       Finish(false,"exact old worn pack / both nested unaliased lots or empty target slot not attested");return;
     }
     if(target.Items.Count(x=>x.Record=="209-gamedata.base"&&x.Quantity==1&&
        BitConverter.SingleToInt32Bits(x.Charges)==1110704128&&BitConverter.SingleToInt32Bits(x.MaxCharges)==1125515264&&
        string.IsNullOrEmpty(x.Tags)&&items.GetValueOrDefault(x)==1)!=1){
       Finish(false,"same exact untouched native partially used NPC kit not attested");return;
     }
     var playerSquads=w.Squads.All.Where(x=>x.Members.Contains(from)).Take(2).ToArray();
     var npcSquads=w.Squads.All.Where(x=>x.Members.Contains(to)).Take(2).ToArray();
     if(playerSquads.Length!=1||npcSquads.Length!=1||ReferenceEquals(playerSquads[0],npcSquads[0])){
       Finish(false,"purse or actor squad ambiguity");return;
     }
     long playerMoney=w.Player.Money,npcMoney=npcSquads[0].Money;
     var sourceBefore=source.Items.ToArray();var targetBefore=target.Items.ToArray();var nestedBefore=inner.Items.ToArray();
     var beforeNested=nestedBefore.Select(Bits).ToArray();
     var beforeSource=sourceBefore.Where(x=>!ReferenceEquals(x,pack)).Select(Bits).ToArray();
     var beforeTarget=targetBefore.Select(Bits).ToArray();
     var packBefore=Bits(pack);
     var x0=pack.X;var y0=pack.Y;var section0=pack.Section;var rotation0=pack.Rotated;
     long at=w.Tick;
     static object Bits(ItemInstance x)=>new{x.Record,x.Type,x.MaterialId,x.CompanyId,x.ColourId,x.Tags,x.Mark,x.Level,
       x.Quantity,x.Quality,x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,x.ItemFunction,
       Charges=BitConverter.SingleToInt32Bits(x.Charges),MaxCharges=BitConverter.SingleToInt32Bits(x.MaxCharges),
       x.LimbDamage,x.LimbWear,x.LimbStun,x.Rotated,x.Section,x.X,x.Y,x.StackLimit,x.Width,x.Height,x.Contents};
     static bool SameRefs(Inventory g,ItemInstance[] a)=>g.Items.Count==a.Length&&g.Items.Zip(a).All(x=>ReferenceEquals(x.First,x.Second));
     bool Nested()=>ReferenceEquals(pack.Contents,inner)&&SameRefs(inner,nestedBefore)&&!inner.Items.Select(Bits).Except(beforeNested).Any()&&
         inner.Items.Select(Bits).SequenceEqual(beforeNested);
     bool OtherStock()=>source.Items.Where(x=>!ReferenceEquals(x,pack)).Select(Bits).SequenceEqual(beforeSource)&&
          target.Items.Where(x=>!ReferenceEquals(x,pack)).Select(Bits).SequenceEqual(beforeTarget);
     bool Unchanged()=>w.Tick==at&&w.Player.Money==playerMoney&&npcSquads[0].Money==npcMoney&&Nested()&&OtherStock();
     bool PreState()=>Unchanged()&&SameRefs(source,sourceBefore)&&SameRefs(target,targetBefore)&&ReferenceEquals(source.Backpack,pack)&&
          target.Backpack is null&&Bits(pack).Equals(packBefore);
     if(!PreState()){Finish(false,"captured inventory graph became stale before operation");return;}
     log($"M06_8B29_EQUIP_BEFORE tick={at} from={PlayerId} to={SecondNpc} exactRecord={Pack} nested={string.Join("|",beforeNested.Select(x=>x.ToString()))} money={playerMoney}/{npcMoney} {Context}");
     bool wornOnNpc=false,returnedByNative=false,exactAfter=false,restored=false;
     string fault="none";
     try{
       if(!source.Remove(pack)||source.Items.Any(x=>ReferenceEquals(x,pack)))fault="native-source-remove";
       else if(!InventoryCommands.TryEquip(target,pack,npcActor))fault="native-target-equip-refused";
       else if(!ReferenceEquals(target.Backpack,pack)||target.Items.Count(x=>ReferenceEquals(x,pack))!=1||
               source.Backpack is not null||!Unchanged())fault="native-target-postcondition";
       else{
          wornOnNpc=true;
          log($"M06_8B29_EQUIP_CONTACT tick={at} exactNpcWorn=True nativeEquip=True sameNestedRefs=True items=2 noPurseChange=True {Context}");
          if(!target.Remove(pack)||target.Items.Any(x=>ReferenceEquals(x,pack)))fault="native-target-remove";
          else if(!InventoryCommands.TryEquip(source,pack,playerActor)||!ReferenceEquals(source.Backpack,pack)||
                  source.Items.Count(x=>ReferenceEquals(x,pack))!=1||target.Backpack is not null||!Unchanged())fault="native-player-equip-return-refused-or-postcondition";
          else {
             returnedByNative=true;
             // Equip appends. Restore the original position in the same list without
             // creating an object or reattaching it to a new source.
             int atIndex=source.Items.FindIndex(i=>ReferenceEquals(i,pack));
             int oldIndex=Array.FindIndex(sourceBefore,i=>ReferenceEquals(i,pack));
             if(atIndex!=oldIndex){source.Items.RemoveAt(atIndex);source.Items.Insert(oldIndex,pack);}
             RestoreFields();
             exactAfter=PreState();
             if(!exactAfter)fault="native-return-not-exact";
          }
       }
     }catch(Exception e){fault=e.GetType().Name;}
     finally{
       if(!exactAfter){
         try{
           // No nested item setter is used. If a nested or external reference changes,
           // the original state cannot be guaranteed: report unsafe and discard copy.
           source.Items.Clear();source.Items.AddRange(sourceBefore);
           target.Items.Clear();target.Items.AddRange(targetBefore);
           RestoreFields();
           restored=PreState();
         }catch(Exception e){fault+="|rollback-"+e.GetType().Name;}
       }
     }
     Finish(wornOnNpc&&returnedByNative&&exactAfter,
        $"nativeNpcEquip={wornOnNpc} nativePlayerReturn={returnedByNative} exactOriginalGraph={exactAfter} failureRestore={restored} fault={fault} sameNativeTick={w.Tick==at} quickShaMatches={SameSeed(save)} discardOnFailure={!exactAfter} noRenderRefresh=True");
     return;

     void RestoreFields(){pack.Section=section0;pack.X=x0;pack.Y=y0;pack.Rotated=rotation0;}
     void Finish(bool pass,string state){ended=true;log($"M06_8B29_EQUIP_END pass={pass} {state} {Context}");}
     bool Bind(ulong stable,bool isPlayer,out CharacterId id,out Inventory inventory,out CharacterCold actor){
       id=w.LastingIds.Find(new(stable));inventory=null!;actor=null!;
       if(id.IsNone||!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
          w.Characters.Cold(slot) is not {Inventory:{} root,Medical:{Dead:false,Incapacitated:false}} c||
          c.LastingId.Value!=stable||c.IsPlayer!=isPlayer||
          (isPlayer?c.Faction!=w.Player.Faction:p.Data.FactionId(c.Faction)!=Owner)||
          c.IsImprisoned||c.InCombat||c.Fleeing||!c.Carrying.IsNone||!c.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,slot))return false;
       var exactActor=id;var members=w.Squads.All.Where(s=>s.Members.Contains(exactActor)).Take(2).ToArray();
       if(members is not [var squad]||squad.Id!=c.SquadId||squad.Faction!=c.Faction)return false;
       var pos=w.Characters.Next[slot].Position;
       if(!active.Contains(WorldLayout.ZoneOf(pos.X,pos.Z)))return false;
       if(!isPlayer&&(squad.Shop is not null||squad.Ai?.Contract is not null||c.Jobs.Count!=0||c.OrderQueue.Count!=0||c.Age<0.9f||
          c.Running?.Row.ToString()!="StayInHome"))return false;
       inventory=root;actor=c;return true;
     }
   }
 }
}
