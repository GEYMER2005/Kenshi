using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class SquinMountedWindowsQa : IMod
{
 const string Context="readOnly=True noHydration=True noEnsure=True noRights=True noMove=True archiveRead=False";
 public void Initialize(ModContext ctx){
   var env=Environment.GetEnvironmentVariable("LEB_QA_SQUIN_PROFILE");
   var data=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="native_squin_fresh_mounted_windows"||
      env is null||data is null||!Path.IsPathFullyQualified(env)||!Path.IsPathFullyQualified(data)||
      !string.Equals(Path.GetFullPath(env),Path.GetFullPath(data),StringComparison.OrdinalIgnoreCase)||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(env))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(env)))!.StartsWith("tz06-m07-squin-",StringComparison.Ordinal))return;
   var args=Environment.GetCommandLineArgs();
   if(args.Count(a=>a=="--new-game")!=1||args.Contains("--load")||args.Contains("--continue")||args.Contains("--no-population"))return;
   int n=Array.IndexOf(args,"--new-game");
   if(n+1>=args.Length||!string.Equals(args[n+1],"Wanderer",StringComparison.Ordinal))return;
   ctx.AddSystem("native-squin-fresh-mounted-windows",_=>new Probe(ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log):ITickSystem
 {
   const string TownRecord="1079-gamedata.base", TownOwner="11624-Dialogue (10).mod";
   sealed record Authored(string Key,string Record,Vector3 Position,int Owner,bool HostDestroyed,string Host,bool Direct);
   long next;
   long? firstWindow,lastWindow;
   int windows,changes,positiveSamples;
   readonly HashSet<string> reportedMounts=new(StringComparer.Ordinal);
   string? lastRaw;
   bool ended;
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
        w.Start.Kind!=WorldStartKind.NewGame||w.Start.SaveFolder is not null||
        w.SystemOf<PopulationSystem>() is not {} p||w.SystemOf<ProductionSystem>() is not {} production||w.ActiveZones is not {} active)return;
     next=w.Tick+120;
     var matches=p.Data.Sites.Where(s=>s.Town.Id==TownRecord).Take(2).ToArray();
     if(matches is not [var mapped]){log($"M07_SQUIN_WAIT nativeSiteMatches={matches.Length} unknownNotZero=True {Context}");return;}
     int townFaction=p.Data.FactionOfSite(mapped.Index);
     bool loaded=p.StatusOf(mapped.Index).ToString()=="Loaded", townZone=active.Contains(WorldLayout.ZoneOf(mapped.Position.X,mapped.Position.Z));
     if(!loaded||!townZone||p.Data.FactionId(townFaction)!=TownOwner){
       log($"M07_SQUIN_WAIT tick={w.Tick} nativeLoaded={loaded} activeTownZone={townZone} owner={p.Data.FactionId(townFaction)??"unknown"} unknownNotZero=True {Context}");return;
     }
     double hours=w.GameHours;
     if(!double.IsFinite(hours)||hours<0){log($"M07_SQUIN_WINDOW_WAIT clockUnknown=True {Context}");return;}
     long window=(long)Math.Floor(hours/6d);
     if(lastWindow.HasValue&&window<lastWindow.Value){
       log($"M07_SQUIN_WINDOWS_END clockWentBackward=True noInference=True windows={windows} {Context}");ended=true;return;
     }
     firstWindow??=window;
     var nowRaw=string.Join("|",w.Machines.All.Where(m=>m.Data.IsStorage&&!m.Data.IsProducer&&!m.ShopStock&&m.Storage is not null&&active.Contains(WorldLayout.ZoneOf(m.Position.X,m.Position.Z)))
         .Select(m=>$"{m.Site}:{m.Data.Id}")
         .Order(StringComparer.Ordinal));
     bool changed=lastRaw is not null&&lastRaw!=nowRaw;
     bool newWindow=lastWindow!=window;
     if(!changed&&!newWindow)return;
     // Negative windows require a complete local read, which may fail later.
     var authored=mapped.Buildings.SelectMany(h=>{
       int owner=p.Data.LevelOwnerOf(h,townFaction);
       bool destroyed=w.Fixtures.IsDestroyed(h);
       return h.LayoutBuildings.Select(d=>new Authored(d.Id,d.RecordId,d.Position,owner,destroyed,h.Key,false))
         .Prepend(new(h.Key,h.BuildingId,h.Position,owner,destroyed,h.Key,true));
     }).Where(r=>!string.IsNullOrEmpty(r.Key)&&production.Data(r.Record) is {IsStorage:true,IsProducer:false}).ToArray();
     var byKey=authored.GroupBy(x=>x.Key,StringComparer.Ordinal).ToDictionary(x=>x.Key,x=>x.ToArray(),StringComparer.Ordinal);
     var allMachines=w.Machines.All.ToArray();
     var storage=allMachines.Where(m=>m.Data.IsStorage&&!m.Data.IsProducer).ToArray();
     var fixtures=w.Fixtures.All.Select(f=>f.Contents).OfType<Inventory>().ToHashSet(ReferenceEqualityComparer.Instance);
     var projections=w.Squads.All.Select(s=>s.Shop?.Stock).OfType<Inventory>().ToHashSet(ReferenceEqualityComparer.Instance);
     var actorGrids=Enumerable.Range(0,w.Characters.Next.Length).Select(i=>w.Characters.Cold(i)?.Inventory).OfType<Inventory>()
        .SelectMany(g=>new[]{g,g.Backpack?.Contents}).OfType<Inventory>().ToHashSet(ReferenceEqualityComparer.Instance);
     // Direct fixture/shop/actor grids and anything reachable as a nested grid
     // cannot be treated as an independent mounted production inventory.
     var nested=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
     var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
     int budget=120000;
     bool complete=true;
     void ScanItem(ItemInstance i,int depth){
       if(--budget<0){complete=false;return;}
       if(i.Contents is {} g){nested.Add(g);ScanGrid(g,depth+1);}
     }
     void ScanGrid(Inventory g,int depth){
       if(depth>8||--budget<0){complete=false;return;}
       if(!seen.Add(g))return;
       foreach(var i in g.Items){if(!complete)return;ScanItem(i,depth);}
     }
     foreach(var g in fixtures.Concat(projections).Concat(actorGrids).OfType<Inventory>())ScanGrid(g,0);
     foreach(var m in allMachines)if(m.Storage is {} g)ScanGrid(g,0);
     foreach(var ground in w.GroundItems.All)ScanItem(ground.Item,0);
     foreach(var seat in w.Players.Seats)if(seat.Held is {} held)ScanItem(held.Item,0);
     for(int slot=0;slot<w.Characters.Next.Length;slot++)if(w.Characters.Cold(slot)?.Mouth is {} i)ScanItem(i,0);
     if(!complete){log($"M07_SQUIN_WAIT nativeLoaded=True liveGraphComplete=False unknownNotZero=True {Context}");return;}
     var liveBySite=storage.Where(m=>!string.IsNullOrEmpty(m.Site)).GroupBy(x=>x.Site,StringComparer.Ordinal).ToDictionary(x=>x.Key!,x=>x.ToArray(),StringComparer.Ordinal);
     int accepted=0, authoredUnloaded=0, conflicts=0;
     foreach(var item in byKey.OrderBy(k=>k.Key,StringComparer.Ordinal)){
       var key=item.Key;
       var prefix=ProductionSystem.TownWorkPrefix+key;
       if(item.Value is not [var placement]){
         conflicts++;log($"M07_SQUIN_STORAGE tick={w.Tick} key={key} representation=TownWork gate=duplicate-authored-key liveQty=unknown {Context}");continue;
       }
       if(!liveBySite.TryGetValue(prefix,out var present)){
         authoredUnloaded++;
         log($"M07_SQUIN_STORAGE tick={w.Tick} key={key} host={placement.Host} definition={placement.Record} representation=TownWork machine=absent liveQty=unknown authoredOnly=True {Context}");continue;
       }
       var exact=present.Length==1?present[0]:null;
       if(exact is null||liveBySite.ContainsKey(key)){
         conflicts++;log($"M07_SQUIN_STORAGE tick={w.Tick} key={key} representation=TownWork gate=duplicate-or-conflicting-world-site liveQty=unknown {Context}");continue;
       }
       var nativeOwner=p.Data.FactionId(placement.Owner);
       var matchOwner=!string.IsNullOrEmpty(nativeOwner)&&placement.Owner>=0&&placement.Owner!=w.Player.Faction&&
           production.OwnTownMachineOf(w,key,placement.Owner)==prefix;
       string? denial=placement.HostDestroyed?"authored-host-destroyed":
         !active.Contains(WorldLayout.ZoneOf(placement.Position.X,placement.Position.Z))?"authored-zone-inactive":
         !matchOwner?"native-owner-unknown-or-mismatch":
         exact.Site!=prefix||exact.Data.Id!=placement.Record||Vector3.DistanceSquared(exact.Position,placement.Position)>0.25f?"native-record-key-position-mismatch":
         DenyGrid(exact.Storage,exact.ShopStock);
       if(denial is not null){conflicts++;log($"M07_SQUIN_STORAGE tick={w.Tick} key={key} representation=TownWork gate={denial} liveQty=unknown {Context}");continue;}
       Emit(key,prefix,placement.Record,nativeOwner!,exact.Storage!,"TownWork");
     }
     foreach(var exact in storage.Where(x=>!string.IsNullOrEmpty(x.Site)&&!x.Site!.StartsWith(ProductionSystem.TownWorkPrefix,StringComparison.Ordinal))){
       string key=exact.Site!;
       var b=w.Buildings.Find(key);
       if(b is null||b.TownSiteIndex!=mapped.Index)continue;
       var owner=p.Data.FactionId(b.Owner);
       string? denial=liveBySite[key].Length!=1||liveBySite.ContainsKey(ProductionSystem.TownWorkPrefix+key)?"key-conflict":
         !b.TownBuilt||!b.Complete||b.Destroyed||b.Stowed||!active.Contains(b.Zone)?"native-world-building-ineligible":
         string.IsNullOrEmpty(owner)||b.Owner<0||b.Owner==w.Player.Faction?"native-owner-unknown-or-player":
         b.Id!=key||b.Record!=exact.Data.Id||Vector3.DistanceSquared(b.Position,exact.Position)>0.25f?"live-world-record-key-position-mismatch":
         DenyGrid(exact.Storage,exact.ShopStock);
       if(denial is not null){conflicts++;log($"M07_SQUIN_STORAGE tick={w.Tick} key={key} representation=WorldBuilding gate={denial} liveQty=unknown {Context}");continue;}
       Emit(key,key,b.Record,owner!,exact.Storage!,"WorldBuilding");
     }
     lastRaw=nowRaw;
     if(newWindow){lastWindow=window;windows++;}
     if(changed)changes++;
     if(accepted>0)positiveSamples++;
     string period=(window%4) switch{0=>"night",1=>"morning",2=>"afternoon",_=>"evening"};
     log($"M07_SQUIN_WINDOW tick={w.Tick} hours={hours:R} window={window} period={period} newWindow={newWindow} rawMountSetChanged={changed} authoredSlots={authored.Length} mountedAttested={accepted} unmountedUnknown={authoredUnloaded} noCausalClaim=True {Context}");
     log($"M07_SQUIN_STORAGE_END tick={w.Tick} town={mapped.Town.Id} townSite={mapped.Index} authoredCandidates={authored.Length} authoredUnmounted={authoredUnloaded} mountedAttested={accepted} rejected={conflicts} unknownNotCountedAsZero=True {Context}");
     if(windows>=5||window-firstWindow>=5){
        log($"M07_SQUIN_WINDOWS_END tick={w.Tick} windows={windows} firstWindow={firstWindow} lastWindow={lastWindow} rawChanges={changes} positiveSamples={positiveSamples} elapsedBounded=True noCausalClaim=True {Context}");
        ended=true;
     }
     string? DenyGrid(Inventory? grid,bool shop){
       if(shop||grid is null)return shop?"shop-projection-flag":"live-storage-missing";
       if(fixtures.Contains(grid)||projections.Contains(grid)||actorGrids.Contains(grid)||nested.Contains(grid)||
          allMachines.Count(m=>ReferenceEquals(m.Storage,grid))!=1)return "live-grid-aliased";
       return grid.Items.Any(i=>i.Quantity<=0||i.Contents is not null||string.IsNullOrEmpty(i.Record))?"physical-inventory-unsupported-nested-or-invalid":null;
     }
     void Emit(string key,string site,string record,string owner,Inventory grid,string kind){
       accepted++;
       if(reportedMounts.Add(site)){
          var reps=w.Squads.All.Where(s=>s.Town==mapped.Index&&p.Data.FactionId(s.Faction)==owner)
             .SelectMany(s=>s.Members).Distinct().Where(id=>w.Characters.TryResolveNext(id,out var slot)&&w.Characters.IsAlive(id)&&
               w.Characters.Cold(slot) is {IsPlayer:false,Medical:{Dead:false}} c&&p.Data.FactionId(c.Faction)==owner&&
               active.Contains(WorldLayout.ZoneOf(w.Characters.Next[slot].Position.X,w.Characters.Next[slot].Position.Z))).Take(2).ToArray();
          var actual=w.Machines.Find(site);
          log($"M07_SQUIN_MOUNT_OBSERVED tick={w.Tick} hours={hours:R} machineSite={site} exactNpcFaction={owner} livingLocalFactionMemberObserved={reps.Length>0} operators={actual?.Operators} operatorCauseUnverified=True noPersonalOwnershipClaim=True {Context}");
       }
       log($"M07_SQUIN_STORAGE tick={w.Tick} key={key} machineSite={site} definition={record} owner={owner} representation={kind} uniqueLiveGrid=True stacks={grid.Items.Count} physicalUnits={grid.Items.Sum(x=>(long)x.Quantity)} {Context}");
     }
   }
 }
}
