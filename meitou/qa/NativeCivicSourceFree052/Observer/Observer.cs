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
using Meitou.Data.Gameplay;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa.CivicSourceFree;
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
    const string Mod="LEBCivicSourceFreeObserve052QA",Fixture="LEBCivicSourceFree052QA",Town="18205700-LEBCivicSourceFree052QA-INGAME",TownRecord="18205701-LEBCivicSourceFree052QA.mod",Owner="18205702-LEBCivicSourceFree052QA.mod",Site="44.11:18205703-LEBCivicSourceFree052QA-INGAME",Home="44.11:18205707-LEBCivicSourceFree052QA-INGAME",Actor="18205704-LEBCivicSourceFree052QA.mod",Squad="18205705-LEBCivicSourceFree052QA.mod",Role="18205706-LEBCivicSourceFree052QA.mod";
    const string NativeDll="3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4";
    delegate Vector3 MarkerFn(AiSystem ai,World w,TownBuilding b,Vector3 from);
    delegate bool AtWorkFn(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? Bind<T>(string name,Type result,params Type[] args) where T:Delegate{var m=typeof(AiSystem).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic,null,args,null);if(m is null||m.DeclaringType!=typeof(AiSystem)||m.ReturnType!=result)return null;try{return m.CreateDelegate<T>();}catch(ArgumentException){return null;}catch(MethodAccessException){return null;}}
    static readonly MarkerFn? Marker=Bind<MarkerFn>("WorkMarker",typeof(Vector3),typeof(World),typeof(TownBuilding),typeof(Vector3));
    static readonly AtWorkFn? Contact=Bind<AtWorkFn>("AtWorkplace",typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    public static bool NativeMethodsVerified()=>Marker is not null&&Contact is not null;
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_CIVIC_SOURCEFREE")!="READONLY-EMPTY"||Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||!Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return;
        try{
            var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));var game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||!Regex.IsMatch(Path.GetFileName(run),@"\ACivicSourceFree052-Run-[0-9]{8}-[0-9]{9}\z")||!string.Equals(profile,Path.Combine(run,"profile"),PathCompare)||!string.Equals(game,Path.Combine(run,"game"),PathCompare)||!NativeMethodsVerified())return;
            var mods=Path.Combine(game,"mods");var data=Path.Combine(mods,Fixture);var code=Path.Combine(mods,Mod);var level=Path.Combine(data,"leveldata");var engine=Path.Combine(run,"client","Meitou.Simulation.dll");
            if(!new[]{run,profile,game,mods,data,code,level}.All(Plain)||!string.Equals(Path.GetFullPath(ctx.Folder),code,PathCompare)||!Directory.EnumerateFileSystemEntries(mods).Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(new[]{Mod,Fixture}.Order(StringComparer.Ordinal))||!VerifiedAssets(game,run)||!Sha(engine,NativeDll)||!string.Equals(typeof(ProductionSystem).Assembly.Location,engine,PathCompare)||
               !Sha(Path.Combine(data,Fixture+".mod"),"451F6A74A4EE3DE954BB68FA8F9149BA19AE49A8BA65EB19C53D6CCC9FB69658")||!Sha(Path.Combine(level,"leveldata.level"),"CB5A18148E39676B1EEDFED550C183C1562CECED1DF7011CBB91F02CE494F194")||!Sha(Path.Combine(level,"zone.44.11.zone"),"2B9E2EF4B220B1BC7A9F7DE68A022A15D6CC3D854D23DC0A137EDE580A983D55"))return;
            var args=Environment.GetCommandLineArgs();int newAt=Array.IndexOf(args,"--new-game");if(newAt<0||newAt+1>=args.Length||args[newAt+1]!="LEB QA Source-Free Flour Scout"||args.Count(x=>x=="--new-game")!=1||args.Contains("--load")||args.Contains("--server")||!args.Contains("--no-gpu")||Directory.Exists(Path.Combine(profile,"save"))&&Directory.EnumerateFileSystemEntries(Path.Combine(profile,"save")).Any())return;
            ctx.AddSystem("leb052-civic-sourcefree-readonly",_=>new Watch(ctx.Log),SystemAnchor.End);
        }catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException){ctx.LogError("CIVICFREE052 scope refusal "+ex.GetType().Name);}
    }
    public static bool VerifyDispatch()
    {
        var rows=new List<string>();using var world=new World(new WorldSettings(),new OpenGroundWalkability((_,_)=>0),[new Watch(rows.Add)]);world.TellReady(false);world.RunTick(publish:false,views:false);
        return rows.Count(x=>x.StartsWith("CIVICFREE052 ARMED "))==1&&rows.Count(x=>x.StartsWith("CIVICFREE052 ENTRANCE "))==1&&world.Machines.Version==0;
    }
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static object? Point(Vector3? v)=>v is {} p&&Finite(p)?new{p.X,p.Y,p.Z}:null;
    static bool Surface(World w,Vector3 p){if(!Finite(p))return false;var z=WorldLayout.ZoneOf(p.X,p.Z);return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(p.X,p.Z)&&w.Walkability.InteriorNear(p,4)==null&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&w.Walkability.TryStand(p.X,p.Z,p.Y,out var y)&&MathF.Abs(y-p.Y)<=1;}
    static bool Potential(MachineData? m,string raw)=>m is not null&&(m.Output?.Item==raw||m.IsCrafting||m.IsStorageBuilding&&m.Accepts(raw,FcsRecordType.Item));
    sealed class Watch(Action<string> log):ITickSystem,IWorldReady
    {
        bool enabled,done,gridSeen;long start,next;int samples,actual,sourceFreeSamples;
        void Note(string code,object v)=>log("CIVICFREE052 "+code+" "+JsonSerializer.Serialize(v));
        void End(World w,string outcome,bool exact){done=true;Note("END",new{w.Tick,outcome,emptyNativeSeen=gridSeen,exactContact=exact,samples,actual,sourceFreeSamples,readOnly=true,orders=0,transfers=0,registrations=0,production=false});}
        public void Ready(World w,bool fromSave){enabled=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1;start=w.Tick;if(enabled)Note("ARMED",new{w.Tick,town=Town,site=Site,owner=Owner,readOnly=true});}
        public void SlowWorld(World w)
        {
            if(!enabled||done||w.Tick<next)return;next=w.Tick+300;
            if(w.Tick-start>18000){End(w,gridSeen?"empty-native-grid-no-qualified-natural-contact":"no-native-empty-machine",false);return;}
            var pop=w.SystemOf<PopulationSystem>()?.Data;var ai=w.SystemOf<AiSystem>();var prod=w.SystemOf<ProductionSystem>();
            if(pop is null||ai is null||prod is null||pop.Sites.Where(t=>t.InstanceId==Town&&t.Town.Id==TownRecord).Take(2).ToArray() is not [var town]||pop.FactionOfSite(town.Index) is not (>=0 and var owner)||pop.FactionId(owner)!=Owner||owner==w.Player.Faction||town.Buildings.Where(b=>b.Key==Site&&b.BuildingId=="1930-gamedata.base").Take(2).ToArray() is not [var b]||town.Buildings.Where(b=>b.Key==Home&&b.CanHouse).Take(2).ToArray() is not [var home]||town.Buildings.Count!=2||b.IsShop||b.CanHouse||b.HasInterior||w.Fixtures.IsDestroyed(b)||pop.LevelOwnerOf(b,owner)!=owner||pop.LevelOwnerOf(home,owner)!=owner){Note("ENTRANCE",new{w.Tick,population=pop is not null,townKnown=false});return;}
            var z=WorldLayout.ZoneOf(b.Position.X,b.Position.Z);bool loaded=w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(b.Position.X,b.Position.Z);
            var m=ProductionSystem.TownWorkOf(w,b); // never Ensure or TownWork: absence is an observation.
            var aliases=w.Fixtures.All.Where(f=>f.Id==b.Key||f.Building==b.Key||f.RecordId==b.BuildingId&&Vector3.Distance(f.Position,b.Position)<=4).Select(f=>new{f.Id,f.Building,f.RecordId,contents=f.Contents is not null}).ToArray();
            if(!loaded||m is null){Note("ENTRANCE",new{w.Tick,population=true,townKnown=true,loaded,machine=m?.Site,aliases});return;}
            if(m.Site!="townwork:"+Site||!ReferenceEquals(w.Machines.Find(m.Site),m)||prod.OwnTownMachineOf(w,b.Key,owner)!=m.Site||prod.OwnTownMachineOf(w,b.Key,owner+1)!=null||aliases.Any(x=>x.contents)||m is not {Inputs:[{Count:0,Level:0,StrayCount:0,Rate:10}],Output:{Count:0,Progress:0,Recipe.Item:"1932-gamedata.base"},Operators:0}||m.Inputs[0].Item!="1913-gamedata.base"){End(w,"nonempty-or-wrong-native-machine",false);return;}
            gridSeen=true;var raw=m.Inputs[0].Item;
            var potential=w.Machines.All.Where(other=>!ReferenceEquals(other,m)&&(Potential(other.Data,raw)||other.Craft is not null||other.Storage?.All().Any(i=>i.Record==raw)==true)).Select(other=>other.Site).Take(16).ToArray();
            var fixtureRaw=w.Fixtures.All.Where(f=>f.Contents?.All().Any(i=>i.Record==raw)==true).Select(f=>f.Id).Take(16).ToArray();
            var authored=pop.Sites.Where(t=>pop.FactionOfSite(t.Index)==owner).SelectMany(t=>t.Buildings).Where(o=>o.Key!=b.Key&&!w.Fixtures.IsDestroyed(o)).Where(o=>pop.Db.Find(o.BuildingId) is not {} record||Potential(MachineData.From(pop.Db,record),raw)).Select(o=>o.Key).Take(16).ToArray();
            var dynamic=w.Buildings.All.Where(o=>o.Owner==owner&&!o.Destroyed&&o.Complete).Where(o=>pop.Db.Find(o.Record) is not {} record||Potential(MachineData.From(pop.Db,record),raw)).Select(o=>o.Id).Take(16).ToArray();
            bool sourceFree=potential.Length==0&&fixtureRaw.Length==0&&authored.Length==0&&dynamic.Length==0&&w.GroundItems.Count==0&&w.ItemSlots.Filled==0;
            if(sourceFree)sourceFreeSamples++;
            if(w.Squads.All.Where(s=>s.Town==town.Index&&s.Faction==owner&&s.TemplateId==Squad&&s.Shop is null&&s.Ai?.Contract is null&&s.AssignedWork is null&&ReferenceEquals(s.HomeBuilding,home)&&s.Ai?.Current?.Id==Role).Take(2).ToArray() is not [var team]||team.Members.Take(2).ToArray() is not [var who]||team.Leader!=who||!w.Characters.TryResolveNext(who,out int i)||!w.Characters.IsAlive(who)||w.Characters.Cold(i) is not {RecordId:Actor,IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false}} c||c.NpcClass!=FundamentalType.Civilian||c.Faction!=owner){Note("GRID",new{w.Tick,site=Site,owner=Owner,raw,units=0,output=0,sourceFree,potential,authored,dynamic,fixtureRaw,ground=w.GroundItems.Count,slots=w.ItemSlots.Filled,actorAvailable=false});return;}
            var row=w.Characters.Next[i];var marker=Marker!(ai,w,b,row.Position);Vector3? floor=Finite(marker)?w.Walkability.FloorNear(marker.X,marker.Z,marker.Y,8):null;bool floorOk=floor is {} f&&Surface(w,f)&&Vector3.Distance(f,marker)<=8;
            bool actualContact=floorOk&&floor is {} q&&Surface(w,row.Position)&&row.Task==(byte)CharacterTask.Idle&&row.Velocity.LengthSquared()<=1&&Vector3.Distance(row.Position,q)<=4&&Contact!(ai,w,in row,b)&&!c.InCombat&&!c.Fleeing&&!c.Guarding&&!c.Operating&&c.OrderQueue.Count==0&&c.Jobs.Count==0&&c.Carrying.IsNone&&c.CarriedBy.IsNone;
            samples++;if(actualContact)actual++;
            Note("CENSUS",new{w.Tick,site=Site,owner=Owner,raw,units=0,output=0,sourceFree,potential,authored,dynamic,fixtureRaw,ground=w.GroundItems.Count,slots=w.ItemSlots.Filled,actor=who.ToString(),role=Role,task=((CharacterTask)row.Task).ToString(),position=Point(row.Position),marker=Point(marker),floor=Point(floor),floorOk,actorSurface=Surface(w,row.Position),interior=w.Walkability.InteriorNear(row.Position,4),actualContact,orders=c.OrderQueue.Count,jobs=c.Jobs.Count});
            if(sourceFree&&actualContact)End(w,"empty-native-site-natural-contact-only",true);
        }
    }
}
