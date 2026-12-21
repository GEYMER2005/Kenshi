using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Meitou.Data.World;
using Meitou.Data.Fcs;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class MedicalPhysicalPackCensusQa:IMod
{
 public void Initialize(ModContext ctx){
   var s=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(s is not null&&Path.IsPathFullyQualified(s)&&Path.GetFileName(s)=="Bridge-QA-MedDistinctOwned"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_med_physical_pack_census")
      ctx.AddSystem("native-medical-physical-pack-census",_=>new Probe(s,ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const string Owner="11624-Dialogue (10).mod", Context="readOnly=True noHydration=True noMove=True noAuthorityGranted=True";
   const int Town=247;
   long next;
   bool ended;
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
     next=w.Tick+300;
     var shops=w.Squads.All.Where(x=>x.Shop is not null).ToArray();
     var projections=shops.Select(x=>x.Shop!.Stock).ToHashSet(ReferenceEqualityComparer.Instance);
     var located=shops.SelectMany(s=>s.Shop!.Containers.Select(k=>(s,Key:k)))
       .Select(x=>(x.s,x.Key,Fixture:w.Fixtures.Find(x.Key)))
       .Where(x=>x.Fixture?.Contents is not null).ToArray();
     var gridUse=new Dictionary<Inventory,int>(ReferenceEqualityComparer.Instance);
     foreach(var row in located){var z=row.Fixture!.Contents!;gridUse[z]=gridUse.GetValueOrDefault(z)+1;}
     int examined=0,empty=0,explicitOwnerLots=0;
     foreach(var x in located.Where(x=>x.s.Shop!.Building?.StartsWith("18.35:",StringComparison.Ordinal)==true&&p.FactionId(x.s.Faction)==Owner)){
       var fixture=x.Fixture!; var grid=fixture.Contents!;
       if(!active.Contains(WorldLayout.ZoneOf(fixture.Position.X,fixture.Position.Z))||
          projections.Contains(grid)||gridUse[grid]!=1||w.Machines.All.Any(m=>ReferenceEquals(m.Storage,grid)))continue;
       examined++;
       foreach(var i in grid.Items.Where(i=>i.Contents is {Items.Count:0,Width:>0,Height:>0}&&i.Quantity>0&&i.Type==FcsRecordType.Container)){
          if(i.Contents!.All().Any()||ReferenceEquals(i.Contents,grid)||projections.Contains(i.Contents)||gridUse.ContainsKey(i.Contents))continue;
          var owner=fixture.Owner<0?"unknown":(p.FactionId(fixture.Owner)??"unknown");
          var status=owner==Owner?"explicit-match":fixture.Owner<0?"implicit-shop-membership-only":"explicit-mismatch";
          empty++; if(owner==Owner)explicitOwnerLots++;
          log($"MED_PACK_LOT tick={w.Tick} fixture={x.Key} counter={x.s.Shop!.Building} owner={owner} ownerStatus={status} record={i.Record} nativeAttachSlot={i.AttachSlot} section={i.Section} x={i.X} y={i.Y} units={i.Quantity} emptyGrid={i.Contents.Width}x{i.Contents.Height} tagged={!string.IsNullOrEmpty(i.Tags)} unique={i.Unique} containerCandidate=True equipTested=False {Context}");
       }
     }
     var sites=w.Buildings.All.Where(s=>s.TownSiteIndex==Town&&p.FactionId(s.Owner)==Owner)
          .Where(s=>w.Machines.Find(s.Id) is {Data.IsStorage:true,ShopStock:false,Storage:{}}).Select(s=>s.Id)
          .Concat(new[]{"5-zone18.35-INGAME","6-zone18.35-INGAME"}).Distinct(StringComparer.Ordinal).ToArray();
     foreach(var key in sites){
       var site=w.Buildings.Find(key);var m=w.Machines.Find(key);
       if(site is null){log($"MED_PACK_DEPOT tick={w.Tick} key={key} worldBuilding=absent liveStorage=False {Context}");continue;}
       bool activeZone=active.Contains(site.Zone);
       bool own=site.TownBuilt&&site.TownSiteIndex==Town&&p.FactionId(site.Owner)==Owner&&p.FactionOfSite(Town)==site.Owner;
       var stock=m?.Storage;
       bool uniqueGrid=stock is not null&&!projections.Contains(stock)&&!gridUse.ContainsKey(stock)&&w.Machines.All.Count(x=>ReferenceEquals(x.Storage,stock))==1;
       bool attested=own&&activeZone&&site.Complete&&!site.Destroyed&&!site.Stowed&&m is {Data:{IsStorage:true,IsProducer:false},ShopStock:false}&&m.Site==key&&uniqueGrid;
       log($"MED_PACK_DEPOT tick={w.Tick} key={key} record={site.Record} siteOwner={p.FactionId(site.Owner)} ownerMatch={own} activeZone={activeZone} complete={site.Complete} destroyed={site.Destroyed} stowed={site.Stowed} machine={(m is null?"absent":"present")} storageGrid={stock is not null} typedStorage={m?.Data.IsStorage} producer={m?.Data.IsProducer} projection={m?.ShopStock} uniqueGrid={uniqueGrid} liveStorage={attested} stockStacks={(attested?stock!.Items.Count.ToString():"unknown")} {Context}");
     }
     log($"MED_PACK_END tick={w.Tick} distinctExaminedFixtures={examined} emptyContainerLots={empty} explicitOwnerLots={explicitOwnerLots} noIdentityMixing=True {Context}");
     if(w.Tick>=1700)ended=true;
   }
 }
}
