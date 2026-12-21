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

public sealed class Seed8B29M06ReadinessQa:IMod
{
 const string ExpectedSha="8B29A700445E169A5C994A68B38171FC6FA4F4A62C69C879EEF1861FEB008889";
 const string Context="readOnly=True noHydration=True noItemMove=True noIdentityMint=True noAppointment=True noStagingPermission=True";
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
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="native_8b29_m06_readiness"||save is null||data is null||
      !Path.IsPathFullyQualified(save)||!Path.IsPathFullyQualified(data)||Path.GetFileName(save)!="Bridge-QA-Limits"||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(data))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(data)))!.StartsWith("tz06-m06-8b29-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(data,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase)||
      !SameSeed(save))return;
   ctx.AddSystem("native-8b29-m06-readiness",_=>new Probe(save,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const ulong PlayerId=3681820066925510659UL, FirstNpc=3681820066925510663UL, SecondNpc=3681820066925510664UL;
   const string Pack="1012-gamedata.base", Owner="11624-Dialogue (10).mod";
   long next;
   bool ended;
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
        w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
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
     bool observedPlayer=Observe(PlayerId,true);
     bool observedFirst=Observe(FirstNpc,false);
     bool observedSecond=Observe(SecondNpc,false);
     bool all=observedPlayer&&observedFirst&&observedSecond;
     bool sha=SameSeed(save);
     log($"M06_8B29_END tick={w.Tick} allActorsBound={all} playerBound={observedPlayer} npc1Bound={observedFirst} npc2Bound={observedSecond} quickShaMatches={sha} quickSha={ExpectedSha} unloadedCopiesNotAttested=True {Context}");
     if(all||!sha||w.Tick>=2300)ended=true;
     return;

     bool Observe(ulong stable,bool isPlayer){
       var id=w.LastingIds.Find(new(stable));
       if(id.IsNone||!w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
          w.Characters.Cold(slot) is not {Inventory:{} root} c||c.LastingId.Value!=stable||c.IsPlayer!=isPlayer||
          (isPlayer?c.Faction!=w.Player.Faction:p.Data.FactionId(c.Faction)!=Owner)){
         log($"M06_8B29_ACTOR tick={w.Tick} actor={stable} exactBound=False expectedPlayer={isPlayer} {Context}");return false;
       }
       var members=w.Squads.All.Where(s=>s.Members.Contains(id)).Take(2).ToArray();
       if(members is not [var squad]||squad.Id!=c.SquadId||squad.Faction!=c.Faction){
         log($"M06_8B29_ACTOR tick={w.Tick} actor={stable} exactBound=False squadAliasOrMismatch=True {Context}");return false;
       }
       var pos=w.Characters.Next[slot].Position;
       if(!active.Contains(WorldLayout.ZoneOf(pos.X,pos.Z))){
         log($"M06_8B29_ACTOR tick={w.Tick} actor={stable} exactBound=False activeZone=False {Context}");return false;
       }
       var backpack=root.Backpack;
       var worn=backpack?.Contents;
       bool exactWorn=backpack is {Quantity:1,Section:"backpack_attach"}&&worn is not null&&!ReferenceEquals(worn,root)&&
          root.Items.Count(x=>ReferenceEquals(x,backpack))==1&&items.GetValueOrDefault(backpack)==1&&
          grids.GetValueOrDefault(root)==1&&grids.GetValueOrDefault(worn)==1;
       string role=c.Running?.Row.ToString()??"unknown";
       bool eligible=!isPlayer&&squad.Shop is null&&squad.Ai?.Contract is null&&
          c.Medical is {Dead:false,Incapacitated:false}&&!c.IsImprisoned&&!c.InCombat&&!c.Fleeing&&
          c.Jobs.Count==0&&c.OrderQueue.Count==0&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&
          !CarrySystem.Asleep(w.Characters,slot)&&c.Age>=0.9f&&role is ("RelaxInTownPackage" or "StayInHome" or "Shopping");
       var allRows=new List<(string Path,ItemInstance Item,bool Unique)>();
       int left=512; bool census=true;
       var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
       void ReadGrid(Inventory grid,string path,int depth,bool parentUnique){
         if(depth>8||!seen.Add(grid)){census=false;return;}
         bool unique=parentUnique&&grids.GetValueOrDefault(grid)==1;
         for(int k=0;k<grid.Items.Count;k++){
           if(--left<0){census=false;return;}
           var item=grid.Items[k];string child=path+"/"+k;bool itemUnique=unique&&items.GetValueOrDefault(item)==1;
           allRows.Add((child,item,itemUnique));
           if(item.Contents is {} g)ReadGrid(g,child,depth+1,itemUnique);
         }
       }
       ReadGrid(root,"root",0,true);
       var kits=allRows.Where(x=>x.Unique&&x.Item.ItemFunction==ItemInfo.FirstAidKitFunction&&x.Item.Quantity>0&&
          x.Item.Charges>0&&float.IsFinite(x.Item.Charges)&&string.IsNullOrEmpty(x.Item.Tags)).ToArray();
       var food=allRows.Where(x=>x.Unique&&x.Item.IsFood&&x.Item.Quantity>0&&string.IsNullOrEmpty(x.Item.Tags)).ToArray();
       string wear=backpack is null?"absent":exactWorn?"unique":"unknown-alias-or-slot";
       log($"M06_8B29_ACTOR tick={w.Tick} actor={stable} exactBound=True player={isPlayer} record={c.RecordId} faction={p.Data.FactionId(c.Faction)} squad={squad.Id} role={role} eligibleCurrentFlags={eligible} wearer={wear} pack={backpack?.Record} exactExpectedLargePack={isPlayer&&exactWorn&&backpack?.Record==Pack} bodyRootUnique={grids.GetValueOrDefault(root)==1} censusComplete={census} ordinaryKit={(census?kits.Length.ToString():"unknown")} ordinaryFood={(census?food.Length.ToString():"unknown")} freeFoodNotAsserted=True {Context}");
       foreach(var row in allRows){
         var x=row.Item;
         log($"M06_8B29_LOT tick={w.Tick} actor={stable} graphPath={row.Path} record={x.Record} units={x.Quantity} qBits={BitConverter.SingleToInt32Bits(x.Charges)} maxBits={BitConverter.SingleToInt32Bits(x.MaxCharges)} slot={x.Section} x={x.X} y={x.Y} packObject={ReferenceEquals(x,backpack)} tagsPresent={!string.IsNullOrEmpty(x.Tags)} ordinaryFood={row.Unique&&x.IsFood&&string.IsNullOrEmpty(x.Tags)} ordinaryKit={row.Unique&&x.ItemFunction==ItemInfo.FirstAidKitFunction&&string.IsNullOrEmpty(x.Tags)} liveReferenceUnique={row.Unique} {Context}");
       }
       return census;
     }
   }
 }
}
