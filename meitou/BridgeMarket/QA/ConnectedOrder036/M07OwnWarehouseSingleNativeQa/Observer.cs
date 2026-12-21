using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using HarmonyLib;
using Meitou.Simulation.Production;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

public sealed class M07CraftedKitOwnOneQa : IMod
{
 const string Seed="81E0169669E51AFC82284A38E46D430744E8CB494FA7C3D439DA3FF0ABF7B535",
 Site="4-zone18.35-INGAME",Definition="14394-Newwworld.mod",Item="515-gamedata.base",Owner="204-gamedata.base";
 const string Mode="m07_crafted_kit_own_warehouse_withdraw_one_qa",Flags="isolatedOneAttempt=True noAuthority=True noNpc=True noMovementOrder=True noTreatmentOrder=True noCashOrder=True noSaveOrder=True"; static bool Manifest(string save){
   try {
     for(DirectoryInfo? info=new(save);info is not null;info=info.Parent)if((info.Attributes&FileAttributes.ReparsePoint)!=0)return false;
     using var reader=new StreamReader(typeof(M07CraftedKitOwnOneQa).Assembly.GetManifestResourceStream("M07.CraftedKit.Seed.sha256")!);
     var expected=new Dictionary<string,string>(StringComparer.Ordinal);
     while(reader.ReadLine() is {} line){
       if(line.Length<=65||line[64]!=' '||!expected.TryAdd(line[65..],line[..64]))return false;
     }
     if(expected.Count!=107||!expected.TryGetValue("quick.save",out var quick)||quick!=Seed)return false;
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
      !Path.GetFileName(Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile)))!.StartsWith("tz06-m07-crafted-kit-one-",StringComparison.Ordinal)||
      !string.Equals(Path.GetFullPath(save),Path.GetFullPath(Path.Combine(profile,"save","Bridge-QA-Limits")),StringComparison.OrdinalIgnoreCase)){
     ctx.Log("M07_OWN_ONE_END proof=unknown reason=profile-scope "+Flags);return;
   }
   var dir=Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(profile))!;
   var marker=Path.Combine(dir,"m07-own-one.arm");
   if(!Armed(marker)||!Manifest(save)||Archived(save) is not {} native){ctx.Log("M07_OWN_ONE_END pass=False issued=False reason=marker-or-exact107-archive "+Flags);return;}
   var probe=new Probe(save,marker,native,ctx.Log);
   var take=typeof(ProductionSystem).GetMethod("Take",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(World),typeof(TakeFromMachine)],null);
   if(active is not null||take is null||take.ReturnType!=typeof(void)||Harmony.GetPatchInfo(take) is not null){
     ctx.Log("M07_OWN_ONE_END pass=False issued=False reason=native-take-hook-unavailable-or-already-patched "+Flags);return;
   }
   var flags=BindingFlags.Static|BindingFlags.NonPublic;
   ctx.Harmony.Patch(take,prefix:new HarmonyMethod(typeof(M07CraftedKitOwnOneQa).GetMethod(nameof(BeforeTake),flags)),
      postfix:new HarmonyMethod(typeof(M07CraftedKitOwnOneQa).GetMethod(nameof(AfterTake),flags)));
   active=probe;
   ctx.Log($"M07_OWN_ONE_ARCHIVE exact107=True seed={Seed} nativePlayer={native.Actor.Handle} site={Site} inventoryUnits=1 {Flags}");
   ctx.AddSystem(Mode,_=>probe,SystemAnchor.End);
 }
 static Probe? active;
 const string ArmText="M07_OWN_ONE_QA 81E0169669E51AFC82284A38E46D430744E8CB494FA7C3D439DA3FF0ABF7B535 5287076364527075332 4-zone18.35-INGAME 515-gamedata.base 1";
 static bool Armed(string marker){
   try{return Environment.GetEnvironmentVariable("LEB_QA_M07_OWN_ONE")=="EXACT_81E0_ONE"&&
       !File.Exists(marker+".used")&&new FileInfo(marker) is {Length:>0 and <=200}&&(File.GetAttributes(marker)&FileAttributes.ReparsePoint)==0&&
       File.ReadAllText(marker).TrimEnd('\r','\n')==ArmText;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
 }
 static bool BeforeTake(World __0,TakeFromMachine __1,out Probe? __state){
   __state=null;
   if(active is not {} a||!a.Ours(__0,__1))return true;
   if(!a.Allow(__0,__1))return false;
   __state=a;return true;
 }
 static void AfterTake(World __0,bool __runOriginal,Probe? __state)=>__state?.Complete(__0,__runOriginal);
 const ulong ExactStable=5287076364527075332UL;
 const string ActorRecord="1533662-rebirth.mod",Material="5263-lanterns_otto.mod";
 sealed record Archive(SaveCharacter Actor,ulong Stable);
 static Archive? Archived(string save){
   try{
     var arc=SaveGame.Load(save);
     if(arc.RejectedFiles.Count!=0)return null;
     var who=arc.Platoons.Where(p=>p.FactionId==Owner).SelectMany(p=>p.Characters).Where(c=>c.OwnerFactionId==Owner&&c.RecordId==ActorRecord).Take(2).ToArray();
     if(who is not [var a]||!ReferenceEquals(arc.BuildHandles().Character(a.Handle),a))return null;
     var hits=arc.Zones.Where(z=>z.Key.ToString()=="18.35").SelectMany(z=>(z.Value.BuildingList?.Instances??[])
        .Where(b=>b.Id==Site&&b.Target==Definition).Select(b=>(b,z.Value.File))).Take(2).ToArray();
     if(hits is not [var hit]||hit.b.States.Distinct(StringComparer.Ordinal).Count()!=hit.b.States.Count)return null;
     var states=hit.File.Records.Where(r=>hit.b.States.Contains(r.StringId)).ToArray();
     if(states.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var owner]||
         owner.Strings.GetValueOrDefault("owner faction ID")!=Owner||states.Where(r=>r.RecordType==FcsRecordType.InventoryState).ToArray() is not [var stock])return null;
     var rows=SaveInventory.Read(hit.File,stock);
     if(rows is not [var kit]||kit.BaseId!=Item||kit.Quantity!=1||kit.Contents is not null||kit.MaterialId!=Material||kit.Quality!=40||kit.Charges!=400||kit.ItemFunction!=1||!string.IsNullOrEmpty(kit.ModTag))return null;
     var all=SaveLastingIds.Read(arc.LastingIds)?.Entries;
     var ids=all?.Where(x=>x.Hand==a.Handle).Take(2).ToArray();
     ulong? stable=ids is [var x]&&x.Record==a.RecordId&&x.Id!=0&&all!.Count(y=>y.Id==x.Id)==1?x.Id:null;
     return stable==ExactStable?new(a,ExactStable):null;
   }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){return null;}
 }
 sealed record Live(World World,CharacterId Actor,CharacterCold Cold,object Building,Machine Machine,Inventory Source,Inventory Bag,ItemInstance Lot,Vector3 Position);
 sealed record Row(ItemInstance Ref,string State,object? Contents);
 sealed record Grid(Inventory Ref,object Items,Row[] Rows);
 sealed class Probe(string save,string marker,Archive native,Action<string> log):ITickSystem
 {
   bool done,authorized;long next=240;
   string prior="";
   Live? pin,atDispatch;
   TakeFromMachine? pending;
   Grid[]? pocketsBefore;
   string? lotVariant;
   long money;
   void Note(string code,string text)=>log($"M07_OWN_ONE_{code} {text} {Flags}");
   public void SlowWorld(World w){
     if(done||w.Tick<next)return;
     if(pending is not null){End(w,false,"native-dispatch-not-observed");return;}
     var reason=Observe(w,TablePhase.SlowWorld,out var proof,out var live);
     if(reason is not null||live is null){
       if(w.Tick>=3600){End(w,false,reason??"preflight");return;}
       if(reason!=prior){prior=reason??"";Note("WAIT",$"tick={w.Tick} reason={reason} {proof}");}
       next=w.Tick+60;return;
     }
     if(!Armed(marker)||!Manifest(save)){End(w,false,"arm-or-original-manifest-changed");return;}
     pin=live;
     pending=new TakeFromMachine(live.Actor,Site,Slot:-1,Index:0,Count:1){Tick=w.Tick+1,BagFirst=false};
     Note("ENQUEUE",$"tick={w.Tick} scheduledTick={pending.Tick} slot=-1 index=0 count=1 bagFirst=False {proof}");
     w.Defer(pending);
   }
   public bool Ours(World w,TakeFromMachine c)=>pin is {} l&&ReferenceEquals(w,l.World)&&pending is {} future&&
      (ReferenceEquals(c,future)||c.Character==future.Character&&c.Site==Site&&c.Slot==-1&&c.Index==0&&c.Count==1);
   public bool Allow(World w,TakeFromMachine c){
     if(done||authorized)return false;
     try{
       if(pending is null||pin is null||!ReferenceEquals(c,pending)||c.Tick!=w.Tick||c.BagFirst||!Armed(marker)||!Manifest(save)){
         End(w,false,"dispatch-ticket-or-archive-unattested");return false;
       }
       var reason=Observe(w,TablePhase.Inputs,out _,out var live);
       if(reason is not null||live is null||!Same(pin,live)){End(w,false,reason??"reference-or-position-drift");return false;}
       var snap=Capture(live.Bag,null);
       if(snap is null){End(w,false,"main-worn-snapshot-unattested");return false;}
       pocketsBefore=snap;lotVariant=Variant(live.Lot);money=w.Player.Money;atDispatch=live;
       if(!ConsumeOneAttempt(marker)){End(w,false,"external-one-use-marker-consumed-or-unavailable");return false;}
       authorized=true;
       Note("DISPATCH",$"tick={w.Tick} sameNativeInputTickRechecked=True scope=own-player site={Site} slot=-1 index=0 count=1 bagFirst=False");
       return true;
     }catch(Exception e){End(w,false,"deny-on-preflight-"+e.GetType().Name);return false;}
   }
   public void Complete(World w,bool ran){
     try{
       if(!authorized||atDispatch is not {} live||pocketsBefore is null||lotVariant is null||!ran){
         End(w,false,"native-take-not-run");return;
       }
       var incoming=live.Bag.Items.Where(x=>x.Record==Item&&x.Section=="main").ToArray();
       var moved=incoming.Length==1?incoming[0]:null;
       var after=Capture(live.Bag,moved);
       bool sourceEmpty=live.Source.Items.Count==0&&ReferenceEquals(w.Machines.Find(Site)?.Storage,live.Source);
       bool sameBuyer=w.Characters.TryResolveNext(live.Actor,out var slot)&&ReferenceEquals(w.Characters.Cold(slot),live.Cold)&&
          ReferenceEquals(live.Cold.Inventory,live.Bag)&&w.Characters.Next[slot].Position==live.Position&&w.Players.Seats[0].Held is null;
       bool exact=moved is not null&&moved.Quantity==1&&ReferenceEquals(live.Lot,moved)&&Variant(moved)==lotVariant;
       bool others=after is not null&&Unchanged(pocketsBefore,after);
       bool purse=w.Player.Money==money&&money==0;
       bool archive=Manifest(save);
       Note("POST",$"tick={w.Tick} source1to0={sourceEmpty} buyerMain0to1={incoming.Length==1&&incoming[0].Quantity==1} sameActorMain={sameBuyer} exactSameLotAndFullVariant={exact} otherRootAndWornUnchanged={others} purse0Unchanged={purse} exact107Unchanged={archive}");
       End(w,sourceEmpty&&sameBuyer&&exact&&others&&purse&&archive,"native-post-compare");
     }catch(Exception e){End(w,false,"post-read-failed-"+e.GetType().Name);}
   }
   void End(World w,bool pass,string reason){
     if(done)return;
     done=true;Note("END",$"tick={w.Tick} pass={pass} issued={pending is not null} nativeAllowed={authorized} reason={reason} noRetry=True");
   }
   static bool Same(Live x,Live y)=>ReferenceEquals(x.World,y.World)&&x.Actor==y.Actor&&ReferenceEquals(x.Cold,y.Cold)&&
      ReferenceEquals(x.Building,y.Building)&&ReferenceEquals(x.Machine,y.Machine)&&ReferenceEquals(x.Source,y.Source)&&
      ReferenceEquals(x.Bag,y.Bag)&&ReferenceEquals(x.Lot,y.Lot)&&x.Position==y.Position;
   static string Variant(ItemInstance i)=>JsonSerializer.Serialize(new {i.Record,i.Type,i.ItemFunction,i.MaterialId,i.CompanyId,i.ColourId,
     i.Level,i.Quality,ChargeBits=BitConverter.SingleToInt32Bits(i.Charges),MaxBits=BitConverter.SingleToInt32Bits(i.MaxCharges),
     i.ModTag,i.Tags,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Mark,i.Unique,i.Death,i.Width,i.Height,i.StackLimit,
     i.Rotated,i.LimbDamage,i.LimbWear,i.LimbStun,i.IsLocked});
   static bool ConsumeOneAttempt(string marker){
     try{using var f=new FileStream(marker+".used",FileMode.CreateNew,FileAccess.Write,FileShare.None);return true;}
     catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException){return false;}
   }
   static Grid[]? Capture(Inventory root,ItemInstance? except){
     var seen=new HashSet<object>(ReferenceEqualityComparer.Instance);var snapshots=new List<Grid>();int count=0;
     if(!Scan(root,0))return null;
     return snapshots.ToArray();
     bool Scan(Inventory g,int depth){
       if(depth>8||!seen.Add(g)||!seen.Add(g.Items))return false;
       var rows=new List<Row>();
       foreach(var i in g.Items){
         if(!seen.Add(i)||++count>512)return false;
         if(ReferenceEquals(i,except)){if(!ReferenceEquals(g,root))return false;continue;}
         rows.Add(new(i,JsonSerializer.Serialize(new {i.Section,i.X,i.Y,i.Quantity,Variant=Variant(i)}),i.Contents));
         if(i.Contents is {} child&&!Scan(child,depth+1))return false;
       }
       snapshots.Add(new(g,g.Items,rows.ToArray()));return true;
     }
   }
   static bool Unchanged(Grid[] a,Grid[] b)=>a.Length==b.Length&&a.Zip(b).All(x=>ReferenceEquals(x.First.Ref,x.Second.Ref)&&
      ReferenceEquals(x.First.Items,x.Second.Items)&&x.First.Rows.Length==x.Second.Rows.Length&&
      x.First.Rows.Zip(x.Second.Rows).All(y=>ReferenceEquals(y.First.Ref,y.Second.Ref)&&ReferenceEquals(y.First.Contents,y.Second.Contents)&&y.First.State==y.Second.State));
   string? Observe(World w,TablePhase phase,out string proof,out Live? live){
     proof="";live=null;
     if(w.Start.Kind!=WorldStartKind.Load||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
        w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||w.Player.Money!=0||w.Characters.Phase!=phase)return "exact-solo-runtime-purse";
     if(w.SystemOf<PopulationSystem>() is not {} p||p.Data.FactionId(w.Player.Faction)!=Owner||
        w.Buildings.Find(Site) is not {Complete:true,Destroyed:false,Stowed:false,Record:Definition} b||b.Owner!=w.Player.Faction||
        w.ActiveZones?.Contains(b.Zone)!=true||w.LoadedZones?.Contains(b.Zone)!=true||
        w.Machines.Find(Site) is not {Site:Site,Data:{Id:Definition,IsStorage:true,IsProducer:false},ShopStock:false,Closed:false,Storage:{} source} machine)return "exact-own-storage-not-active-mounted";
     proof="nativeStorageMounted=True";
     if(w.Fixtures.Find(Site) is not null||w.Fixtures.All.Any(f=>ReferenceEquals(f.Contents,source))||
        w.Squads.All.Any(s=>ReferenceEquals(s.Shop?.Stock,source))||
        w.Machines.All.Count(m=>ReferenceEquals(m.Storage,source))!=1)return "fixture-projection-or-storage-alias";
     var seat=w.Players.Seats[0];var selected=seat.Selection.Distinct().Take(2).ToArray();
     if(seat.Held is not null||selected is not [var id]||id.IsNone||
        !w.Characters.TryResolveNext(id,out var slot)||!w.Characters.IsAlive(id)||
        w.Characters.Cold(slot) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag,Save:{Source:{} saved}} a||
        a.Faction!=b.Owner||a.RecordId!=native.Actor.RecordId||saved.Handle!=native.Actor.Handle||saved.RecordId!=a.RecordId||
        (a.LastingId.Value!=native.Stable||w.LastingIds.Find(a.LastingId)!=id))return "exact-selected-player-unattested";
     proof+=" exactPlayer=True";
     if(w.TakeIntoBackpack||InventoryCommands.MainClosed(a)||ReferenceEquals(source,bag)||ReferenceEquals(source,bag.Backpack?.Contents))return "pocket-only-path-unattested";
     var items=source.Items;
     if(items.Count!=1||items.Any(i=>!Plain(i)||i.Record!=Item)||items.Sum(i=>(long)i.Quantity)!=1||items.Distinct(ReferenceEqualityComparer.Instance).Count()!=items.Count||
        items.Any(i=>bag.Items.Any(x=>ReferenceEquals(x,i)))||bag.Items.Any(x=>x.Record==Item))return "one-exact-native-kit-or-destination-family-mismatch";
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
     bool historicalCell=bag.Width>=7&&bag.Height>=4&&!grid[5,2]&&!grid[6,2]&&!grid[5,3]&&!grid[6,3];
     bool nativeRoom=bag.HasRoomIn("main",lot);
     proof+=$" nativeMainStackLimit={limit} mainOccupiedCells={used} nativeMainRoom={nativeRoom} independentMainCell={open} historicalMainCell5x2Free={historicalCell}";
     if(!open||!historicalCell||!nativeRoom)return "native-main-fit-unattested";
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
     proof+=$" sameFloor=True indoors={inside} exactLiveCandidateIndex=0 nativeStorageUnits=1 item={Item} purse=0 snapshotOnly=True commandBagFirstMustBeFalse=True noRightClickInvoked=True";
     live=new Live(w,id,a,b,machine,source,bag,lot,from);
     return null;
   }
   static bool Plain(ItemInstance i)=>i.Type.ToString()=="Item"&&i.ItemFunction==1&&i.Quantity==1&&i.MaterialId==Material&&i.Quality==40&&i.Charges==400&&i.MaxCharges==400&&string.IsNullOrEmpty(i.ModTag)&&string.IsNullOrEmpty(i.Tags)&&i.Contents is null&&
     i.Lock is null&&!i.IsLocked&&i.Mark==StolenMark.None&&!i.Death&&!i.Unique&&!i.Rotated&&i.Width==2&&i.Height==2;
 }
}
