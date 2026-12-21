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

public sealed class WorldsEndCurrent744StockQa:IMod
{
 public void Initialize(ModContext ctx){
   var env=Environment.GetEnvironmentVariable("LEB_QA_WORLDS_END_PROFILE");
   var data=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="native_worlds_end_current_744_stock_readonly"||
      env is null||data is null||!Path.IsPathFullyQualified(env)||!Path.IsPathFullyQualified(data)||
      !string.Equals(Path.GetFullPath(env),Path.GetFullPath(data),StringComparison.OrdinalIgnoreCase)||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(env))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(env)))!.StartsWith("tz06-m06-worlds-end-",StringComparison.Ordinal))return;
   var args=Environment.GetCommandLineArgs();
   if(args.Count(a=>a=="--new-game")!=1||args.Contains("--load")||args.Contains("--continue")||args.Contains("--no-population"))return;
   int n=Array.IndexOf(args,"--new-game");
   if(n+1>=args.Length||!string.Equals(args[n+1],"Guy with a dog",StringComparison.Ordinal))return;
   ctx.AddSystem("native-worlds-end-current-744-stock-readonly",_=>new Probe(ctx.Log),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log):ITickSystem
 {
   const string Context="readOnly=True noHydration=True noMove=True noAuthorityGranted=True authoredRole=Bar authoredTemplate=44856-rebirth.mod runtimeRole=AdventureShop roleMatchesAuthored=False withdrawalAuthority=False";
   const string ExactTown="49386-rebirth.mod";
   static readonly HashSet<string> ExactPacks=new(StringComparer.Ordinal)
      {"576-gamedata.base","635-gamedata.base","1012-gamedata.base","46042-rebirth.mod","1288-gamedata.base","46036-rebirth.mod"};
   long next;
   bool ended;
   public void SlowWorld(World w){
     if(ended||w.Tick<500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        w.Start.Kind!=WorldStartKind.NewGame||w.Start.SaveFolder is not null||w.PerPlayerVendorCats||
        w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
     next=w.Tick+300;
     var matches=p.Sites.Where(s=>s.Town.Id==ExactTown).Take(2).ToArray();
     if(matches is not [var mapped]){log($"WEND_PACK_SCOPE nativeSiteMatches={matches.Length} {Context}");return;}
     int Town=mapped.Index;string? Owner=p.FactionId(p.FactionOfSite(Town));
     if(string.IsNullOrEmpty(Owner)){log($"WEND_PACK_SCOPE nativeOwnerUnknown=True {Context}");return;}
     var zone=WorldLayout.ZoneOf(mapped.Position.X,mapped.Position.Z);
     if(MathF.Abs(mapped.Position.X-(-24740.506f))>5||MathF.Abs(mapped.Position.Z-(-86186.234f))>5||zone.ToString()!="26.13"){log($"WEND_PACK_SCOPE nativePlacementMismatch=True x={mapped.Position.X:R} z={mapped.Position.Z:R} zone={zone} zeroNotReported=True {Context}");return;}
     bool loaded=active.Contains(zone);
     log($"WEND_PACK_SCOPE tick={w.Tick} townIndex={Town} townRecord={mapped.Town.Id} owner={Owner} nativeStatus={w.SystemOf<PopulationSystem>()?.StatusOf(Town)} terrainActive={loaded} x={mapped.Position.X:R} z={mapped.Position.Z:R} {Context}");
     if(!loaded||w.SystemOf<PopulationSystem>()?.StatusOf(Town).ToString()!="Loaded"){
        log($"WEND_PACK_WAIT tick={w.Tick} why=native-town-or-terrain-not-active zeroNotReported=True {Context}");return;
     }
     var shops=w.Squads.All.Where(x=>x.Shop is not null).ToArray();
     const string exactShop="50357-rebirth.mod", exactOwner="1233-gamedata.base", exactHome="26.13:744-rebirth-INGAME";
     if(Owner!=exactOwner){log($"WEND_744_CURRENT_WAIT tick={w.Tick} why=native-town-faction-not-base-Tech-Hunters zeroNotReported=True {Context}");return;}
     bool InScopeShop(Meitou.Simulation.Factions.Squad squad){
       var shop=squad.Shop;
       var home=squad.HomeBuilding;
       var key=shop?.Building;
       var b=key is null?null:w.Buildings.Find(key);
       string bad="none";
       if(squad.Town!=Town)bad="squad-town-index-mismatch";
       else if(key!=exactHome||home is null||home.Key!=exactHome)bad="shop-home-key-mismatch";
       else {
         var rows=mapped.Buildings.Where(x=>x.Key==key).Take(2).ToArray();
         if(rows is not [var native])bad="authored-key-missing-or-ambiguous";
         else if(!ReferenceEquals(native,home)&&
             (native.Key!=home.Key||native.BuildingId!=home.BuildingId||native.RuntimeKey!=home.RuntimeKey||
              native.Position!=home.Position||native.Zone!=home.Zone||native.OwnerFactionId!=home.OwnerFactionId))
            bad="authored-home-identity-mismatch";
         else if(!active.Contains(native.Zone))bad="authored-home-zone-inactive";
         else if(native.OwnerFactionId!=exactOwner||home.OwnerFactionId!=exactOwner||p.LevelOwnerOf(native,p.FactionOfSite(Town))!=squad.Faction||p.FactionId(squad.Faction)!=exactOwner)
            bad="native-authored-owner-mismatch";
         else if(b is not null&&(!b.TownBuilt||b.Destroyed||b.Stowed||b.TownSiteIndex!=Town||b.Owner!=squad.Faction||!active.Contains(b.Zone)))
            bad="conflicting-live-world-building";
         else if(!w.Characters.TryResolveNext(squad.Leader,out int leader)||!w.Characters.IsAlive(squad.Leader)||
            w.Characters.Cold(leader) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false} seller||
            seller.Faction!=squad.Faction)bad="leader-identity-faction-or-state";
         else {
           var pos=w.Characters.Next[leader].Position;
           if(!active.Contains(WorldLayout.ZoneOf(pos.X,pos.Z)))bad="leader-zone-inactive";
         }
       }
       log($"WEND_744_CURRENT_GATE tick={w.Tick} squad={squad.Id} template={squad.TemplateId} town={squad.Town} home={home?.Key} shopKey={key} worldBuilding={(b is null?"absent":"present")} authoredOwner={home?.OwnerFactionId} nativeFaction={p.FactionId(squad.Faction)} gate={bad} warehouseAuthority=False playerPositionOriginNotAsserted=True {Context}");
       return bad=="none";
     }
     var candidates=shops.Where(s=>s.TemplateId==exactShop&&s.Town==Town).ToArray();
     var eligible=candidates.Where(InScopeShop).ToArray();
     if(eligible.Length!=1){log($"WEND_744_CURRENT_WAIT tick={w.Tick} why=exact-one-Tech-Hunter-adventure-shop expectedTemplate={exactShop} candidates={candidates.Length} verified={eligible.Length} zeroNotReported=True {Context}");return;}
     var projections=shops.Select(x=>x.Shop!.Stock).ToHashSet(ReferenceEqualityComparer.Instance);
     var located=shops.SelectMany(s=>s.Shop!.Containers.Select(k=>(s,Key:k)))
       .Select(x=>(x.s,x.Key,Fixture:w.Fixtures.Find(x.Key)))
       .Where(x=>x.Fixture?.Contents is not null).ToArray();
     var gridUse=new Dictionary<Inventory,int>(ReferenceEqualityComparer.Instance);
     foreach(var row in located){var z=row.Fixture!.Contents!;gridUse[z]=gridUse.GetValueOrDefault(z)+1;}
     int examined=0,empty=0,explicitOwnerLots=0;
     foreach(var x in located.Where(x=>eligible.Any(shop=>ReferenceEquals(shop,x.s)))){
       var fixture=x.Fixture!; var grid=fixture.Contents!;
       if(fixture.Owner<0||p.FactionId(fixture.Owner)!=exactOwner||!active.Contains(WorldLayout.ZoneOf(fixture.Position.X,fixture.Position.Z))||
          projections.Contains(grid)||gridUse[grid]!=1||w.Machines.All.Any(m=>ReferenceEquals(m.Storage,grid)))continue;
       examined++;
       foreach(var i in grid.Items.Where(i=>i.Contents is {Items.Count:0,Width:>0,Height:>0}&&i.Quantity>0&&i.Type==FcsRecordType.Container&&ExactPacks.Contains(i.Record))){
          if(i.Contents!.All().Any()||ReferenceEquals(i.Contents,grid)||projections.Contains(i.Contents)||gridUse.ContainsKey(i.Contents))continue;
          var owner=fixture.Owner<0?"unknown":(p.FactionId(fixture.Owner)??"unknown");
          var status=owner==Owner?"explicit-match":fixture.Owner<0?"implicit-shop-membership-only":"explicit-mismatch";
          empty++; if(owner==Owner)explicitOwnerLots++;
          log($"WEND_744_STOCK_OBSERVED tick={w.Tick} fixture={x.Key} counter={x.s.Shop!.Building} owner={owner} ownerStatus={status} record={i.Record} nativeAttachSlot={i.AttachSlot} section={i.Section} x={i.X} y={i.Y} units={i.Quantity} emptyGrid={i.Contents.Width}x{i.Contents.Height} tagged={!string.IsNullOrEmpty(i.Tags)} unique={i.Unique} containerCandidate=True equipTested=False {Context}");
       }
     }
     if(examined==0){log($"WEND_PACK_WAIT tick={w.Tick} why=no-verified-physical-fixtures zeroNotReported=True {Context}");return;}
     log($"WEND_744_STOCK_END tick={w.Tick} eligibleNativeMerchants={eligible.Length} warehouseAuthority=False playerPositionOriginNotAsserted=True distinctExaminedFixtures={examined} emptyContainerLots={empty} explicitOwnerLots={explicitOwnerLots} noIdentityMixing=True {Context}");
     if(w.Tick>=1700)ended=true;
   }
 }
}
