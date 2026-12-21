using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class Ce5fRestockCatalogueObserver : IMod
{
 const string Owner="11624-Dialogue (10).mod",Depot="4-zone18.35-INGAME",Definition="14394-Newwworld.mod",Item="12617-nodes_otto.mod";
 const string Quick="CE5F1DE876C34A2083F201863A7679F7936CD7DA8E1AE7F3094DFBCCF8379637",Full="D359814A0FDD823A34A5B8661E5A8435A811DAABE2A969011D39D747D08B5785";
 const ulong Buyer=3681820066925510659UL;
 static readonly string[] Keys=["18.35:15-rebirth-INGAME","18.35:17-rebirth-INGAME","18.35:11-rebirth-INGAME"];
 static readonly ulong[] Stable=[3681820066925510661UL,3681820066925510657UL,3681820066925510662UL];
 static readonly string[] Templates=["1174-gamedata.base","51483-rebirth.mod","51311-rebirth.mod"];
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_QA_CE5F_OBSERVER_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_QA_CE5F_OBSERVER")!="1"||save is null||!Path.IsPathFullyQualified(save)||
      Path.GetFileName(save)!="Bridge-QA-Limits"||Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(save))))!.StartsWith("tz06-ce5f-observe-",StringComparison.Ordinal)||
      !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Seal(save)){c.Log("CE5F_DISABLED seal-or-scope");return;}
   c.AddSystem("ce5f-restock-catalogue-passive",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
 static bool Seal(string root)
 {
   try {
     for(var parent=new DirectoryInfo(root);parent is not null;parent=parent.Parent)
       if((parent.Attributes&FileAttributes.ReparsePoint)!=0)return false;
     using var q=File.OpenRead(Path.Combine(root,"quick.save")); if(Convert.ToHexString(SHA256.HashData(q))!=Quick)return false;
     var files=new List<string>();
     void Walk(string d){foreach(var p in Directory.EnumerateFileSystemEntries(d)){
       var a=File.GetAttributes(p);if((a&FileAttributes.ReparsePoint)!=0)throw new IOException("reparse");
       if((a&FileAttributes.Directory)!=0)Walk(p);else { if(files.Count>=71)throw new IOException("many");files.Add(p); }
     }}
     Walk(root);if(files.Count!=71)return false;files.Sort(StringComparer.Ordinal);
     using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
     foreach(var p in files){using var stream=File.OpenRead(p);
       h.AppendData(Encoding.UTF8.GetBytes(Path.GetRelativePath(root,p).Replace('\\','/')+"\t"+stream.Length.ToString(CultureInfo.InvariantCulture)+"\t"+Convert.ToHexString(SHA256.HashData(stream))+"\n"));}
     return Convert.ToHexString(h.GetHashAndReset())==Full;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
 }
 sealed record Sample(Shop Shop,Squad Squad,CharacterId Actor,Inventory[] Grids,string Digest,long Units,long Cash,long Fills,long Due,bool Wait);
 sealed class Probe(string save,Action<string> log) : ITickSystem
 {
   Sample[]? baseline;
   long buyerCash;
   bool done, windowSeen, readySeen, abDueSeen, cDueBefore;
   string? lastDepot;
   int unknownSamples; long lastC=2;
   static bool DistinctPhysical(Sample[] s)=>s.SelectMany(x=>x.Grids).Distinct(ReferenceEqualityComparer.Instance).Count()==s.Sum(x=>x.Grids.Length);
   static bool SameRefs(Sample a,Sample b)=>ReferenceEquals(a.Shop,b.Shop)&&ReferenceEquals(a.Squad,b.Squad)&&a.Actor==b.Actor&&
       a.Grids.Length==b.Grids.Length&&a.Grids.Zip(b.Grids).All(pair=>ReferenceEquals(pair.First,pair.Second));
   static string Digest(Inventory[] grids,out long units) {
     var b=new StringBuilder(); units=0;
     foreach(var g in grids) {
       b.Append(g.Width).Append('x').Append(g.Height).Append(':');
       foreach(var x in g.Items){units+=x.Quantity;b.Append(FormattableString.Invariant($"{x.Record}|{x.Type}|{x.MaterialId}|{x.CompanyId}|{x.ColourId}|{x.Uniform}|{x.Crafter}|{x.CrafterClan}|{x.CrafterPlayers}|{x.ItemFunction}|{x.Tags}|{x.Mark}|{x.Level}|{x.Quality:R}|{x.Quantity}|{x.Charges:R}|{x.MaxCharges:R}|{x.X}|{x.Y}|{x.Section}|{x.Width}|{x.Height}|{x.Rotated}|{x.Unique}|{x.Death}|{x.IsLocked}|{x.LimbDamage:R}|{x.LimbWear:R}|{x.LimbStun:R};"));}
       b.AppendLine();
     }
     return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(b.ToString())));
   }
   static Sample? Read(World w,PopulationSystem pop,int n)
   {
     var actor=w.LastingIds.Find(new(Stable[n]));
     if(actor.IsNone||!w.Characters.IsAlive(actor)||!w.Characters.TryResolveNext(actor,out var ix)||
        w.Characters.Cold(ix) is not {IsPlayer:false,Medical:{Dead:false},IsImprisoned:false} a||
        pop.Data.FactionId(a.Faction)!=Owner)return null;
     var pp=w.Characters.Next[ix].Position;var zone=WorldLayout.ZoneOf(pp.X,pp.Z);
     if(w.ActiveZones?.Contains(zone)!=true||w.LoadedZones?.Contains(zone)!=true)return null;
     var matches=w.Squads.All.Where(x=>x.Shop?.Building==Keys[n]).Take(2).ToArray();
     if(matches is not [var sq]||sq.Shop is not {} shop||sq.Leader!=actor||sq.HomeBuilding?.Key!=Keys[n]||
        pop.Data.FactionId(sq.Faction)!=Owner||pop.Data.FactionId(a.Faction)!=Owner||sq.Faction!=a.Faction||
        shop.Containers.Count is <1 or >1024)return null;
     var bags=new List<Inventory>();var keys=new HashSet<string>(StringComparer.Ordinal);
     foreach(var key in shop.Containers){
       if(!keys.Add(key)||w.Fixtures.Find(key) is not {Contents:{} g} fx||g.Width<=0||g.Height<=0||
          (fx.Owner>=0&&fx.Owner!=sq.Faction)||g.Items.Any(x=>x.Quantity<=0||x.Contents is not null))return null;
       var gz=WorldLayout.ZoneOf(fx.Position.X,fx.Position.Z);
       if(w.ActiveZones?.Contains(gz)!=true||w.LoadedZones?.Contains(gz)!=true)return null;
       bags.Add(g);
     }
     if(bags.Contains(shop.Stock,ReferenceEqualityComparer.Instance))return null;
     var refs=bags.ToArray();var hash=Digest(refs,out var units);
     return new(shop,sq,actor,refs,hash,units,sq.Money,shop.Fills,shop.NextRestockTick,shop.RestockWaits);
   }
   void DepotAndWindow(World w,Sample b,Inventory[] exclude)
   {
      var shopSite=w.Buildings.Find(Depot);var native=w.Machines.Find(Depot);
      var forbidden=new HashSet<Inventory>(exclude,ReferenceEqualityComparer.Instance){b.Shop.Stock};
      var depot=PhysicalDepotRead.Read(w,Depot,b.Squad.Faction,forbidden);
      var grid=depot.Grid;
      long? qty=grid is null||shopSite?.Record!=Definition||grid.Width<=0||grid.Height<=0||grid.Items.Any(x=>x.Quantity<=0)?null:
          grid.Items.Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity);
      string tag=$"status={depot.State} sitePresent={shopSite is not null} machinePresent={native is not null} rawGridPresent={native?.Storage is not null} mounted={qty.HasValue} units={qty?.ToString()??"unknown"}";
      if(tag!=lastDepot){lastDepot=tag;log($"CE5F_B_DEPOT tick={w.Tick} {tag} item={Item} noEnsure=True");}
      var seat=w.Players.Seats[0];
      var expected=w.LastingIds.Find(new(Buyer));
      var players=w.Squads.All.Where(s=>s.Faction==w.Player.Faction)
        .SelectMany(s=>s.Members).Distinct().Where(id=>w.Characters.IsAlive(id)&&w.Characters.TryResolveNext(id,out var i)
          &&w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
      if(expected.IsNone||players is not [var player]||player!=expected||
         seat.Selection.Distinct().Take(2).ToArray() is not [var selected]||selected!=player||
         !w.Characters.TryResolveNext(player,out var pi)||!w.Characters.TryResolveNext(b.Actor,out var bi))return;
      var p=w.Characters.Next[pi].Position;var s=w.Characters.Next[bi].Position;
      var dx=p.X-s.X;var dz=p.Z-s.Z;var gap=Math.Sqrt(dx*dx+dz*dz);var y=Math.Abs(p.Y-s.Y);
      var zone=WorldLayout.ZoneOf(p.X,p.Z);
      bool inRange=double.IsFinite(gap)&&double.IsFinite(y)&&gap<=45&&y<15&&
        w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true;
      bool safeOpen=seat.Held is null&&inRange&&!b.Shop.VendorAway&&
        w.Characters.Cold(pi) is {IsPlayer:true,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false,InCombat:false,Fleeing:false} buyer&&buyer.Faction==w.Player.Faction&&
        w.Characters.Cold(bi) is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},IsImprisoned:false,InCombat:false,Fleeing:false,FormerVendor:false} seller&&seller.Faction==b.Squad.Faction&&w.Characters.IsAlive(b.Actor)&&
        !CarrySystem.Asleep(w.Characters,pi)&&!CarrySystem.Asleep(w.Characters,bi);
      if(!readySeen&&safeOpen){
        readySeen=true;
        log(FormattableString.Invariant($"CE5F_B_RANGE_CANDIDATE tick={w.Tick} buyerActor={player} sellerActor={b.Actor} exactBuyer={Buyer} exactSeller={Stable[1]} gap={gap:F3} dy={y:F3} soleAliveBuyer=True awake=True noCombat=True noImprisoned=True heldNull=True commandIssued=False nativeWindowRequired=True"));
      }
      if(!windowSeen&&w.SystemOf<TradeSystem>()?.PublishTrade() is {} view&&view.Customer==player&&view.Trader==b.Actor){
        windowSeen=true;log(FormattableString.Invariant($"CE5F_B_WINDOW_READY tick={w.Tick} buyerActor={player} sellerActor={b.Actor} exactNativePublishTrade=True gap={gap:F3} dy={y:F3} noCommandByObserver=True"));}
   }
   public void SlowWorld(World w)
   {
      if(done||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      if(w.Tick>=85000){End(w,false,"deadline");return;}
      if(w.Tick%15!=6)return; // Bounded point samples, not evidence about every intervening tick.
      if(w.SystemOf<PopulationSystem>() is not {} pop)return;
      var a=Read(w,pop,0); var b=Read(w,pop,1);var c=Read(w,pop,2);
      if(a is null||b is null||c is null){unknownSamples++;return;}
      Sample[] rows=[a,b,c];
      if(!DistinctPhysical(rows)){End(w,false,"physical-alias");return;}
      if(baseline is null){
        if(w.Tick>600||a.Fills!=1||b.Fills!=1||c.Fills!=2||w.Player.Money!=3236||a.Cash!=15066||b.Cash!=3555){
           End(w,false,"initial-exact-snapshot");return;
        }
        baseline=rows;buyerCash=w.Player.Money;
        for(var n=0;n<3;n++){var r=rows[n];log($"CE5F_ARM tick={w.Tick} key={Keys[n]} stable={Stable[n]} owner={Owner} archivedTemplate={Templates[n]} fills={r.Fills} cats={r.Cash} grids={r.Grids.Length} physicalUnits={r.Units} digest={r.Digest} next={r.Due} waits={r.Wait} daily={w.DailyRestock}");}
      }
      var old=baseline;
      if(w.Player.Money!=buyerCash||!SameRefs(old[0],a)||!SameRefs(old[1],b)||!SameRefs(old[2],c)||
        a.Fills!=1||b.Fills!=1||a.Cash!=old[0].Cash||b.Cash!=old[1].Cash||a.Digest!=old[0].Digest||b.Digest!=old[1].Digest||
        a.Due!=old[0].Due||b.Due!=old[1].Due){End(w,false,"protected-physical-or-identity-drift");return;}
      if(!abDueSeen&&w.Tick>=a.Due&&w.Tick>=b.Due&&(!w.DailyRestock||(!a.Wait&&!b.Wait))){
        abDueSeen=true;log($"CE5F_AB_NATURAL_DUE tick={w.Tick} nextA={a.Due} nextB={b.Due} unchanged=True");}
      if(c.Fills==2&&w.Tick>=old[2].Due&&(!w.DailyRestock||!c.Wait)) cDueBefore=true;
      if(w.Tick<=1800||w.Tick%60==6) DepotAndWindow(w,b,rows.SelectMany(x=>x.Grids).ToArray());
      if(c.Fills!=lastC){
         lastC=c.Fills;
         log($"CE5F_C_TRANSITION tick={w.Tick} fills=2->{c.Fills} originalDue={old[2].Due} next={c.Due} physical={old[2].Units}->{c.Units} digestChanged={c.Digest!=old[2].Digest} cats={old[2].Cash}->{c.Cash} observedAtDueBefore={cDueBefore}");
         End(w,c.Fills==3&&w.Tick>=old[2].Due&&c.Due>old[2].Due&&c.Digest!=old[2].Digest&&abDueSeen,"native-c-transition");
      }else if(c.Due!=old[2].Due){End(w,false,"c-timer-drift-before-fill");}
   }
   void End(World w,bool result,string reason){
     done=true;bool seal=Seal(save);
     log($"CE5F_END tick={w.Tick} restockPass={result&&seal} reason={reason} initial={baseline is not null} abDue={abDueSeen} cFills={lastC} window={windowSeen} rangeCandidate={readySeen} samplePeriod=15 unknownSamples={unknownSamples} archiveUnchanged={seal} noTimerWrites=True noActorMutation=True noOrders=True noSaves=True");
   }
 }
}
