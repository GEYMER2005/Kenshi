using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items; using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class M12NativeFreightArchiveLiveQa:IMod{
 const string Seed="1E6E3C32B065BA2E275C315CD592E595B451B76DF98A06A11178C75617BA0DCA";
 const string ZoneFile="1226D01D7DC4F957A11CE342D53C2C3B8819CE09BFB0EF898611AD5A91EE5A1B";
 const string Site="1-zone12.35-INGAME", SiteRecord="5351-furniture_otto.mod", Counter="12.35:827-rebirth-INGAME", CounterRecord="4030-TwoStorey.mod";
 const string Owner="11624-Dialogue (10).mod", Sku="12617-nodes_otto.mod", Material="5263-lanterns_otto.mod";
 const int Town=244, Cap=29500;
 public void Initialize(ModContext c){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m12_native_freight_archive_live_observe"||string.IsNullOrEmpty(save)||
      !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits"||
      Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
      !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
   c.AddSystem("m12-exact-freight-mounted-destination-native-view-observe",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
 static bool Exact(string path){
   try{
      static string H(string p){using var s=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(s));}
      return H(Path.Combine(path,"quick.save"))==Seed&&H(Path.Combine(path,"zone","zone.12.35.zone"))==ZoneFile;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
 }
 static bool Empty(string? x)=>string.IsNullOrEmpty(x);
 static bool IsCargo(ItemInstance i)=>i.Record==Sku&&i.MaterialId==Material&&i.Quantity>0&&!i.Unique&&!i.Death&&!i.Rotated&&!i.IsLocked&&
    i.Contents is null&&i.Lock is null&&i.Mark==StolenMark.None&&i.Level==0&&(int)i.ItemFunction==0&&i.Quality==1&&i.Charges==1&&
    i.LimbDamage==0&&i.LimbWear==0&&i.LimbStun==0&&Empty(i.TagOf("living-economy-bridge"));
 sealed class Probe(string save,Action<string> log):ITickSystem{
   bool done,started,knownStock,knownView;
   int remaining=12;
   long next;
   string? state;
   void Note(string s)=>log(s+" observerReadOnly=True noHydration=True noOpen=True noOrders=True noIdentityMint=True");
   bool Archive(){
    try{
       if(!Exact(save))return false;
       var g=SaveGame.Load(save);
       if(g.RejectedFiles.Count!=0||g.PlayerFaction is null||g.PlayerFaction.ToString()!="Nameless (204-gamedata.base)"||
          g.Zones.Where(z=>z.Key.ToString()=="12.35").Select(z=>z.Value).ToArray() is not [var z])return false;
       var b=z.BuildingList?.Instances.Where(i=>i.Id==Site&&i.Target==SiteRecord).ToArray();
       if(b is not [var depot]||depot.States.Distinct(StringComparer.Ordinal).Count()!=depot.States.Count||
          z.BuildingList?.Instances.Where(i=>i.Id=="827-rebirth-INGAME"&&i.Target==CounterRecord).ToArray() is not [var counter])return false;
       var dr=z.File.Records.Where(i=>depot.States.Contains(i.StringId)).ToArray();
       if(dr.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var ownership]||
          dr.Where(x=>x.RecordType==FcsRecordType.InventoryState).ToArray() is not [var storage]||
          z.File.Records.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding&&counter.States.Contains(x.StringId)).ToArray() is not [var oldCounter]||
          ownership.Strings.GetValueOrDefault("owner faction ID")!=Owner||oldCounter.Strings.GetValueOrDefault("owner faction ID")!=Owner)return false;
       var all=SaveInventory.Read(z.File,storage);
       if(all.ToArray() is not [var lot]||lot.BaseId!=Sku||lot.MaterialId!=Material||lot.Quantity!=3||lot.Quality!=1||lot.Charges!=1||
          lot.Section!="backpack_content"||lot.Level!=0||lot.Death||lot.Unique||lot.Contents is not null||lot.Lock is not null||!Empty(lot.ModTag))return false;
       Note($"M12_ARCHIVE diskOnly=True destination={Site} owner={Owner} ownerRecord={ownership.StringId} inventoryRecord={storage.StringId} itemState={lot.Source?.StringId??"unknown"} cargo={Sku} material={Material} units=3 counter={Counter} counterState={oldCounter.StringId} residentsType={oldCounter.Ints.GetValueOrDefault("residentsTYPE",-1)}");
       return true;
    }catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or UnauthorizedAccessException){return false;}
   }
   public void SlowWorld(World w){
     if(done||w.Tick<240||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        w.PerPlayerVendorCats||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     next=w.Tick+90;
     if(!started){started=true;if(!Archive()){Note("M12_END archiveUnknown=True storageUnknown=True windowUnknown=True");done=true;return;}}
     if(w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} zones)return;
     var town=p.Data.Sites.SingleOrDefault(x=>x.Index==Town);
     bool townReady=town is not null&&p.StatusOf(Town).ToString()=="Loaded"&&p.Data.FactionId(p.Data.FactionOfSite(Town))==Owner;
     var site=w.Buildings.Find(Site);
     bool siteGood=townReady&&site is {TownBuilt:true,Complete:true,Destroyed:false,TownSiteIndex:Town,Record:SiteRecord}&&
        zones.Contains(site.Zone)&&site.Owner!=w.Player.Faction&&p.Data.FactionId(site.Owner)==Owner;
     var machine=w.Machines.Find(Site);
     var store=siteGood&&machine is {Site:Site,Data.IsStorage:true,ShopStock:false,Storage:{}}?machine.Storage:null;
     var candidate=w.Squads.All.Where(s=>s.HomeBuilding?.Key==Counter||s.Shop?.Building==Counter).Take(2).ToArray();
     Squad? merchant=null;Inventory[] shelves=[];CharacterId seller=CharacterId.None;int ss=-1;
     var home=town?.Buildings.Where(x=>x.Key==Counter).Take(2).ToArray();
     if(siteGood&&home is [var h]&&h.BuildingId==CounterRecord&&!w.Fixtures.IsDestroyed(h)&&
        zones.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))&&p.Data.FactionId(p.Data.LevelOwnerOf(h,p.Data.FactionOfSite(Town)))==Owner&&
        candidate is [var q]&&q.Town==Town&&q.HomeBuilding?.Key==Counter&&q.Shop is {Building:Counter} shp&&q.ShopOwner is null&&q.Faction==site!.Owner&&
        !q.Leader.IsNone&&w.Characters.TryResolveNext(q.Leader,out ss)&&w.Characters.Cold(ss) is {IsPlayer:false,Medical:{Dead:false}} sellerRow&&
        sellerRow.Faction==q.Faction&&sellerRow.DiedTick<0&&w.Characters.IsAlive(q.Leader)){
        merchant=q;seller=q.Leader;
        var keys=shp.Containers.Distinct(StringComparer.Ordinal).ToArray();
        if(keys.Length==shp.Containers.Count&&keys.Length is >0 and <=128){
           var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
           foreach(var k in keys){
              if(k.StartsWith(Counter+"/",StringComparison.Ordinal)&&w.Fixtures.Find(k) is {Contents:{} g} f&&
                 f.Owner==q.Faction&&zones.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))&&!ReferenceEquals(g,shp.Stock)&&grids.Add(g))continue;
              grids.Clear();break;
           }
           shelves=grids.ToArray();
        }
     }
     if(store is not null&&(ReferenceEquals(store,merchant?.Shop?.Stock)||shelves.Any(g=>ReferenceEquals(store,g))))store=null;
     var native=store?.Items.ToArray();
     long? liveAll=native?.Sum(i=>(long)i.Quantity);
     long? matches=native?.Where(IsCargo).Sum(i=>(long)i.Quantity);
     long? shelf=shelves.Length==0?null:shelves.SelectMany(g=>g.Items).Where(i=>i.Record==Sku&&i.MaterialId==Material).Sum(i=>(long)i.Quantity);
     string mounted=store is null?"unknown":native!.Length==1&&matches==3&&liveAll==3?"exact-archive-compatible":"mismatch";
     knownStock|=store is not null;
     var selected=w.Players.Seats[0].Selection.Distinct().Take(2).ToArray();
     string range="unknown";
     var trade=w.SystemOf<TradeSystem>();
     var view=trade?.PublishTrade();   // audited zero-argument cached getter only; never the World/Seat overload.
     string window=view is null?"not-observed":"other-or-unverified";
     int? visible=null;
     if(merchant is not null&&selected is [var buyer]&&w.Characters.TryResolveNext(buyer,out var bs)&&
        w.Characters.Cold(bs) is {IsPlayer:true,Medical:{Dead:false,Incapacitated:false},InCombat:false}){
        var b=w.Characters.Next[bs].Position;var s=w.Characters.Next[ss].Position;
        double xz=Math.Sqrt(Math.Pow(b.X-s.X,2)+Math.Pow(b.Z-s.Z,2));var y=Math.Abs(b.Y-s.Y);
        bool sellerReady=w.Characters.Cold(ss) is {Medical:{Dead:false,Incapacitated:false},InCombat:false,IsImprisoned:false,FormerVendor:false}&&!CarrySystem.Asleep(w.Characters,ss);
        range=$"xz:{xz:F1},y:{y:F1},rangeUpperBound:{xz<105&&y<35},awakeEligible:{sellerReady}";
        if(view is not null&&view.Customer==buyer&&view.Trader==seller){knownView=true;window="matched-cached-native-view";visible=view.Stock.Count(i=>i.Record==Sku&&i.Material==Material);}
     }
     string signature=$"{townReady}|{siteGood}|{mounted}|{shelf}|{window}|{visible}|{seller}|{liveAll}|{matches}";
     if(signature!=state&&remaining-->0||w.Tick>=Cap)
         Note($"M12_LIVE tick={w.Tick} townReady={townReady} siteOwnerVerified={siteGood} storage={mounted} liveUnits={liveAll?.ToString()??"unknown"} exactCargoUnits={matches?.ToString()??"unknown"} shelfUnits={shelf?.ToString()??"unknown"} seller={seller} range={range} window={window} nativeVisibleMatches={visible?.ToString()??"unknown"} buyerCats={w.Player.Money} sellerCats={merchant?.Money.ToString()??"unknown"} visualPaintNotAttested=True");
     state=signature;
     if(w.Tick>=Cap){done=true;Note($"M12_END observedMounted={knownStock} observedMatchingNativeView={knownView} sourceArchiveRechecked={Exact(save)} noSaleClaim=True");}
   }
 }
}
