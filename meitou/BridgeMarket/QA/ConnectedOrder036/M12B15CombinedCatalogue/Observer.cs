using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.Text;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class M12B15AdmagDepotPresenceQa:IMod
{
 const string Seed="B15C6735F47E56A608168CBEB4F3CC0369ACE1A3914BECEDCF1140D4D04F0E1C";
 const string Whole="A8313B313D432F1ABD2DF7125ED36F17BEFC96596C445FF14DEAD5A320426247";
 const string ZoneFile="58DA28472C7070C4CC2F115F64ACA2DD775E6912CE433D31A892B1A0001217C0";
 const string Owner="11624-Dialogue (10).mod",TownId="2608-gamedata.base";
 const string Site="1-zone12.35-INGAME",SiteRecord="5351-furniture_otto.mod";
 const string Counter="12.35:827-rebirth-INGAME",CounterLocal="827-rebirth-INGAME",CounterDefinition="4030-TwoStorey.mod";
 const string CounterTemplate="1174-gamedata.base",SellerRecord="1038-gamedata.base",BuyerRecord="1533662-rebirth.mod";
 const string SellerFile="platoon/Shek Kingdom_19.platoon",SellerSha="BB37E43A10734BDBE55007AE100DBF70BDEBDC7A2892343976D1CDA8FC7B734A";
 const string Sku="12617-nodes_otto.mod",Material="5263-lanterns_otto.mod",InventoryRecord="1-zone12.35-INGAME-inventory",LotRecord="67159-zone12.35-INGAME";
 const int Town=244,Cap=9500;
 static readonly Hand SellerHand=new(1,156,1675930911,1,1715673893),BuyerHand=new(1,1,2759725,1,1520084428);
 static string H(string p){using var s=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(s));}
 static bool NoLink(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
 static bool Exact(string path){
   try {
      var root=Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
      for(string? p=root;p is not null;p=Path.GetDirectoryName(p))if(!NoLink(p))return false;
      var list=new SortedDictionary<string,string>(StringComparer.Ordinal);
      var unique=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
      var pending=new Stack<string>();pending.Push(root);
      while(pending.TryPop(out var dir)){
          if(!NoLink(dir))return false;
          foreach(var e in Directory.EnumerateFileSystemEntries(dir)){
            var full=Path.GetFullPath(e);
            if(!full.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)||!NoLink(full))return false;
            var rel=Path.GetRelativePath(root,full).Replace(Path.DirectorySeparatorChar,'/');
            if(rel.Any(x=>char.IsControl(x)||x is ':' or '|')||rel.Split('/').Any(s=>s is "" or "." or "..")||!unique.Add(rel))return false;
            if(Directory.Exists(full))pending.Push(full);
            else {if(!File.Exists(full))return false;list.Add(rel,H(full));}
            if(unique.Count>209||list.Count>206)return false;
          }
      }
      if(list.Count!=206||unique.Count!=209||list.GetValueOrDefault("quick.save")!=Seed||
         list.GetValueOrDefault("zone/zone.12.35.zone")!=ZoneFile||list.GetValueOrDefault(SellerFile)!=SellerSha)return false;
      var bytes=new UTF8Encoding(false,true).GetBytes(string.Join("\n",list.Select(x=>x.Value+"\t"+x.Key))+"\n");
      return Convert.ToHexString(SHA256.HashData(bytes))==Whole;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
 }
 const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 static readonly FieldInfo? Windows=typeof(TradeSystem).GetField("_windows",Any);
 static readonly Type? WindowType=typeof(TradeSystem).Assembly.GetType("Meitou.Simulation.Trading.TradeWindow");
 static readonly PropertyInfo? Open=WindowType?.GetProperty("Open",Any),Seat=WindowType?.GetProperty("Seat",Any),View=WindowType?.GetProperty("View",Any);
 static bool NativeWindowAccess()=>Windows is not null&&Windows.FieldType.IsGenericType&&Windows.FieldType.GetGenericArguments() is [var x]&&x==WindowType&&
    Open?.PropertyType==typeof(bool)&&Open.GetMethod?.MetadataToken==0x0600196c&&
    Seat?.PropertyType==typeof(PlayerSeat)&&Seat.GetMethod?.MetadataToken==0x06001967&&View?.PropertyType==typeof(TradeView)&&View.GetMethod?.MetadataToken==0x06001972;
 public void Initialize(ModContext c){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_M12_B15_MODE")!="m12_b15_admag_depot_presence"||string.IsNullOrEmpty(save)||!Path.IsPathFullyQualified(save)||
      Path.GetFileName(save)!="Bridge-QA-Limits"||Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
      !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
   c.AddSystem("m12-b15-admag-exact-depot-presence-readonly",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
 static bool Cargo(ItemInstance i)=>i.Record==Sku&&i.MaterialId==Material&&!i.Unique&&!i.Death&&!i.Rotated&&!i.IsLocked&&i.Lock is null&&
     i.Contents is null&&i.Mark==StolenMark.None&&i.Level==0&&i.Quality==1&&i.Charges==1&&i.LimbDamage==0&&i.LimbWear==0&&i.LimbStun==0&&
     string.IsNullOrEmpty(i.ModTag)&&i.Quantity>0;
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   bool began,ended,seenOpen,seenWindowAbsentDepot;long next;int remaining=12;string? state;
   void Out(string s)=>log(s+" readOnly=True noHydration=True noOpen=True noPublish=True noAuthority=True noStableMint=True");
   bool Archive(){
    try{
       var g=SaveGame.Load(save);
       if(g.RejectedFiles.Count!=0||g.Zones.Where(z=>z.Key.ToString()=="12.35").Select(z=>z.Value).ToArray() is not [var z]||
          z.BuildingList?.Instances.Where(b=>b.Id==Site&&b.Target==SiteRecord&&!b.IsRemoved).ToArray() is not [var depot]||
          depot.States.Distinct(StringComparer.Ordinal).Count()!=depot.States.Count||
          z.File.Records.Where(i=>depot.States.Contains(i.StringId)&&i.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var site]||
          z.File.Records.Where(i=>depot.States.Contains(i.StringId)&&i.RecordType==FcsRecordType.InventoryState).ToArray() is not [var inv]||
          site.StringId!=Site+"-S23"||site.Strings.GetValueOrDefault("owner faction ID")!=Owner||inv.StringId!=InventoryRecord||
          SaveInventory.Read(z.File,inv).ToArray() is not [var lot]||lot.Source?.StringId!=LotRecord||lot.BaseId!=Sku||lot.MaterialId!=Material||
          lot.Quantity!=2||lot.Quality!=1||lot.Level!=0||lot.Charges!=1||lot.Section!="backpack_content"||lot.Contents is not null||
          lot.Death||lot.Unique||lot.Lock is not null||!string.IsNullOrEmpty(lot.ModTag)||
          z.BuildingList?.Instances.Where(b=>b.Id==CounterLocal&&b.Target==CounterDefinition).ToArray() is not [var counter]||
          z.File.Records.Where(i=>counter.States.Contains(i.StringId)&&i.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var commercial]||
          commercial.Strings.GetValueOrDefault("owner faction ID")!=Owner||commercial.Strings.GetValueOrDefault("meitou template")!=CounterTemplate||
          g.BuildHandles().Character(SellerHand) is not {IsLeader:true,RecordId:SellerRecord,OwnerFactionId:Owner} seller||
          seller.Platoon.FileName!=SellerFile||seller.Platoon.SquadTemplate!=CounterTemplate||
          !new[]{"C","CS","I","S","TYPE"}.All(k=>seller.Platoon.Record.Ints.GetValueOrDefault("homebuilding"+k,int.MinValue)==commercial.Ints.GetValueOrDefault("handle"+k,int.MaxValue)&&
            seller.Platoon.Record.Ints.GetValueOrDefault("handle"+k,int.MinValue)==commercial.Ints.GetValueOrDefault("residents"+k,int.MaxValue))||
          g.BuildHandles().Character(BuyerHand) is not {RecordId:BuyerRecord,OwnerFactionId:"204-gamedata.base"})return false;
       Out($"M12_B15_ARCHIVE slotFiles=206 wholeSha={Whole} site={Site} owner={Owner} definition={SiteRecord} nativeState={site.StringId} nativeInv={inv.StringId} nativeLot={LotRecord} item={Sku} material={Material} archiveUnits=2 archiveOnly=True counter={Counter}");
       return true;
    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or KeyNotFoundException){return false;}
   }
   public void SlowWorld(World w){
     if(ended||w.Tick<240||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        w.PerPlayerVendorCats||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     next=w.Tick+60;
     if(!began){began=true;if(!Archive()){ended=true;Out("M12_B15_END exactArchiveUnknown=True");return;}}
     try{Read(w);}catch(Exception e)when(e is InvalidOperationException or TargetInvocationException or ArgumentException){Note(w,"liveUnknown=True reason="+e.GetBaseException().GetType().Name);}
     if(w.Tick>=Cap){ended=true;Out($"M12_B15_END openedExactAtSomeSample={seenOpen} activeSiteAndAbsentMachineWhileWindowOpen={seenWindowAbsentDepot} archiveNeverUsedAsLive=True");}
   }
   void Note(World w,string s){if(s!=state&&remaining-->0)Out($"M12_B15_SAMPLE tick={w.Tick} {s}");state=s;}
   void Read(World w){
     if(w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active){Note(w,"liveUnknown=True reason=population");return;}
     var town=p.Data.Sites.SingleOrDefault(x=>x.Index==Town&&x.Town.Id==TownId);
     bool townLoaded=town is not null&&p.StatusOf(Town).ToString()=="Loaded"&&p.Data.FactionId(p.Data.FactionOfSite(Town))==Owner;
     var site=w.Buildings.Find(Site);var machine=w.Machines.Find(Site);
     bool activeSite=townLoaded&&site is {TownBuilt:true,Complete:true,Destroyed:false,TownSiteIndex:Town,Record:SiteRecord}&&
        site.Zone.ToString()=="12.35"&&site.Owner!=w.Player.Faction&&p.Data.FactionId(site.Owner)==Owner&&active.Contains(site.Zone);
     var grid=activeSite&&machine is {Site:Site,Data.IsStorage:true,ShopStock:false,Storage:{}}?machine.Storage:null;
     string nativeMachine=machine is null?"absent":grid is null?"present-unattested":"mounted-attested";
     long? live=null;
     if(grid is not null&&grid.Items.All(i=>i.Quantity>0))live=grid.Items.Where(Cargo).Sum(i=>(long)i.Quantity);
     string window=NativeWindowAccess()?"not-observed":"getter-shape-unverified";
     if(townLoaded&&town!.Buildings.Where(h=>h.Key==Counter).Take(2).ToArray() is [var h]&&h.BuildingId==CounterDefinition&&
        active.Contains(WorldLayout.ZoneOf(h.Position.X,h.Position.Z))&&p.Data.FactionId(p.Data.LevelOwnerOf(h,p.Data.FactionOfSite(Town)))==Owner){
       var hits=w.Squads.All.Where(s=>s.HomeBuilding?.Key==Counter||s.Shop?.Building==Counter).Take(2).ToArray();
       if(hits is [var q]&&q.HomeBuilding?.Key==Counter&&q.Town==Town&&q.TemplateId==CounterTemplate&&q.Shop?.Building==Counter&&
          q.ShopOwner is null&&q.Faction!=w.Player.Faction&&p.Data.FactionId(q.Faction)==Owner&&!q.Leader.IsNone&&
          w.Characters.TryResolveNext(q.Leader,out int at)&&w.Characters.Cold(at) is {IsPlayer:false,Medical:{Dead:false},RecordId:SellerRecord,Save.Source:{}} row&&
          row.DiedTick<0&&w.Characters.IsAlive(q.Leader)&&row.Save!.Source!.Handle==SellerHand&&row.Save!.Source!.Platoon.FileName==SellerFile&&row.Faction==q.Faction&&
          active.Contains(WorldLayout.ZoneOf(w.Characters.Next[at].Position.X,w.Characters.Next[at].Position.Z))){
         var seat=w.Players.Seats[0];
         if(NativeWindowAccess()&&w.SystemOf<TradeSystem>() is {} trade&&Windows!.GetValue(trade) is IList {Count:>0} mounted&&mounted[0] is {} native&&
            Open!.GetValue(native) is true&&ReferenceEquals(Seat!.GetValue(native),seat)&&View!.GetValue(native) is TradeView {Held:null} view&&
            view.Trader==q.Leader&&w.Characters.TryResolveNext(view.Customer,out int buyer)&&
            w.Characters.Cold(buyer) is {IsPlayer:true,RecordId:BuyerRecord,Medical:{Dead:false},Save.Source:{}} b&&b.Save!.Source!.Handle==BuyerHand){
               window="already-open-exact-native-cache";
               seenOpen=true;seenWindowAbsentDepot|=activeSite&&machine is null;
         }
       }
     }
     var player=p.Data.FactionId(w.Player.Faction)??"unknown";
     var siteOwner=site is null?"unknown":p.Data.FactionId(site.Owner)??"unknown";
     Note(w,$"source=actual-native destination={Site} archivedUnits=2 archiveNotLive=True townLoaded={townLoaded} siteFound={site is not null} activeExactSite={activeSite} owner={siteOwner} playerFaction={player} rawMachine={nativeMachine} liveExactVariantUnits={live?.ToString()??"unknown"} counter={Counter} nativeWindow={window} independentCatalogueNotObserved=True");
   }
 }
}
