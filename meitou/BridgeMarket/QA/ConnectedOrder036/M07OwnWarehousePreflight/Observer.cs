using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

public sealed class M07OwnWarehousePreflightQa : IMod
{
 const string Seed="4A3755EC18AF5015FA6A55B6C068813A76C5797615021E1AD1864B9E2CC77F83",
 Site="5-zone18.35-INGAME",Definition="14394-Newwworld.mod",Item="580-gamedata.base",Owner="204-gamedata.base";
 const string Mode="m07_own_warehouse_withdraw_preflight_readonly",Flags="observerOnly=True noActions=True noWithdrawal=True noAuthority=True noEquip=True noMutation=True"; static bool Manifest(string save){
   try {
     for(DirectoryInfo? info=new(save);info is not null;info=info.Parent)if((info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
     using var reader=new StreamReader(typeof(M07OwnWarehousePreflightQa).Assembly.GetManifestResourceStream("M07.Seed.sha256")!);
     var expected=new Dictionary<string,string>(StringComparer.Ordinal);
     while(reader.ReadLine() is {} line){
       if(line.Length<=65||line[64]!=' '||!expected.TryAdd(line[65..],line[..64]))return false;
     }
     if(expected.Count!=73||!expected.TryGetValue("quick.save",out var quick)||quick!=Seed)return false;
     var pending=new Stack<string>();pending.Push(save);
     while(pending.TryPop(out var dir)){
       foreach(var child in Directory.EnumerateFileSystemEntries(dir)){
         var attributes=File.GetAttributes(child);
         if((attributes&FileAttributes.ReparsePoint)!=0)return false;
         if((attributes&FileAttributes.Directory)!=0){pending.Push(child);continue;}
         string key=Path.GetRelativePath(save,child).Replace('\\','/');
         if(!expected.Remove(key,out var sha))return false;
         using var stream=File.OpenRead(child);
         if(Convert.ToHexString(SHA256.HashData(stream))!=sha)return false;
       }
     }
     return expected.Count==0;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
 }
 public void Initialize(ModContext ctx){
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!=Mode)return;
   var profile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(profile is null||save is null||!Path.IsPathFullyQualified(profile)||!Path.IsPathFullyQualified(save)||
      Path.GetFileName(Path.TrimEndingDirectorySeparator(profile))!="profile"||
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile)))!.StartsWith("tz06-m07-own-warehouse-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(profile,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase)){
     ctx.Log("M07_PREFLIGHT_END proof=unknown reason=profile-scope "+Flags);return;
   }
   if(!Manifest(save)||Archived(save) is not {} native){ctx.Log("M07_PREFLIGHT_END proof=unknown reason=exact73-archive "+Flags);return;}
   ctx.Log($"M07_PREFLIGHT_ARCHIVE exact73=True seed={Seed} nativePlayer={native.Actor.Handle} site={Site} inventoryUnits=2 {Flags}");
   ctx.AddSystem(Mode,_=>new Probe(save,native,ctx.Log),SystemAnchor.End);
 }
 sealed record Archive(SaveCharacter Actor,ulong? Stable);
 static Archive? Archived(string save){
   try{
     var arc=SaveGame.Load(save);
     if(arc.RejectedFiles.Count!=0)return null;
     var who=arc.Platoons.Where(p=>p.FactionId==Owner).SelectMany(p=>p.Characters).Where(c=>c.OwnerFactionId==Owner).Take(2).ToArray();
     if(who is not [var a]||!ReferenceEquals(arc.BuildHandles().Character(a.Handle),a))return null;
     var hits=arc.Zones.Where(z=>z.Key.ToString()=="18.35").SelectMany(z=>(z.Value.BuildingList?.Instances??[])
        .Where(b=>b.Id==Site&&b.Target==Definition).Select(b=>(b,z.Value.File))).Take(2).ToArray();
     if(hits is not [var hit]||hit.b.States.Distinct(StringComparer.Ordinal).Count()!=hit.b.States.Count)return null;
     var states=hit.File.Records.Where(r=>hit.b.States.Contains(r.StringId)).ToArray();
     if(states.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var owner]||
         owner.Strings.GetValueOrDefault("owner faction ID")!=Owner||states.Where(r=>r.RecordType==FcsRecordType.InventoryState).ToArray() is not [var stock])return null;
     var rows=SaveInventory.Read(hit.File,stock);
     if(rows.Any(r=>r.BaseId!=Item||r.Quantity<=0||r.Contents is not null)||rows.Sum(r=>(long)r.Quantity)!=2)return null;
     var all=SaveLastingIds.Read(arc.LastingIds)?.Entries;
     var ids=all?.Where(x=>x.Hand==a.Handle).Take(2).ToArray();
     ulong? stable=ids is [var x]&&x.Record==a.RecordId&&x.Id!=0&&all!.Count(y=>y.Id==x.Id)==1?x.Id:null;
     return new(a,stable);
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){return null;}
 }
 sealed class Probe(string save,Archive native,Action<string> log):ITickSystem
 {
   bool done;long next=240;
   string prior="";
   void Note(string code,string text)=>log($"M07_PREFLIGHT_{code} {text} {Flags}");
   public void SlowWorld(World w){
     if(done||w.Tick<next)return;
     var failure=Observe(w,out var proof);
     if(failure is null||w.Tick>=3600){
       done=true;Note("END",$"tick={w.Tick} proof={(failure is null?"strict-preflight":"unknown")} reason={failure??"ready-readonly"} {proof}");return;
     }
     if(failure!=prior){prior=failure;Note("WAIT",$"tick={w.Tick} proof=unknown reason={failure} {proof}");}
     next=w.Tick+60;
   }
   string? Observe(World w,out string proof){
     proof="";
     if(w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||w.Player.Money!=802||w.Characters.Phase!=TablePhase.SlowWorld)return "exact-solo-runtime-purse";
     if(w.SystemOf<PopulationSystem>() is not {} p||p.Data.FactionId(w.Player.Faction)!=Owner||
        w.Buildings.Find(Site) is not {Complete:true,Destroyed:false,Stowed:false,Record:Definition} b||b.Owner!=w.Player.Faction||
        w.ActiveZones?.Contains(b.Zone)!=true||w.LoadedZones?.Contains(b.Zone)!=true||
        w.Machines.Find(Site) is not {Site:Site,Data:{Id:Definition,IsStorage:true,IsProducer:false},ShopStock:false,Closed:false,Storage:{} source})return "exact-own-storage-not-active-mounted";
     proof="nativeStorageMounted=True";
     if(w.Fixtures.Find(Site) is not null||w.Fixtures.All.Any(f=>ReferenceEquals(f.Contents,source))||
        w.Squads.All.Any(s=>ReferenceEquals(s.Shop?.Stock,source))||
        w.Machines.All.Count(m=>ReferenceEquals(m.Storage,source))!=1)return "fixture-projection-or-storage-alias";
     var seat=w.Players.Seats[0];var selected=seat.Selection.Distinct().Take(2).ToArray();
     if(seat.Held is not null||selected is not [var id]||id.IsNone||
        !w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
        w.Characters.Cold(slot) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag,Save:{Source:{} saved}} a||
        a.Faction!=b.Owner||a.RecordId!=native.Actor.RecordId||saved.Handle!=native.Actor.Handle||saved.RecordId!=a.RecordId||
        native.Stable is ulong stable&&(a.LastingId.Value!=stable||w.LastingIds.Find(a.LastingId)!=id))return "exact-selected-player-unattested";
     proof+=" exactPlayer=True";
     if(w.TakeIntoBackpack||InventoryCommands.MainClosed(a)||ReferenceEquals(source,bag)||ReferenceEquals(source,bag.Backpack?.Contents))return "pocket-only-path-unattested";
     var items=source.Items;
     if(items.Count==0||items.Any(i=>!Plain(i)||i.Record!=Item)||items.Sum(i=>(long)i.Quantity)!=2||items.Distinct(ReferenceEqualityComparer.Instance).Count()!=items.Count||
        items.Any(i=>bag.Items.Any(x=>ReferenceEquals(x,i)))||bag.Items.Any(x=>x.Record==Item))return "two-plain-source-units-or-destination-family-mismatch";
     var lot=items[0];int limit=bag.LimitOf(lot);
     if(limit<1||bag.Width is <1 or >128||bag.Height is <1 or >128||lot.Width>bag.Width||lot.Height>bag.Height)return "native-main-limit-or-grid-size";
     var grid=new bool[bag.Width,bag.Height];var used=0;
     foreach(var cell in bag.Items.Where(x=>x.Section=="main")){
       if(cell.Width<1||cell.Height<1||cell.X<0||cell.Y<0||cell.X>bag.Width-cell.Width||cell.Y>bag.Height-cell.Height)return "unknown-main-occupancy";
       for(int x=cell.X;x<cell.X+cell.Width;x++)for(int y=cell.Y;y<cell.Y+cell.Height;y++){
         if(grid[x,y])return "main-occupancy-overlap";
         grid[x,y]=true;used++;
       }
     }
     bool open=false;
     for(int x=0;x<=bag.Width-lot.Width&&!open;x++)for(int y=0;y<=bag.Height-lot.Height&&!open;y++){
       bool valid=true;
       for(int i=x;i<x+lot.Width;i++)for(int j=y;j<y+lot.Height;j++)valid&=!grid[i,j];
       open=valid;
     }
     bool nativeRoom=bag.HasRoomIn("main",lot);
     proof+=$" nativeMainStackLimit={limit} mainOccupiedCells={used} nativeMainRoom={nativeRoom} independentMainCell={open}";
     if(!open||!nativeRoom)return "native-main-fit-unattested";
     var from=w.Characters.Next[slot].Position;var to=b.Position;
     float xz=Vector2.Distance(new(from.X,from.Z),new(to.X,to.Z));
     var sight=w.Sight;
     int playerPlace=sight.PlaceOf(slot),targetPlace=sight.PlaceAt(to),siteRoom=sight.RoomOfSite(b);
     int playerFloor=sight.FloorOf(slot,from),siteFloor=sight.FloorAt(to);
     proof+=$" actor={id} xz={xz:R} dy={Math.Abs(from.Y-to.Y):R} playerPlace={playerPlace} targetPlace={targetPlace} siteRoom={siteRoom} playerFloor={playerFloor} siteFloor={siteFloor}";
     if(!float.IsFinite(xz)||xz>60)return "strict-xz-range-not-met";
     bool inside=playerPlace>=0&&playerPlace==targetPlace&&playerPlace==siteRoom&&sight.InRoomOfSite(b,playerPlace)&&playerFloor>=0&&playerFloor==siteFloor;
     bool exterior=playerPlace<0&&targetPlace<0&&siteRoom<0&&string.IsNullOrEmpty(b.Parent)&&sight.Outdoors(slot)&&!sight.InsideCutRoom(from)&&!sight.InsideCutRoom(to)&&Math.Abs(from.Y-to.Y)<=3&&
        !w.Walkability.AwaitsMesh(from.X,from.Z)&&!w.Walkability.AwaitsMesh(to.X,to.Z)&&
        w.Walkability.FloorNear(from.X,from.Z,from.Y,3) is {} f1&&w.Walkability.FloorNear(to.X,to.Z,to.Y,3) is {} f2&&
        Math.Abs(f1.Y-from.Y)<=3&&Math.Abs(f2.Y-to.Y)<=3&&Math.Abs(f1.Y-f2.Y)<=3;
     if(!inside&&!exterior)return "strict-current-room-or-ground-floor-unattested";
     proof+=$" sameFloor=True indoors={inside} exactLiveCandidateIndex=0 nativeStorageUnits=2 item={Item} purse=802 snapshotOnly=True commandBagFirstMustBeFalse=True noRightClickInvoked=True";
     return null;
   }
   static bool Plain(ItemInstance i)=>i.Type.ToString()=="Item"&&i.ItemFunction==0&&i.Quantity>0&&i.Contents is null&&
     i.Lock is null&&!i.IsLocked&&i.Mark==StolenMark.None&&!i.Death&&!i.Unique&&!i.Rotated&&i.Width>0&&i.Height>0;
 }
}
