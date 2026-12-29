using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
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

namespace LebProducerDiscovery052;
public sealed class HolyFarmWitness : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_HOLYVOL_WATER_"+k);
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
    const string Town="7-Newwworld-INGAME", TownRecord="18024-Newwworld.mod", Owner="1083-gamedata.base";
    const string Donor="24.25:2948-Newwworld-INGAME", Target="24.25:2745-Newwworld-INGAME", Water="1914-gamedata.base";
    const string StartHash="F1362A320A309EBD0D9DCB7F9B2E4B10AF35C7F81ED781F491638E06F2DFF1CC";
    const string StartDir="LEBTownProducerCustody052QA", WitnessDir="LEBHolyFarmWater052QA";
    public void Initialize(ModContext ctx)
    {
        if(Env("ROUTE")!="EXACT-NATIVE-VOLUNTEER-PLAN-ONLY")return;
        if(Env("OPT")!="EXACT-HOLYFARM-AUTHORED-WATER-READ-ONLY"||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} game||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} profile)return;
        try
        {
            string? detail=Environment.GetEnvironmentVariable("LEB052_HOLYVOL_MARKER_DETAIL");
            bool markerDetail=detail=="EXACT-ENDPOINT-READ-ONLY";
            if(detail is not null&&!markerDetail)return;
            if(markerDetail)
            {
                var args=Environment.GetCommandLineArgs();
                if(!args.Contains("--no-gpu")||args.Contains("--load")||args.Contains("--server")||
                   args.Count(x=>x=="--new-game")!=1||Array.IndexOf(args,"--new-game")+1>=args.Length||
                   args[Array.IndexOf(args,"--new-game")+1]!="LEB QA Holy Farm Scout")return;
            }
            if(!Path.IsPathFullyQualified(game)||!Path.IsPathFullyQualified(profile)||
               Path.GetDirectoryName(profile) is not {} run||Path.GetDirectoryName(run)!=Lab||
               !Regex.IsMatch(Path.GetFileName(run),markerDetail?@"^HolyFarmMarker052-Run-[0-9]{8}-[0-9]{9}$":@"^HolyFarmVolunteer052-Run-[0-9]{8}-[0-9]{9}$")||
               Path.GetFileName(profile)!="profile"||game!=Path.Combine(run,"game")||
               !new[]{run,profile,game}.All(Plain)||!VerifiedAssets(game,run))return;
            string save=Path.Combine(profile,"save");
            if(Directory.Exists(save)||File.Exists(save))return;
            string mods=Path.Combine(game,"mods"),start=Path.Combine(mods,StartDir),observer=Path.Combine(mods,WitnessDir);
            if(!new[]{mods,start,observer}.All(Plain)||
               !Directory.EnumerateFileSystemEntries(mods).Select(Path.GetFileName).OrderBy(x=>x,StringComparer.Ordinal)
                    .SequenceEqual(new[]{WitnessDir,StartDir})||
               Directory.EnumerateFileSystemEntries(start).Count()!=1||
               !Sha(Path.Combine(start,StartDir+".mod"),StartHash))return;
            ctx.AddSystem("leb-holyfarm-water-read",_=>new Witness(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {ctx.Log("HOLYVOL_WATER052_REFUSED exact offline D profile guard");}
    }
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    static bool Mesh(World w,Vector3 p)
    {
        if(!Finite(p))return false;
        var zone=WorldLayout.ZoneOf(p.X,p.Z);
        return zone.ToString()=="24.25"&&w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
               w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(p.X,p.Z);
    }
    static bool Stand(World w,Vector3 p)=>
        Mesh(w,p)&&string.IsNullOrEmpty(w.Walkability.InteriorNear(p,1))&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&
        w.Walkability.TryStand(p.X,p.Z,p.Y,out var floor)&&MathF.Abs(floor-p.Y)<=1;
    sealed class Witness(Action<string> log):IWorldReady
    {
        bool enabled;
        VolunteerNative? candidate;
        long next,first=-1;
        string why="not-observed";
        public void Ready(World w,bool fromSave)
        {
            enabled=!fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&string.IsNullOrEmpty(w.Start.SaveFolder);
            if(enabled)
            {
                log("HOLYVOL_WATER052_ARMED freshAuthoredStartRequired=True readOnly=True");
                if(Environment.GetEnvironmentVariable("LEB052_HOLYVOL_MARKER_DETAIL")=="EXACT-ENDPOINT-READ-ONLY")
                    log("HOLYVOL_MARKER052_ARMED strictOriginalRouteGate=True readOnly=True");
            }
        }
        void Wait(World w,string reason)
        {
            if(reason!=why||w.Tick%900<150)log($"HOLYVOL_WATER052_WAIT tick={w.Tick} reason={reason} readOnly=True");
            why=reason;
            candidate?.Reset(w.Tick,reason);
        }
        public void SlowWorld(World w)
        {
            if(!enabled||w.Tick<next)return;
            next=w.Tick+30;
            if(w.Tick>18000){candidate?.Finish(w.Tick);enabled=false;log($"HOLYVOL_WATER052_END reason={why} firstReady={first} transfer=False readOnly=True");return;}
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.IsNullOrEmpty(w.Start.SaveFolder)||
               w.Players.Seats[0].Selection.Take(2).ToArray() is not [var viewer]||!w.Characters.TryResolveNext(viewer,out int vi)||
               w.Characters.Cold(vi) is not {IsPlayer:true,RecordId:"1534418-rebirth.mod",Medical:{Dead:false},InCombat:false}||
               !Stand(w,w.Characters.Next[vi].Position))
            {Wait(w,"sole-authored-start-observer-not-on-native-outdoor-mesh");return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(s=>s.InstanceId==Town&&s.Town.Id==TownRecord).Take(2).ToArray() is not [var town]||
               p.FactionOfSite(town.Index) is not (>=0 and var faction)||p.FactionId(faction)!=Owner||faction==w.Player.Faction||
               town.Buildings.Where(x=>x.Key==Donor&&x.BuildingId=="1921-gamedata.base").Take(2).ToArray() is not [var well]||
               town.Buildings.Where(x=>x.Key==Target&&x.BuildingId=="40548-small_changes_otto.mod").Take(2).ToArray() is not [var farm]||
               p.LevelOwnerOf(well,faction)!=faction||p.LevelOwnerOf(farm,faction)!=faction||well.IsShop||farm.IsShop||
               w.Fixtures.IsDestroyed(well)||w.Fixtures.IsDestroyed(farm)||!Mesh(w,well.Position)||!Mesh(w,farm.Position)||
               ProductionSystem.TownWorkOf(w,well) is not {Site:"townwork:"+Donor,Output:{} product} a||
               ProductionSystem.TownWorkOf(w,farm) is not {Site:"townwork:"+Target,Farm:not null,Output:{} outCrop} b||
               ReferenceEquals(a,b)||product.Recipe.Item!=Water||outCrop.Recipe.Item!="1913-gamedata.base")
            {Wait(w,"exact-owned-authored-live-machines-or-water-recipe-missing");return;}
            var slots=b.Inputs.Select((x,i)=>(Slot:x,Index:i)).Where(x=>x.Slot.Item==product.Recipe.Item).Take(2).ToArray();
            if(slots is not [var section]||section.Index!=0||!section.Slot.Takes(Water)||!float.IsFinite(section.Slot.Rate)||section.Slot.Rate<=0)
            {Wait(w,"exact-unique-farm-water-section-missing-or-ambiguous");return;}
            var discovery=NativeRead.Observe(w,new(Town,Owner,a.Site,b.Site),Donor,Target);
            if(first<0)first=w.Tick;
            var rows=w.Squads.All.Where(s=>s.Town==town.Index&&s.Faction==faction&&s.Shop is null)
                .SelectMany(s=>s.Members).Distinct().Where(x=>w.Characters.TryResolveNext(x,out int i)&&
                  w.Characters.IsAlive(x)&&w.Characters.Cold(i) is {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,
                  IsImprisoned:false,InCombat:false,Medical:{Dead:false,Incapacitated:false}} c&&c.Faction==faction)
                .Take(65).ToArray();
            var exact=rows.Where(x=>w.Characters.TryResolveNext(x,out int i)&&w.Characters.Cold(i) is
                {Operating:true,Ai:{Step:TaskType.OperateMachinery,WorkOperate:{} post}}&&ReferenceEquals(post,farm)&&
                Stand(w,w.Characters.Next[i].Position)).Select(x=>x.ToString()).ToArray();
            var input=section.Slot;
            why=discovery is null?"physical-output-unavailable-or-discovery-fenced":"physical-water-and-unique-native-recipient-observed";
            log("HOLYVOL_WATER052_SAMPLE "+JsonSerializer.Serialize(new{tick=w.Tick,well=Donor,farm=Target,water=Water,wellUnits=product.Count,
                slot=section.Index,input.Count,input.Level,input.Rate,input.FillRoom,inFillOrder=b.FillOrder.Any(q=>ReferenceEquals(q,input)),
                outputUnits=outCrop.Count,wet=w.Weather?.At(farm.Position.X,farm.Position.Z)?.Wetness,
                freeOwnerResidentsCapped=rows.Length,operators=b.Operators,witnessedFreeOwnersAtExactWork=exact,
                discovery=discovery is not null,partial=input.Level>0,dryWriterAuthorized=false,readOnly=true,transfer=false}));
            if(discovery is null){candidate?.Reset(w.Tick,"discovery-no-longer-bound");return;}
            candidate??=new VolunteerNative(log);
            if(candidate.Observe(w,p,town,faction,well,farm,discovery)){
                candidate.Dispose();enabled=false;
                log("HOLYVOL_WATER052_END reason=volunteer-diagnostic-terminal discovery=True transfer=False readOnly=True");
            }
        }
    }
}
