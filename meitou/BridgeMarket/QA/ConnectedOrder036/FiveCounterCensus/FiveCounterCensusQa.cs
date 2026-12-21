using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class FiveCounterCensusQa : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="five_counter_observer"&&save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits")
       c.AddSystem("five-counter-observer",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const string Owner="11624-Dialogue (10).mod", Alternate="1233-gamedata.base";
   static readonly (string Id,string Owner,string? Depot)[] Scope=[("15",Owner,"3-zone18.35-INGAME"),("17",Owner,"4-zone18.35-INGAME"),("210",Owner,null),("13",Owner,null),("11",Owner,null),("27",Alternate,null)];
   const string Suffix="noAuthorityGranted=True";
   sealed record Local(string Id,ulong Stable,CharacterId Actor,object Purse,long Cats,Inventory Projection,
       Dictionary<string,Inventory> Shelves,string? Source,Inventory? SourceRef,string[] Candidates,bool Exact);
   long next;
   bool ended;
   public void SlowWorld(World w)
   {
     if(ended||w.Tick<300||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
         w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
     next=w.Tick+300;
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
     var qualified=observed.Where(x=>x.Exact&&x.Stable!=0&&!invalid.Contains(x.Id)&&x.Id!="27").Select(x=>x.Id).ToArray();
     log($"FIVE_COUNTER_THRESHOLD tick={w.Tick} sameOwnerPhysical={qualified.Length} observed={observed.Length} target=5 ids={string.Join(",",qualified)} met={qualified.Length==5} {Suffix}");
     if(w.Tick>=1800)ended=true;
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
              (f.Owner>=0&&p.FactionId(f.Owner)!=owner)||
              !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||
              !boxes.TryAdd(box,g)||!refs.Add(g))return Fail("fixture-unknown-owner-or-alias");
        }
        Inventory? Source(string siteKey){
           if(w.Buildings.Find(siteKey) is not {TownBuilt:true,TownSiteIndex:247,Complete:true,Destroyed:false,Stowed:false} site||
              site.Owner!=head.Faction||p.FactionOfSite(247)!=site.Owner||!active.Contains(site.Zone)||
              w.Machines.Find(siteKey) is not {Data.IsStorage:true,Storage:{} store,ShopStock:false} machine||
              machine.Site!=siteKey||refs.Contains(store))return null;
           // Check every loaded native shop, not just the six scoped rows.
           if(w.Squads.All.Any(o=>o.Shop is {} other&&(ReferenceEquals(other.Stock,store)||
              other.Containers.Any(k=>ReferenceEquals(w.Fixtures.Find(k)?.Contents,store)))))return null;
           if(w.Machines.All.Count(m=>ReferenceEquals(m.Storage,store))!=1)return null;
           return store;
        }
        var exact=exactDepot is not null?Source(exactDepot):null;
        var candidates=w.Buildings.All.Where(s=>s.Zone==zone&&s.Id!=exactDepot&&s.Owner==head.Faction&&s.TownSiteIndex==247)
            .Select(s=>s.Id).Where(k=>Source(k) is not null).Order(StringComparer.Ordinal).Take(12).ToArray();
        string exactLabel=exact is null?"unknown":exactDepot!;
        string lots=exact is null?"unknown":exact.Items.Count.ToString();
        bool stableRoundtrip=seller.LastingId.Value!=0&&w.LastingIds.Find(seller.LastingId)==head.Leader;
        ulong stable=stableRoundtrip?seller.LastingId.Value:0;
        log($"FIVE_COUNTER_ROW tick={w.Tick} id={id} owner={owner} stable={stable} squad={head.Id} cats={head.Money} physicalShelfCount={boxes.Count} projectionExcluded=True exactPhysicalSource={exactLabel} sourceLots={lots} candidatesOnly={string.Join(",",candidates)} {Suffix}");
        return new(id,stable,head.Leader,head,head.Money,shop.Stock,boxes,exact is null?null:exactDepot,exact,candidates,exact is not null);
     }
   }
 }
}
