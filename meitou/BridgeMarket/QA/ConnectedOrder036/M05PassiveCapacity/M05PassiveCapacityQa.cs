using System;
using System.IO;
using System.Security.Cryptography;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation.Carrying;
using System.Linq;
using System.Collections.Generic;
using Meitou.Data.World;
using Meitou.Data.Save;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class M05PassiveCapacityQa : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="m05_passive_capacity_observer"&&save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))=="profile"&&Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)&&Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal)&&ExactSeed(save))
       c.AddSystem("m05-passive-capacity-observer",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
   static bool ExactSeed(string save){try{using var f=File.OpenRead(Path.Combine(save,"quick.save"));return Convert.ToHexString(SHA256.HashData(f))=="8B29A700445E169A5C994A68B38171FC6FA4F4A62C69C879EEF1861FEB008889";}catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}}
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const string Owner="11624-Dialogue (10).mod", Alternate="1233-gamedata.base";
   static readonly (string Id,string Owner,string? Depot)[] Scope=[("15",Owner,"3-zone18.35-INGAME"),("17",Owner,"4-zone18.35-INGAME")];
   const string Suffix="noAuthorityGranted=True";
   sealed record Local(string Id,ulong Stable,CharacterId Actor,object Purse,long Cats,Inventory Projection,
       Dictionary<string,Inventory> Shelves,string? Source,Inventory? SourceRef,string[] Candidates,bool Exact);
   long next;
   bool archiveDone;
   bool ended;
   static void ReadArchive(string save,Action<string> log)
   {
     try{
       var archive=SaveGame.Load(save);
       foreach(var cfg in Scope.Where(x=>x.Depot is not null)){
         string key=cfg.Depot!;
         var hits=archive.Zones.Values.Where(zone=>zone.BuildingList is not null)
            .SelectMany(zone=>zone.BuildingList!.Instances.Where(i=>i.Id==key).Select(i=>(Zone:zone,Instance:i))).Take(2).ToArray();
         if(hits is not [var hit]){log($"FIVE_COUNTER_ARCHIVE depot={key} matches={hits.Length} archiveOnly=True liveAttested=False {Suffix}");continue;}
         var links=hit.Instance.States.ToHashSet(StringComparer.Ordinal);
         var records=hit.Zone.File.Records.Where(x=>links.Contains(x.StringId)).ToArray();
         var owners=records.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding).ToArray();
         var inventories=records.Where(x=>x.RecordType==FcsRecordType.InventoryState).ToArray();
         bool exactOwner=links.Count==hit.Instance.States.Count&&owners is [var o]&&o.Strings.GetValueOrDefault("owner faction ID")==cfg.Owner;
         string units="unknown";
         if(exactOwner&&inventories is [var inventory]){
           var rows=SaveInventory.Read(hit.Zone.File,inventory);
           if(rows.All(x=>x.Section=="backpack_content"&&x.Quantity>0&&x.Contents is null))
              units=rows.Sum(x=>(long)x.Quantity).ToString();
         }
         log($"FIVE_COUNTER_ARCHIVE depot={key} nativeRecord={hit.Instance.Target} ownerMatch={exactOwner} inventoryRecords={inventories.Length} plainUnits={units} archiveOnly=True liveAttested=False {Suffix}");
       }
     }catch(Exception e) when(e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException){
        log($"FIVE_COUNTER_ARCHIVE archiveOnly=True liveAttested=False readFailure={e.GetType().Name} {Suffix}");
     }
   }

   void Capacity(World w, Local shop, Inventory? otherDepot)
   {
     const string tag="M05_CAPACITY";
     var all=w.Squads.All.Select(q=>q.Shop).Where(q=>q is not null).ToArray();
     var saleGrids=all.SelectMany(q=>q!.Containers).Select(k=>w.Fixtures.Find(k)?.Contents).OfType<Inventory>()
         .Concat(all.Select(q=>q!.Stock)).ToHashSet<Inventory>(ReferenceEqualityComparer.Instance);
     var stores=w.Machines.All.Select(g=>g.Storage).OfType<Inventory>().ToHashSet<Inventory>(ReferenceEqualityComparer.Instance);
     if(shop.SourceRef is {} d&&ReferenceEquals(d,otherDepot)){
       log($"{tag}_END shop={shop.Id} verdict=unknown-depot-alias proof50From100=False noAuthorityGranted=True");return;
     }
     var shelf=shop.Shelves.Values.ToArray();
     var stock=shelf.Concat(new[]{shop.SourceRef}.OfType<Inventory>()).ToArray();
     if(!Graph(stock,out var gi,out var ii)){
       log($"{tag}_END shop={shop.Id} verdict=unknown-physical-overlap proof50From100=False noAuthorityGranted=True");return;
     }
     var eligible=shelf.SelectMany(x=>x.Items).Where(PlainGoodsIdentity.Eligible).ToArray();
     var depot=shop.SourceRef?.Items.Where(PlainGoodsIdentity.Eligible).ToArray();
     var shelfCandidates=eligible.GroupBy(x=>x.Record,StringComparer.Ordinal).SelectMany(g=>{
       var set=new List<ItemInstance>();
       foreach(var i in g){if(!set.Any(x=>PlainGoodsIdentity.CanCompare(x,i)))set.Add(i);}
       return set;
     }).Select(x=>(Item:x,Shelf:eligible.Where(y=>PlainGoodsIdentity.CanCompare(x,y)).Sum(y=>(long)y.Quantity),
         Depot:depot?.Where(y=>PlainGoodsIdentity.CanCompare(x,y)).Sum(y=>(long)y.Quantity)))
       .OrderByDescending(x=>x.Shelf==30&&x.Depot==70).ThenByDescending(x=>x.Shelf+(x.Depot??0))
       .ThenBy(x=>x.Item.Record,StringComparer.Ordinal).Take(12).ToArray();
     var owner=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building=="18.35:"+shop.Id+"-rebirth-INGAME");
     int bi=w.Players.Seats[0].Selection.Count==1&&w.Characters.TryResolveNext(w.Players.Seats[0].Selection[0],out var b)?b:-1;
     var buyer=bi>=0?w.Characters.Cold(bi):null;
     var runners=new List<(string Label,ulong Id,Inventory Bag)>();
     var unproven=0;
     if(buyer is {IsPlayer:true,Inventory:{} bag})runners.Add(("buyer",buyer.LastingId.Value,bag));
     if(owner is not null&&bi>=0){
       var actors=w.Squads.All.Where(x=>x.Town==owner.Town&&x.Faction==owner.Faction&&x.Shop is null&&x.Ai?.Contract is null)
         .SelectMany(x=>x.Members).Distinct().Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out var slot)?slot:-1))
         .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is
           {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false},Inventory:not null} c&&
           c.Faction==owner.Faction&&c.OrderQueue.Count==0&&!CarrySystem.Asleep(w.Characters,x.Slot)&&
           System.Numerics.Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,w.Characters.Next[bi].Position)<=900*900).Take(128).ToArray();
       foreach(var a in actors){
          if(w.Characters.Cold(a.Slot) is not {Inventory:{} live} c||c.LastingId.Value==0||w.LastingIds.Find(c.LastingId)!=a.Id){unproven++;continue;}
          runners.Add(("existing-native-candidate-unassigned",c.LastingId.Value,live));
       }
     }
     var each=new List<(string Label,ulong Id,Inventory Bag,HashSet<Inventory> Grids,HashSet<ItemInstance> Items)>();
     foreach(var a in runners.Take(9))
       if(Graph([a.Bag],out var ag,out var ai))each.Add((a.Label,a.Id,a.Bag,ag,ai));
       else log($"{tag}_ACTOR shop={shop.Id} role={a.Label} stable={a.Id} detachedFit=unknown reason=inventory-graph-repeat");
     var bad=each.Where(x=>x.Grids.Overlaps(gi)||x.Items.Overlaps(ii)||
       x.Grids.Any(g=>saleGrids.Contains(g)||stores.Contains(g))||
       each.Any(y=>!ReferenceEquals(x.Grids,y.Grids)&&(x.Grids.Overlaps(y.Grids)||x.Items.Overlaps(y.Items)||x.Id==y.Id)))
       .Select(x=>x.Bag).ToHashSet<Inventory>(ReferenceEqualityComparer.Instance);
     log($"{tag}_SCOPE tick={w.Tick} shop={shop.Id} seller={shop.Stable} shelfGrids={shelf.Length} nativeDepot={(shop.SourceRef is null?"unknown":shop.Source)} "+
         $"actorObservations={each.Count} nativeCandidatesUnprovenId={unproven} aliasDenied={bad.Count} keeperBinding=unknown porterBinding=unknown "+
         $"roleAuthority=False movement=False hydrate=False writes=False detachedFitOnly=True");
     foreach(var q in shelfCandidates){
       log($"{tag}_LOT shop={shop.Id} record={q.Item.Record} stack={q.Item.StackLimit} box={q.Item.Width}x{q.Item.Height} shelf={q.Shelf} depot={q.Depot?.ToString()??"unknown"} exact30plus70={q.Shelf==30&&q.Depot==70} variantConservative=True");
       foreach(var a in each){
         if(bad.Contains(a.Bag)){
           log($"{tag}_ACTOR shop={shop.Id} role={a.Label} stable={a.Id} record={q.Item.Record} detachedFit=unknown reason=live-reference-overlap");continue;
         }
         var fit=Fit(a.Bag,q.Item,a.Grids,a.Items,saleGrids,stores);
         log($"{tag}_ACTOR shop={shop.Id} role={a.Label} stable={a.Id} record={q.Item.Record} wornPresent={a.Bag.Backpack?.Contents is not null} detachedFitUpTo50={fit?.ToString()??"unknown"} actualHandoffFit=False");
       }
     }
     log($"{tag}_END shop={shop.Id} observedVariants={shelfCandidates.Length} exactDepotLive={shop.SourceRef is not null} proof50From100=False noAuthorityGranted=True");
   }
   static bool Graph(IEnumerable<Inventory> roots,out HashSet<Inventory> grids,out HashSet<ItemInstance> items)
   {
     var inv=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
     var lot=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
     grids=inv;items=lot;
     return roots.All(Visit);
     bool Visit(Inventory g){
       if(!inv.Add(g)||inv.Count>512||g.Items.Count>4096)return false;
       foreach(var i in g.Items)
         if(!lot.Add(i)||lot.Count>8192||i.Contents is {} inside&&!Visit(inside))return false;
       return true;
     }
   }
   static int? Fit(Inventory original,ItemInstance sample,HashSet<Inventory> originalGraph,HashSet<ItemInstance> originalItems,
      HashSet<Inventory> projectedShelves,HashSet<Inventory> machineStorages)
   {
     try{
       if(sample.Mark!=StolenMark.None||!string.IsNullOrEmpty(sample.Tags)||!string.IsNullOrEmpty(sample.ModTag)||
          originalItems.Any(x=>x.Record==sample.Record)||PlainGoodsIdentity.CopyExact(sample) is null)return null;
       var clone=original.Copy();
       if(!Graph([clone],out var cg,out var ci)||cg.Overlaps(originalGraph)||ci.Overlaps(originalItems)||
          cg.Any(g=>projectedShelves.Contains(g)||machineStorages.Contains(g))||cg.Count!=originalGraph.Count||
          ci.Count!=originalItems.Count||(clone.Backpack?.Contents is null)!=(original.Backpack?.Contents is null))return null;
       for(int n=1;n<=50;n++){
          if(PlainGoodsIdentity.CopyExact(sample) is not {} detached||ReferenceEquals(detached,sample))return null;
          detached.Quantity=1;
          bool fit=clone.Add(detached);
          if(!Graph([clone],out var g,out var i)||g.Overlaps(originalGraph)||i.Overlaps(originalItems))return null;
          var count=i.Where(x=>PlainGoodsIdentity.CanCompare(x,sample)).Sum(x=>(long)x.Quantity);
          if(!fit)return count==n-1?n-1:null;
          if(count!=n)return null;
       }
       return 50;
     }catch(Exception e)when(e is InvalidOperationException or ArgumentException or NotSupportedException){return null;}
   }

   public void SlowWorld(World w)
   {
     if(ended||w.Tick<300||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
         w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
     next=w.Tick+300;
     if(!archiveDone){archiveDone=true; ReadArchive(save,log);}
     var observed=Scope.Select(x=>Read(x.Id,x.Owner,x.Depot)).OfType<Local>().ToArray();
     var invalid=new HashSet<string>(StringComparer.Ordinal);
     for(int i=0;i<observed.Length;i++)
       for(int j=i+1;j<observed.Length;j++){
          var a=observed[i]; var b=observed[j];
          bool purse=a.Actor!=b.Actor&&!ReferenceEquals(a.Purse,b.Purse)&&!ReferenceEquals(a.Purse,w.Player)&&!ReferenceEquals(b.Purse,w.Player);
          bool stable=a.Stable!=0&&b.Stable!=0&&a.Stable!=b.Stable;
          bool shelves=!ReferenceEquals(a.Projection,b.Projection)&&!a.Shelves.Keys.Intersect(b.Shelves.Keys,StringComparer.Ordinal).Any()&&
              !a.Shelves.Values.Any(x=>ReferenceEquals(x,b.Projection)||b.Shelves.Values.Any(y=>ReferenceEquals(x,y)))&&
              !b.Shelves.Values.Any(x=>ReferenceEquals(x,a.Projection));
          bool sourceClear=!Alias(a,b)&&!Alias(b,a);
          if(!purse||!stable||!shelves||!sourceClear){invalid.Add(a.Id);invalid.Add(b.Id);}
          log($"FIVE_COUNTER_PAIR tick={w.Tick} a={a.Id} b={b.Id} distinctPurses={purse} distinctStable={stable} physicalShelvesDisjoint={shelves} sourceNoObservedAlias={sourceClear} {Suffix}");
       }
     var qualified=observed.Where(x=>x.Exact&&x.Stable!=0&&!invalid.Contains(x.Id)&&x.Id is "15" or "17").Select(x=>x.Id).ToArray();
     log($"FIVE_COUNTER_THRESHOLD tick={w.Tick} sameOwnerPhysical={qualified.Length} observed={observed.Length} target=2 ids={string.Join(",",qualified)} met={qualified.Length==2} {Suffix}");
     foreach(var row in observed.Where(o=>o.Stable!=0&&!invalid.Contains(o.Id))) Capacity(w,row,observed.SingleOrDefault(o=>o.Id!=row.Id)?.SourceRef);
     log($"M05_CAPACITY_PROBE_END tick={w.Tick} exactScopeRows={observed.Length} proof50From100=False noAuthorityGranted=True");
     ended=true;
     return;
     bool Alias(Local a,Local b)=>a.SourceRef is {} g&&(
          a.Source==b.Source||ReferenceEquals(g,b.SourceRef)||ReferenceEquals(g,b.Projection)||b.Shelves.Values.Any(y=>ReferenceEquals(g,y)));
     Local? Read(string id,string owner,string? exactDepot){
        Local? Fail(string reason){log($"FIVE_COUNTER_ROW tick={w.Tick} id={id} owner={owner} unknown={reason} {Suffix}");return null;}
        string key="18.35:"+id+"-rebirth-INGAME";
        var rows=w.Squads.All.Where(x=>x.Shop?.Building==key).Take(2).ToArray();
        if(rows is not [var head]||head.Shop is not {} shop)return Fail("missing-or-ambiguous-shop");
        if(p.FactionId(head.Faction)!=owner||!w.Characters.TryResolveNext(head.Leader,out int leader)||
            !w.Characters.IsAlive(head.Leader)||w.Characters.Cold(leader) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false} seller||
            seller.Faction!=head.Faction||shop.Containers.Count is <1 or >1024)return Fail("owner-seller-fixtures");
        var at=w.Characters.Next[leader].Position;var zone=WorldLayout.ZoneOf(at.X,at.Z);
        if(!active.Contains(zone))return Fail("inactive-seller-zone");
        var boxes=new Dictionary<string,Inventory>(StringComparer.Ordinal);
        var refs=new HashSet<Inventory>(ReferenceEqualityComparer.Instance){shop.Stock};
        foreach(string box in shop.Containers){
           if(w.Fixtures.Find(box) is not {Contents:{} g} f||
              (f.Owner<0||p.FactionId(f.Owner)!=owner)||
              !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||
              !boxes.TryAdd(box,g)||!refs.Add(g))return Fail("fixture-unknown-owner-or-alias");
        }
        Inventory? Source(string siteKey,bool verbose=false){
           Inventory? Refuse(string why){if(verbose)log($"FIVE_COUNTER_SOURCE tick={w.Tick} id={id} depot={siteKey} live=unknown reason={why} {Suffix}");return null;}
           if(w.Buildings.Find(siteKey) is not {} site)return Refuse("building-absent");
           if(site.Destroyed||site.Stowed||!site.Complete)return Refuse("destroyed-stowed-or-incomplete");
           if(!site.TownBuilt||site.TownSiteIndex!=247)return Refuse("wrong-town-or-building-class");
           if(site.Owner!=head.Faction||p.FactionOfSite(247)!=site.Owner)return Refuse("wrong-native-owner");
           if(!active.Contains(site.Zone))return Refuse("inactive-zone");
           if(w.Machines.Find(siteKey) is not {} machine)return Refuse("machine-absent");
           if(!machine.Data.IsStorage||machine.Data.IsProducer||machine.ShopStock||machine.Site!=siteKey)return Refuse("wrong-machine-type-site-or-shop-projection");
           if(machine.Storage is not {} store)return Refuse("live-storage-null");
           if(refs.Contains(store))return Refuse("scope-physical-or-projection-alias");
           // Check every loaded native shop, not just the six scoped rows.
           if(w.Squads.All.Any(o=>o.Shop is {} other&&(ReferenceEquals(other.Stock,store)||
              other.Containers.Any(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,store)))))return Refuse("any-native-shop-stock-alias");
           if(w.Machines.All.Count(m=>ReferenceEquals(m.Storage,store))!=1)return Refuse("machine-storage-alias");
           return store;
        }
        var exact=exactDepot is not null?Source(exactDepot,true):null;
        var candidates=w.Buildings.All.Where(s=>s.Zone==zone&&s.Id!=exactDepot&&s.Owner==head.Faction&&s.TownSiteIndex==247)
            .Select(s=>s.Id).Where(k=>Source(k) is not null).Order(StringComparer.Ordinal).Take(12).ToArray();
        string exactLabel=exact is null?"unknown":exactDepot!;
        string lots=exact is null?"unknown":exact.Items.Count.ToString();
        bool stableRoundtrip=seller.LastingId.Value!=0&&w.LastingIds.Find(seller.LastingId)==head.Leader;
        ulong stable=stableRoundtrip?seller.LastingId.Value:0;
        ulong expectedStable=id=="15"?3681820066925510661UL:id=="17"?3681820066925510657UL:0;
        string expectedMatch=expectedStable==0?"not-configured":(stable==expectedStable).ToString();
        log($"FIVE_COUNTER_ROW tick={w.Tick} id={id} owner={owner} stable={stable} expectedPersistedMatch={expectedMatch} squad={head.Id} cats={head.Money} physicalShelfCount={boxes.Count} projectionExcluded=True exactPhysicalSource={exactLabel} sourceLots={lots} candidatesOnly={string.Join(",",candidates)} {Suffix}");
        return new(id,stable,head.Leader,head,head.Money,shop.Stock,boxes,exact is null?null:exactDepot,exact,candidates,exact is not null);
     }
   }
 }
}
