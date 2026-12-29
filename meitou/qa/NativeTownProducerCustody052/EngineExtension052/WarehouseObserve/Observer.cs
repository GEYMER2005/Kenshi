using System.Runtime.InteropServices;
using System.Reflection;
using System.Numerics;
using System.Collections;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Locks;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa.DryWarehouse;
public sealed class Observer:IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";

    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Child(string? p,string root)=>p is not null&&Path.GetFullPath(p).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    static StringComparison PathCompare=>StringComparison.OrdinalIgnoreCase;
    const uint OpenReparseDirectory=0x02200000, QueryReparse=0x000900A8, MountPointTag=0xA0000003;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint control,IntPtr input,uint inputLen,[Out] byte[] output,uint outputLen,out uint actual,IntPtr overlapped);
    static bool VerifiedJunction(string point,string exact)
    {
        if(!Directory.Exists(point)||!Plain(exact))return false;
        var path=new DirectoryInfo(point);
        // Inspect only the first target; reject symlinks and every chain.
        if(path.ResolveLinkTarget(returnFinalTarget:false) is not DirectoryInfo direct||
           !string.Equals(Path.TrimEndingDirectorySeparator(direct.FullName),exact,PathCompare)||
           !Plain(direct.FullName))return false;
        using var h=CreateFileW(point,0,7,IntPtr.Zero,3,OpenReparseDirectory,IntPtr.Zero);
        byte[] tag=new byte[16384];
        return !h.IsInvalid&&DeviceIoControl(h,QueryReparse,IntPtr.Zero,0,tag,(uint)tag.Length,out uint size,IntPtr.Zero)&&
            size>=8&&BitConverter.ToUInt32(tag)==MountPointTag;
    }
    static bool Sha(string path,string? expected)
    {
        if(expected is null||!Regex.IsMatch(expected,@"^[A-F0-9]{64}$")||!File.Exists(path)||
           (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream))==expected;
    }
    static bool VerifiedAssets(string game,string run)
    {
        if(!OperatingSystem.IsWindows())return false;
        // The only permitted reparse nodes point straight at the audited physical D copy.
        // No path below Steam (including an indirectly relocated D symlink) can pass.
        var labGame=Path.Combine(Lab,"game");
        var checkpoint=Path.Combine(Lab,"checkpoint");
        var marker=Path.Combine(checkpoint,"test-file-fingerprints.json");
        var exe=Environment.ProcessPath;
        if(!Plain(Path.GetPathRoot(Lab)!)||!Plain(Lab)||!Plain(labGame)||!Plain(checkpoint)||!File.Exists(marker)||
           (File.GetAttributes(marker)&FileAttributes.ReparsePoint)!=0||new FileInfo(marker).Length is <=0 or >8192||
           !Plain(Path.Combine(run,"client"))||exe is null||!Child(exe,Path.Combine(run,"client")))return false;
        foreach(var asset in new[]{"data","locale"})
        {
            var expected=Path.Combine(labGame,asset);
            if(!VerifiedJunction(Path.Combine(game,asset),expected))return false;
        }
        try
        {
            using var json=JsonDocument.Parse(File.ReadAllText(marker));
            if(json.RootElement.ValueKind!=JsonValueKind.Object)return false;
            string? Entry(string key)=>json.RootElement.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
            return Sha(Path.Combine(labGame,"data","gamedata.base"),Entry("steamGameData"))&&
                   Sha(Path.Combine(labGame,"kenshi_x64.exe"),Entry("steamExecutable"))&&
                   Sha(Path.Combine(game,"kenshi_x64.exe"),Entry("steamExecutable"))&&
                   Sha(exe,Entry("testClient"));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {return false;}
    }
    const string Mod="LEBDryWarehouseObserve052QA", Fixture="LEBDryWarehouse052QA";
    const string Town="18205530-LEBDryWarehouse052QA-INGAME", TownRecord="18205531-LEBDryWarehouse052QA.mod";
    const string Owner="18205532-LEBDryWarehouse052QA.mod", Actor="18205535-LEBDryWarehouse052QA.mod", Squad="18205536-LEBDryWarehouse052QA.mod";
    const string Donor="44.11:18205533-LEBDryWarehouse052QA-INGAME", Target="44.11:18205534-LEBDryWarehouse052QA-INGAME", Store="44.11:18205540-LEBDryWarehouse052QA-INGAME";
    const string NativeDll="3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4";
    static MethodInfo? Marker=>typeof(AiSystem).GetMethod("WorkMarker",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(World),typeof(TownBuilding),typeof(Vector3)],null);
    static MethodInfo? Contact=>typeof(AiSystem).GetMethod("AtWorkplace",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding)],null);
    static MethodInfo? Serialized=>typeof(MachineSave).GetMethod("StorageItems",BindingFlags.Static|BindingFlags.NonPublic,null,[typeof(Meitou.Simulation.Items.Inventory)],null);
    public static bool NativeMethodsVerified()=>Marker?.ReturnType==typeof(Vector3)&&Contact?.ReturnType==typeof(bool)&&
        Serialized is {} m&&typeof(IEnumerable).IsAssignableFrom(m.ReturnType);
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_DRY_WAREHOUSE") is not ("OBSERVE" or "REGISTER-EMPTY-GRID-ONLY" or "COLD-EMPTY-READONLY" or "COLD-EMPTY-BOOTSTRAP-QA")||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||
           !Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            bool register=Environment.GetEnvironmentVariable("LEB052_DRY_WAREHOUSE")=="REGISTER-EMPTY-GRID-ONLY";
            bool bootstrap=Environment.GetEnvironmentVariable("LEB052_DRY_WAREHOUSE")=="COLD-EMPTY-BOOTSTRAP-QA";
            bool cold=bootstrap||Environment.GetEnvironmentVariable("LEB052_DRY_WAREHOUSE")=="COLD-EMPTY-READONLY";
            var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));
            var game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||
               !Regex.IsMatch(Path.GetFileName(run),cold?(bootstrap?@"^DryWarehouse052-ColdBootstrap-[0-9]{8}-[0-9]{9}$":@"^DryWarehouse052-Cold-[0-9]{8}-[0-9]{9}$"):register?@"^DryWarehouse052-Register-[0-9]{8}-[0-9]{9}$":@"^DryWarehouse052-Run-[0-9]{8}-[0-9]{9}$")||
               !string.Equals(profile,Path.Combine(run,"profile"),PathCompare)||
               !string.Equals(game,Path.Combine(run,"game"),PathCompare)||
               !string.Equals(Path.GetFullPath(ctx.Folder),Path.Combine(game,"mods",Mod),PathCompare)||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder,Path.Combine(game,"mods",Fixture),Path.Combine(game,"mods",Fixture,"leveldata")}.All(Plain)||
               !VerifiedAssets(game,run)||!Sha(Path.Combine(run,"client","Meitou.Simulation.dll"),NativeDll)||
               !string.Equals(typeof(ProductionSystem).Assembly.Location,Path.Combine(run,"client","Meitou.Simulation.dll"),PathCompare)||
               !Directory.EnumerateFileSystemEntries(Path.Combine(game,"mods")).Select(Path.GetFileName).Order(StringComparer.Ordinal)
                   .SequenceEqual(new[]{Mod,Fixture}.Order(StringComparer.Ordinal))||
               !Sha(Path.Combine(game,"mods",Fixture,Fixture+".mod"),"96038120A9AD3E7946486292842377BF19BC8715031642C44CC95249EBA53C54")||
               !Sha(Path.Combine(game,"mods",Fixture,"leveldata","leveldata.level"),"7EF192EA09A957018B5148846FBC029F46660C80899031474AA80D98A1D05349")||
               !Sha(Path.Combine(game,"mods",Fixture,"leveldata","zone.44.11.zone"),"9DCC3E00619429314BE2B4204CE800C96793B126E83817288E17669B26AD2180")||
               !NativeMethodsVerified())return;
            var args=Environment.GetCommandLineArgs();int newAt=Array.IndexOf(args,"--new-game");
            if(args.Contains("--server")||!args.Contains("--no-gpu"))return;
            if(cold)
            {
                string slot=Path.Combine(profile,"save","Bridge-QA-DryWarehouseEmpty052");
                int loadAt=Array.IndexOf(args,"--load");
                if(args.Contains("--new-game")||args.Count(x=>x=="--load")!=1||loadAt<0||loadAt+1>=args.Length||
                   !string.Equals(Path.GetFullPath(args[loadAt+1]),slot,PathCompare)||
                   !Plain(Path.Combine(profile,"save"))||!Plain(slot)||
                   !Sha(Path.Combine(slot,"quick.save"),Environment.GetEnvironmentVariable("LEB052_DRY_WAREHOUSE_SAVE_SHA"))||
                   bootstrap&&!Sha(Path.Combine(slot,"quick.save"),"ECC68A2832FDF1453FE0DC40C5B9230A8074BC744285CE069A238A1C6B6B2DA3"))return;
                ctx.AddSystem("leb-dry-warehouse-052-cold-readonly",_=>new ColdWatch(ctx.Log,slot,bootstrap),SystemAnchor.End);
                return;
            }
            if(args.Count(x=>x=="--new-game")!=1||newAt<0||newAt+1>=args.Length||args[newAt+1]!="LEB QA Dry Warehouse Scout"||
               args.Contains("--load")||
               Directory.Exists(Path.Combine(profile,"save"))&&Directory.EnumerateFileSystemEntries(Path.Combine(profile,"save")).Any())return;            ctx.AddSystem("leb-dry-warehouse-052-observe-only",_=>new Watch(ctx.Log,register),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("WAREHOUSE052 refused isolation: "+ex.GetType().Name);}
    }
    // Offline canary uses the real stock World.RunTick and the same production scheduling entry;
    // no native scene, actor, item, registration or game executable is introduced.
    public static bool VerifyEntranceDispatch()
    {
        var markers=new List<string>();
        var watch=new Watch(markers.Add,false);
        using var w=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[watch]);
        w.TellReady(false);
        w.RunTick(publish:false,views:false);
        return markers.Count(x=>x.StartsWith("WAREHOUSE052 ARMED ",StringComparison.Ordinal))==1&&
            markers.Count(x=>x.StartsWith("WAREHOUSE052 ENTRANCE ",StringComparison.Ordinal))==1&&
            markers.Any(x=>x.Contains("\"population\":false",StringComparison.Ordinal))&&
            markers.All(x=>!x.StartsWith("WAREHOUSE052 REGISTER ",StringComparison.Ordinal))&&w.Machines.Version==0;
    }
    // Native empty cut deliberately distinguishes absent INVENTORY_STATE (stock writes remove it)
    // from a containing record of zero items; neither can imply the runtime grid exists.
    public sealed record ColdDisk(bool ExactPlacement,bool ExactOwner,string? BuildingState,string? InventoryState,int InventoryRecords,int Items);
    public static bool EmptyDiskCut(ColdDisk disk)=>disk.ExactPlacement&&disk.ExactOwner&&disk.BuildingState is {Length:>0}&&
        disk.InventoryRecords is >=0 and <=1&&disk.Items==0&&(disk.InventoryRecords==0)==(disk.InventoryState is null);
    // Fail closed on any inventory record in this exact known-empty reconstruction experiment.
    // A nonempty save needs an independently witnessed genuine physical cargo receipt and a separately reviewed restorer path.
    public static bool BootstrapEmptyAllowed(ColdDisk disk)=>EmptyDiskCut(disk)&&
        disk.BuildingState=="18205540-LEBDryWarehouse052QA-INGAME-State"&&disk.InventoryRecords==0&&disk.InventoryState is null;    public static ColdDisk ReadColdDisk(string slot)
    {
        if(!Plain(slot)||!Plain(Path.GetDirectoryName(slot)!)||!Sha(Path.Combine(slot,"quick.save"),
            Environment.GetEnvironmentVariable("LEB052_DRY_WAREHOUSE_SAVE_SHA")))
            throw new InvalidDataException("Unsealed QA slot.");
        var zone=SaveGame.Load(slot).Zones.Values.SingleOrDefault(x=>x.Coordinate.ToString()=="44.11");
        if(zone?.BuildingList?.Instances.Where(x=>x.Id=="18205540-LEBDryWarehouse052QA-INGAME"&&
            x.Target=="2940-gamedata.base"&&Math.Abs(x.Position.X-56500)<.1f&&Math.Abs(x.Position.Z+93965)<.1f).Take(2).ToArray() is not [var placed])
            return new(false,false,null,null,0,0);
        var state=zone.File.Records.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding&&placed.States.Contains(x.StringId)).Take(2).ToArray();
        if(state is not [var building])return new(true,false,null,null,0,0);
        var owners=new[]{building.Strings.GetValueOrDefault("owner faction ID"),building.Strings.GetValueOrDefault("owner faction ID0")}
            .Where(x=>!string.IsNullOrWhiteSpace(x)).ToArray();
        bool owner=owners.Length>0&&owners.All(x=>x==Owner);
        var inventories=zone.File.Records.Where(x=>x.RecordType==FcsRecordType.InventoryState&&placed.States.Contains(x.StringId)).Take(2).ToArray();
        int count=inventories.Length==1?SaveInventory.Read(zone.File,inventories[0]).Sum(x=>x.Quantity):0;
        return new(true,owner,building.StringId,inventories.Length==1?inventories[0].StringId:null,inventories.Length,count);
    }

    sealed class ColdWatch(Action<string> log,string slot,bool bootstrap):ITickSystem,IWorldReady
    {
        bool enabled,done,diskOk;long start;
        readonly NativeAbsenceWindow absence=new();
        long bootAt=-1;Machine? bootMachine;ColdDisk? verifiedDisk;
        void Note(string code,object v)=>log("WAREHOUSECOLD052 "+code+" "+JsonSerializer.Serialize(v));
        public void Ready(World w,bool fromSave)
        {
            enabled=fromSave&&w.Start.SaveFolder is {} path&&
                string.Equals(Path.GetFullPath(path),slot,PathCompare)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            start=w.Tick;
            if(!enabled){Note("END",new{w.Tick,pass=false,outcome="cold-start-scope-refused",registered=false});return;}
            var disk=ReadColdDisk(slot);verifiedDisk=disk;diskOk=EmptyDiskCut(disk)&&(!bootstrap||BootstrapEmptyAllowed(disk));
            Note("DISK",new{w.Tick,storage=Store,owner=Owner,disk,pass=diskOk});
            if(!diskOk){done=true;Note("END",new{w.Tick,pass=false,outcome="disk-empty-cut-refused",registered=false});}
        }
        public void SlowWorld(World w)
        {
            if(!enabled||done||!diskOk)return;
            if(w.Tick-start>1800){done=true;Note("END",new{w.Tick,pass=false,outcome="native-cold-grid-not-present",registered=false});return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ProductionSystem>() is not {} production||
               p.Sites.Where(x=>x.InstanceId==Town&&x.Town.Id==TownRecord).Take(2).ToArray() is not [var town]||
               p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=Owner||owner==w.Player.Faction||
               town.Buildings.Where(x=>x.Key==Store).Take(2).ToArray() is not [var store]||store.BuildingId!="2940-gamedata.base"||
               store.IsShop||store.CanHouse||store.HasInterior||w.Fixtures.IsDestroyed(store)||
               p.LevelOwnerOf(store,owner)!=owner||p.Sites.SelectMany(t=>t.Buildings).Count(b=>b.Key==Store)!=1)return;
            var z=WorldLayout.ZoneOf(store.Position.X,store.Position.Z);
            if(w.ActiveZones?.Contains(z)!=true||w.LoadedZones?.Contains(z)!=true||w.Walkability.AwaitsMesh(store.Position.X,store.Position.Z))return;
            var aliases=w.Fixtures.All.Where(x=>x.Id==Store||x.Building==Store||
                x.RecordId==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4).Take(2).ToArray();
            if(aliases.Length>0){done=true;Note("END",new{w.Tick,pass=false,outcome="alternate-native-fixture-present",registered=false});return;}
            var m=ProductionSystem.TownWorkOf(w,store); // READONLY never calls a constructor.
            if(bootstrap)
            {
                if(verifiedDisk is not {} saved||!BootstrapEmptyAllowed(saved))
                {done=true;Note("END",new{w.Tick,pass=false,outcome="nonempty-or-unverified-disk-bootstrap-refused",registered=false});return;}
                var sameRecordMachines=w.Machines.All.Where(x=>x.Site=="townwork:"+Store||
                    x.Data.Id==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4).Take(2).ToArray();
                if(bootAt<0&&m is null)
                {
                    if(sameRecordMachines.Length!=0){done=true;Note("END",new{w.Tick,pass=false,outcome="alternate-machine-bootstrap-refused",registered=false});return;}
                    bool ready=absence.Sample(w.Tick);
                    if(absence.First==w.Tick||ready)Note("ABSENCE",new{w.Tick,storage=Store,owner=Owner,firstTick=absence.First,physicalAliases=0,machineAliases=0,diskEmpty=true});
                    if(!ready)return;
                    bootAt=w.Tick;m=bootMachine=production.TownWork(w,store,owner);
                    Note("BOOTSTRAP",new{w.Tick,storage=Store,owner=Owner,kind="exact-empty-native-reconstruction-only"});
                    if(m is null||!ReferenceEquals(ProductionSystem.TownWorkOf(w,store),m)||
                       w.Fixtures.All.Any(x=>x.Id==Store||x.Building==Store||x.RecordId==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4))
                    {done=true;Note("END",new{w.Tick,pass=false,outcome="bootstrap-alias-or-null",registered=true});return;}
                    return;
                }
                if(bootAt>=0&&(!ReferenceEquals(m,bootMachine)||w.Tick-bootAt<15))
                {
                    if(!ReferenceEquals(m,bootMachine)){done=true;Note("END",new{w.Tick,pass=false,outcome="bootstrap-machine-replaced",registered=true});}
                    return;
                }
            }
            if(m is null)return;            bool valid=m is {Site:"townwork:"+Store,Data.Id:"2940-gamedata.base",Storage:{Width:6,Height:3,Items.Count:0},
                   Inputs:[],Output:null,Operators:0}&&
                production.OwnTownMachineOf(w,Store,owner)==m.Site&&production.OwnTownMachineOf(w,Store,owner+1)==null&&
                w.Machines.All.Count(x=>x.Site==m.Site)==1&&Serialized!.Invoke(null,[m.Storage]) is IEnumerable rows&&!rows.Cast<object>().Any();
            if(bootstrap)valid=valid&&ReferenceEquals(m,ProductionSystem.TownWorkOf(w,store))&&
                w.Machines.All.Count(x=>x.Site==m.Site||x.Data.Id==store.BuildingId&&Vector3.Distance(x.Position,store.Position)<=4)==1;
            Note("GRID",new{w.Tick,storage=Store,owner=Owner,registered=bootAt>=0,logicalMachine=m.Site,units=m.Storage?.Items.Count,aliases=aliases.Length,valid});
            done=true;Note("END",new{w.Tick,pass=valid,outcome=valid?(bootstrap?(bootAt>=0?"explicit-empty-native-bootstrap-only":"native-existing-empty-grid-idempotent"):"native-cold-empty-grid-present"):"native-cold-grid-invalid",registered=bootAt>=0});
        }
    }
    public sealed class NativeAbsenceWindow
    {
        public long First{get;private set;}=-1;
        long last=-1;
        public bool Sample(long tick)
        {
            if(last<0||tick!=last+1)First=tick;
            last=tick;
            return tick-First>=30;
        }
    }
    sealed class Watch(Action<string> log,bool register):ITickSystem,IWorldReady
    {
        bool enabled,done,didRegister;
        long start,nextGate;
        string? lastGate;
        int gateNotes;
        readonly NativeAbsenceWindow absence=new();
        long registeredAt=-1;
        Machine? registeredMachine;
        void Note(string code,object v)=>log("WAREHOUSE052 "+code+" "+JsonSerializer.Serialize(v));
        void End(World w,string outcome,bool pass=false){done=true;Note("END",new{w.Tick,outcome,pass,ordersIssued=0,transfers=0,stockStaged=0,didRegister});}
        public void Ready(World w,bool fromSave)
        {
            enabled=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            start=w.Tick;
            if(enabled)Note("ARMED",new{w.Tick,town=Town,owner=Owner,donor=Donor,target=Target,storage=Store,registerOnly=register});
            else Note("READY_REFUSED",new{w.Tick,fromSave,hasSaveFolder=!string.IsNullOrEmpty(w.Start.SaveFolder),server=w.Settings.Server is not null,seats=w.Players.Seats.Count});
        }
        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            Entrance(w);
            if(w.Tick-start>1800){End(w,"no-qualified-native-warehouse");return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               w.SystemOf<ProductionSystem>() is not {} production||w.SystemOf<AiSystem>() is not {} ai||
               p.Sites.Where(t=>t.InstanceId==Town&&t.Town.Id==TownRecord).Take(2).ToArray() is not [var site]||
               p.FactionOfSite(site.Index) is not (>=0 and var owner)||p.FactionId(owner)!=Owner||owner==w.Player.Faction||
               site.Buildings.Where(x=>x.Key==Donor).Take(2).ToArray() is not [var source]||
               site.Buildings.Where(x=>x.Key==Target).Take(2).ToArray() is not [var target]||
               site.Buildings.Where(x=>x.Key==Store).Take(2).ToArray() is not [var storage]||
               new[]{source,target,storage}.Any(b=>b.IsShop||p.LevelOwnerOf(b,owner)!=owner||w.Fixtures.IsDestroyed(b))||
               storage.BuildingId!="2940-gamedata.base"||storage.CanHouse||storage.HasInterior||
               p.Sites.SelectMany(t=>t.Buildings).Count(b=>b.Key==Store)!=1)return;
            bool Loaded(TownBuilding x)
            {
                var q=x.Position;var z=WorldLayout.ZoneOf(q.X,q.Z);
                return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(q.X,q.Z);
            }
            if(!new[]{source,target,storage}.All(Loaded))return;
            var mine=ProductionSystem.TownWorkOf(w,source);var mill=ProductionSystem.TownWorkOf(w,target);
            if(mine is not {Site:"townwork:"+Donor,Data.Id:"2073-gamedata.base",Output:{Recipe.Item:"1515-gamedata.base",Count:0}}||
               mill is not {Site:"townwork:"+Target,Data.Id:"1863-gamedata.base",Inputs:[{Count:0,Level:0,StrayCount:0,Rate:2}],Output:{Recipe.Item:"580-gamedata.base",Count:0},Operators:0})return;
            if(w.Squads.All.Where(s=>s.TemplateId==Squad&&s.Town==site.Index&&s.Faction==owner&&s.Shop is null&&s.Ai?.Contract is null)
                   .Take(2).ToArray() is not [var team]||team.Members.Take(2).ToArray() is not [var actor]||
               !w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not
               {IsPlayer:false,RecordId:Actor,Age:>=.9f,SlaveState:0,SlaveOwner:<0,IsImprisoned:false,InCombat:false,Fleeing:false,
                   Medical:{Dead:false,Incapacitated:false}} c||
               c.NpcClass.ToString()!="Civilian"||c.Faction!=owner||c.SquadId!=team.Id||c.OrderQueue.Count!=0)return;
            var aliases=w.Fixtures.All.Where(x=>(x.Id==Store||x.Building==Store)&&x.Contents is not null).Take(2).ToArray();
            if(aliases.Length>1){End(w,"ambiguous-native-container-aliases");return;}
            var fixture=aliases.SingleOrDefault();
            if(fixture is not null&&(fixture.Owner!=owner||fixture.RecordId!=storage.BuildingId||
                Vector3.Distance(fixture.Position,storage.Position)>1))
            {End(w,"wrong-native-container-owner-record-location");return;}
            var m=ProductionSystem.TownWorkOf(w,storage);
            // Stock native storage is usually a container fixture, not a town machine. Never
            // materialize a second independent grid when an actual authoritative fixture exists.
            var physicalAliases=w.Fixtures.All.Where(x=>x.Id==Store||x.Building==Store||
                x.RecordId==storage.BuildingId&&Vector3.Distance(x.Position,storage.Position)<=4).Take(2).ToArray();
            if(register)
            {
                if(physicalAliases.Length!=0){End(w,"registration-physical-alias-present");return;}
                if(!didRegister)
                {
                    if(m is not null||w.Machines.All.Any(x=>x.Site=="townwork:"+Store||x.Data.Id==storage.BuildingId&&Vector3.Distance(x.Position,storage.Position)<=4))
                    {End(w,"registration-machine-already-present");return;}
                    bool ready=absence.Sample(w.Tick);
                    if(absence.First==w.Tick||ready)
                        Note("ABSENCE",new{w.Tick,storage=Store,owner=Owner,physicalAliases=0,machineAliases=0,firstTick=absence.First});
                    if(!ready)return;
                    didRegister=true;registeredAt=w.Tick;
                    m=registeredMachine=production.TownWork(w,storage,owner);
                    Note("REGISTER",new{w.Tick,storage=Store,kind="native-empty-grid-constructor-only"});
                    if(m is null||!ReferenceEquals(ProductionSystem.TownWorkOf(w,storage),m)||
                       w.Fixtures.All.Any(x=>x.Id==Store||x.Building==Store||
                           x.RecordId==storage.BuildingId&&Vector3.Distance(x.Position,storage.Position)<=4))
                    {End(w,"registration-native-alias-created-or-absent");return;}
                }
                else if(!ReferenceEquals(m,registeredMachine)){End(w,"registration-native-machine-replaced");return;}
            }
            if(m is not null&&(m.Site!="townwork:"+Store||m.Data.Id!="2940-gamedata.base"||m.Output is not null||
                m.Inputs.Length!=0||m.Operators!=0||m.Storage is null||production.OwnTownMachineOf(w,Store,owner)!=m.Site||
                production.OwnTownMachineOf(w,Store,owner+1)!=null||w.Machines.All.Count(x=>x.Site==m.Site)!=1||
                !m.Data.Accepts("580-gamedata.base",FcsRecordType.Item)))
            {End(w,"wrong-native-storage-machine");return;}
            if(m?.Storage is {} machineGrid&&fixture?.Contents is {} fixtureGrid&&!ReferenceEquals(machineGrid,fixtureGrid))
            {End(w,"distinct-storage-alias-grids");return;}
            var grid=fixture?.Contents??m?.Storage;
            if(grid is null)return;
            if(grid.Width!=6||grid.Height!=3||grid.Items.Count!=0)
            {End(w,"storage-not-virgin-or-wrong-grid");return;}
            if(fixture is not null)
            {
                if(ContainerSave.Write(grid) is not null){End(w,"native-container-serialized-grid-not-empty");return;}
            }
            else if(Serialized!.Invoke(null,[grid]) is not IEnumerable items||items.Cast<object>().Any())
            {End(w,"native-machine-serialized-grid-not-empty");return;}
            if(register&&w.Tick-registeredAt<15)return;
            var origin=w.Characters.Next[slot];
            if(Marker!.Invoke(ai,[w,storage,origin.Position]) is not Vector3 marker||!Finite(marker))return;
            var floor=w.Walkability.FloorNear(marker.X,marker.Z,marker.Y,8);
            bool exterior=floor is {} f&&Finite(f)&&w.Walkability.InteriorNear(f,4)==null&&
                w.Walkability.IsOnSurface(f.X,f.Z,f.Y)&&!w.Walkability.AwaitsMesh(f.X,f.Z)&&Vector3.Distance(f,marker)<=8;
            bool prospective=false;
            if(exterior&&floor is {} q)
            {
                var copied=origin;copied.Position=q;copied.Velocity=Vector3.Zero;copied.Task=(byte)CharacterTask.Idle;
                prospective=Contact!.Invoke(ai,[w,copied,storage]) is true;
            }
            Note("GRID",new{w.Tick,storage=Store,owner=Owner,nativeOwner=owner,grid.Width,grid.Height,units=grid.Items.Count,
                serializedUnits=0,gridKind=fixture is null?"town-machine":"container-fixture",fixtureAlias=fixture?.Id,machineAlias=m?.Site,didRegister,quarry=mine.Output!.Count,refinery=mill.Output!.Count,raw=mill.Inputs[0].Count});
            bool actualContact=origin.Task is (byte)CharacterTask.Idle or (byte)CharacterTask.Rest&&
                Finite(origin.Position)&&w.Walkability.InteriorNear(origin.Position,4)==null&&
                w.Walkability.IsOnSurface(origin.Position.X,origin.Position.Z,origin.Position.Y)&&
                Contact!.Invoke(ai,[w,origin,storage]) is true;
            Note("GEOMETRY",new{w.Tick,actor=actor.ToString(),storage=Store,origin=Point(origin.Position),marker=Point(marker),floor=Point(floor),exterior,
                prospectiveContact=prospective,actualContact,routeProved=false});
            End(w,exterior&&prospective?(register?"native-explicit-empty-town-machine-registration-only":"native-empty-grid-and-prospective-contact-only"):"native-warehouse-contact-refused",exterior&&prospective);
        }
        private void Entrance(World w)
        {
            if(w.Tick<nextGate||gateNotes>=24)return;
            nextGate=w.Tick+15;
            var p=w.SystemOf<PopulationSystem>()?.Data;
            var sites=p?.Sites.Where(x=>x.InstanceId==Town).Take(2).ToArray()??[];
            var site=sites.Length==1?sites[0]:null;
            int owner=site is null||p is null?-1:p.FactionOfSite(site.Index);
            var building=site?.Buildings.Where(x=>x.Key==Store).Take(2).ToArray()??[];
            var b=building.Length==1?building[0]:null;
            var found=new[]{Donor,Target,Store}.Select(key=>
            {
                var matches=site?.Buildings.Where(x=>x.Key==key).Take(2).ToArray()??[];
                var exact=matches.Length==1?matches[0]:null;
                var m=exact is null?null:ProductionSystem.TownWorkOf(w,exact);
                var pos=exact?.Position;
                var z=pos.HasValue?WorldLayout.ZoneOf(pos.Value.X,pos.Value.Z):default;
                return new{key,count=matches.Length,record=exact?.BuildingId,declaredOwner=exact?.OwnerFactionId,
                    levelOwner=exact is null||p is null||owner<0?(int?)null:p.LevelOwnerOf(exact,owner),
                    shop=exact?.IsShop,house=exact?.CanHouse,interior=exact?.HasInterior,
                    destroyed=exact is null?(bool?)null:w.Fixtures.IsDestroyed(exact),
                    active=pos.HasValue&&w.ActiveZones?.Contains(z)==true,loaded=pos.HasValue&&w.LoadedZones?.Contains(z)==true,
                    awaits=pos.HasValue&&w.Walkability.AwaitsMesh(pos.Value.X,pos.Value.Z),
                    machine=m?.Site,machineRecord=m?.Data.Id,grid=m?.Storage is not null,
                    stock=m?.Output?.Count,input=m?.Inputs.FirstOrDefault()?.Count,operators=m?.Operators};
            }).ToArray();
            var aliases=w.Fixtures.All.Where(x=>x.Id==Store||x.Building==Store||
                b is not null&&x.RecordId==b.BuildingId&&Vector3.Distance(x.Position,b.Position)<=4)
                .Take(8).Select(x=>new{x.Id,x.Building,x.RecordId,x.Owner,kind=x.Kind.ToString(),grid=x.Contents is not null,
                    width=x.Contents?.Width,height=x.Contents?.Height,units=x.Contents?.Items.Count}).ToArray();
            var teams=site is null?[]:w.Squads.All.Where(x=>x.TemplateId==Squad&&x.Town==site.Index).Take(2).ToArray();
            var members=teams.Length==1?teams[0].Members.Take(2).ToArray():[];
            CharacterCold? cold=null;object? position=null;
            if(members.Length==1&&w.Characters.TryResolveNext(members[0],out int slot))
            {cold=w.Characters.Cold(slot);position=Point(w.Characters.Next[slot].Position);}
            var state=new{population=p is not null,production=w.SystemOf<ProductionSystem>() is not null,
                ai=w.SystemOf<AiSystem>() is not null,siteCount=sites.Length,townRecord=site?.Town.Id,
                ownerIndex=owner,owner=owner>=0?p?.FactionId(owner):null,playerFaction=w.Player.Faction,
                found,aliases,teams=teams.Length,members=members.Length,record=cold?.RecordId,
                player=cold?.IsPlayer,combat=cold?.InCombat,flee=cold?.Fleeing,dead=cold?.Medical?.Dead,
                incap=cold?.Medical?.Incapacitated,orders=cold?.OrderQueue.Count};
            string key=JsonSerializer.Serialize(state);
            if(key==lastGate)return;
            lastGate=key;gateNotes++;
            Note("ENTRANCE",new{w.Tick,state,actorPosition=position,storagePosition=Point(b?.Position),readOnly=true});
        }        static bool Finite(Vector3 q)=>float.IsFinite(q.X)&&float.IsFinite(q.Y)&&float.IsFinite(q.Z);
        static object? Point(Vector3? q)=>q is {} p&&Finite(p)?new{p.X,p.Y,p.Z}:null;
    }
}