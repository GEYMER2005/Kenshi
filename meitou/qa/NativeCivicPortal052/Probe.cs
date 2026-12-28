using Meitou.Simulation.Carrying;
using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Qa;

public sealed class NativeCivicPortal052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052";
    const string Town="155-rebirth-INGAME", Owner="defaultEmpireFactionSID", Silo="1930-gamedata.base";
    const string Home="43.11:10-Newwworld-INGAME", WorkerRecord="54021-rebirth.mod", Wheat="1913-gamedata.base";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_CIVIC_PORTAL_"+k);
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
    static bool VerifiedAssets(string game,string run,Dictionary<string,bool> gates)
    {
        bool Gate(string key,bool value){gates[key]=value;return value;}
        if(!Gate("windows",OperatingSystem.IsWindows()))return false;
        var labGame=Path.Combine(Lab,"game");
        var checkpoint=Path.Combine(Lab,"checkpoint");
        var marker=Path.Combine(checkpoint,"test-file-fingerprints.json");
        var exe=Environment.ProcessPath;
        if(!Gate("plainLabRoot",Plain(Path.GetPathRoot(Lab)!)&&Plain(Lab)&&Plain(labGame)&&Plain(checkpoint))||
           !Gate("ordinaryFingerprintMarker",File.Exists(marker)&&(File.GetAttributes(marker)&FileAttributes.ReparsePoint)==0&&
               new FileInfo(marker).Length is >0 and <=8192)||
           !Gate("exactCopiedClientPath",Plain(Path.Combine(run,"client"))&&exe is not null&&Child(exe,Path.Combine(run,"client"))))return false;
        bool data=Gate("verifiedDataJunction",VerifiedJunction(Path.Combine(game,"data"),Path.Combine(labGame,"data")));
        bool locale=Gate("verifiedLocaleJunction",VerifiedJunction(Path.Combine(game,"locale"),Path.Combine(labGame,"locale")));
        if(!data||!locale)return false;
        using var json=JsonDocument.Parse(File.ReadAllText(marker));
        if(!Gate("fingerprintsJsonObject",json.RootElement.ValueKind==JsonValueKind.Object))return false;
        string? Entry(string key)=>json.RootElement.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
        bool gameData=Gate("physicalDGameDataHash",Sha(Path.Combine(labGame,"data","gamedata.base"),Entry("steamGameData")));
        bool sourceExe=Gate("physicalDBaseExeHash",Sha(Path.Combine(labGame,"kenshi_x64.exe"),Entry("steamExecutable")));
        bool copiedExe=Gate("runCopiedBaseExeHash",Sha(Path.Combine(game,"kenshi_x64.exe"),Entry("steamExecutable")));
        bool client=Gate("runningCopiedClientHash",Sha(exe!,Entry("testClient")));
        return gameData&&sourceExe&&copiedExe&&client;
    }
    public void Initialize(ModContext ctx)
    {
        var gates=new Dictionary<string,bool>(StringComparer.Ordinal);
        bool Gate(string key,bool value){gates[key]=value;return value;}
        void Refuse(string why)=>ctx.Log("CIVIC_PORTAL052 REFUSED "+JsonSerializer.Serialize(new{phase="initialize",why,gates}));
        string? producer=Env("PRODUCER"),actor=Env("ACTOR");
        string? rawProfile=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"),rawGame=Environment.GetEnvironmentVariable("KENSHI_PATH");
        bool opt=Gate("explicitOptIn",Env("OPT")=="OBSERVE-OWNED-OPEN-PORTAL");
        bool slot=Gate("exactProducerSyntax",producer is not null&&Regex.IsMatch(producer,@"^[A-Za-z0-9.:-]{1,150}$"));
        bool actorInput=Gate("exactActorGenerationSyntax",actor is not null&&Regex.IsMatch(actor,@"^[0-9]{1,10}\.[0-9]{1,10}$"));
        bool profileInput=Gate("fullyQualifiedProfile",rawProfile is not null&&Path.IsPathFullyQualified(rawProfile));
        bool gameInput=Gate("fullyQualifiedGame",rawGame is not null&&Path.IsPathFullyQualified(rawGame));
        if(!opt||!slot||!actorInput||!profileInput||!gameInput){Refuse("required-process-environment");return;}
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile!));
            string game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame!));
            string? run=Path.GetDirectoryName(profile);
            if(!Gate("canonicalDRun",run is not null&&string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)&&
                Regex.IsMatch(Path.GetFileName(run),@"^Flour052-Run-[0-9]{8}-[0-9]{9}-(control|active|portal)$")))
            {Refuse("run-path");return;}
            bool profilePath=Gate("exactRunProfile",string.Equals(profile,Path.Combine(run!,"profile"),PathCompare));
            bool gamePath=Gate("exactRunGame",string.Equals(game,Path.Combine(run!,"game"),PathCompare));
            bool modPath=Gate("exactModFolder",string.Equals(Path.GetFullPath(ctx.Folder),Path.Combine(game,"mods","LEBCivicPortal052QA"),PathCompare));
            if(!profilePath||!gamePath||!modPath){Refuse("scope-path");return;}
            if(!Gate("ordinaryRunProfileGameMods",new[]{run!,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)))
            {Refuse("redirected-or-missing-scope");return;}
            if(!VerifiedAssets(game,run!,gates)){Refuse("audited-assets");return;}
            string saveRoot=Path.Combine(profile,"save"),save=Path.Combine(saveRoot,Slot);
            if(!Gate("ordinaryExactSlot",Plain(saveRoot)&&Plain(save))||
               !Gate("exactVirginSlotHash",Sha(Path.Combine(save,"quick.save"),Env("SEED_SHA256"))))
            {Refuse("copied-virgin-slot");return;}
            ctx.AddSystem("leb052-native-civic-portal-read-only",_=>new Watch(ctx.Log,save,producer!,actor!),SystemAnchor.End);
            ctx.Log("CIVIC_PORTAL052 REGISTERED "+JsonSerializer.Serialize(new{readOnly=true}));
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException or JsonException)
        {Refuse(ex.GetType().Name);}
    }
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static Vector2 Flat(Vector3 v)=>new(v.X,v.Z);
    static object Point(Vector3 v)=>new{x=v.X,y=v.Y,z=v.Z};
    static bool MeshReady(World w,Vector3 v)=>Finite(v)&&!w.Walkability.AwaitsMesh(v.X,v.Z)&&
        w.ActiveZones?.Contains(WorldLayout.ZoneOf(v.X,v.Z))==true&&w.LoadedZones?.Contains(WorldLayout.ZoneOf(v.X,v.Z))==true;
    static string? Interior(World w,Vector3 a)=>w.Walkability.InteriorNear(a,1f);
    static bool IsHome(string? s,TownBuilding b)=>s is not null&&(s==b.Key||s==b.RuntimeKey);
    sealed record Scope(CharacterId Actor, CharacterCold Cold, BuildSite Site, TownBuilding HomeBuilding, Fixture Door,
                       Vector3 From,Vector3 Goal,Vector3 Portal,Vector2 Normal);
    sealed class Watch(Action<string> log,string save,string producer,string actor):ITickSystem,IWorldReady,IDisposable
    {
        PathService? paths;
        Scope? sent;
        long deadline,id,sentAt,next,afterMotion;
        bool active,done,planned;
        string? blocked;
        Vector3? lastActual;
        bool actualExit;
        void Note(string code,object value)=>log("CIVIC_PORTAL052 "+code+" "+JsonSerializer.Serialize(value));
        public void Dispose(){paths?.Dispose();paths=null;}
        void Stop(World w,string why){done=true;Dispose();Note("STOP",new{w.Tick,why,planned,actualExit,observerMutated=false});}
        void Wait(World w,string why){if(why!=blocked){blocked=why;Note("WAIT",new{w.Tick,why});}}
        public void Ready(World w,bool fromSave)
        {
            active=fromSave&&string.Equals(w.Start.SaveFolder,save,PathCompare)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            deadline=w.Tick+24500;
            if(active)Note("ARMED",new{actor,producer,home=Home,readOnly=true});
            else Note("REFUSED",new{phase="world-ready",fromSave,exactSlot=string.Equals(w.Start.SaveFolder,save,PathCompare),
                local=w.Settings.Server is null,soleSeat=w.Players.Seats.Count==1});
        }
        Scope? Find(World w,out string fail)
        {
            fail="wrong-world-or-city";
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var town])return null;
            int owner=p.FactionOfSite(town.Index);
            fail="different-or-unowned-home-station-or-faction";
            if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=Owner||
               town.Buildings.Where(x=>x.Key==Home).Take(2).ToArray() is not [var home]||
               p.LevelOwnerOf(home,owner)!=owner||!home.HasInterior||w.Fixtures.IsDestroyed(home)||!MeshReady(w,home.Position)||
               w.Buildings.Find(producer) is not {TownBuilt:true,Complete:true,Destroyed:false,Stowed:false} b||
               b.Record!=Silo||b.Owner!=owner||b.TownSiteIndex!=town.Index||!MeshReady(w,b.Position)||
               w.Machines.Find(producer) is not {Data:{IsProducer:true,IsAutomatic:false},Farm:null,Craft:null,Inputs.Length:1} machine||
               machine.Inputs[0].Item!=Wheat||machine.Inputs[0].Count<10)
                return null;
            fail="actor-not-exact-lawful-idle-civic";
            var charTable=w.Characters;
            var matches=Enumerable.Range(0,charTable.HighWater).Where(j=>charTable.IdOf(j).ToString()==actor&&charTable.IsAlive(charTable.IdOf(j))).Take(2).ToArray();
            if(matches is not [var i])return null;
            var who=charTable.IdOf(i);
            if(charTable.Cold(i) is not {RecordId:WorkerRecord,IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                    Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} c||
               c.Age<0.9f||c.Animal is not null||Meitou.Simulation.Bodies.CharacterFacts.Animal(c)||c.Faction!=owner||c.OrderQueue.Count!=0||c.Operating||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
               CarrySystem.Asleep(charTable,i)||w.Squads.Find(c.SquadId) is not {Shop:null} team||
               team.Faction!=owner||team.Town!=town.Index||team.Ai?.Contract is not null||!team.Members.Contains(who))return null;
            fail="one-exact-owned-intact-open-unlocked-native-door-required";
            var doors=w.Fixtures.DoorsByBuilding[home.Key].Concat(w.Fixtures.DoorsByBuilding[home.RuntimeKey??home.Key])
                       .Distinct().Take(2).ToArray();
            if(doors is not [var door]||door.Kind!=FixtureKind.Door||door.Owner!=owner||door.Motion!=DoorMotion.Open||
               door.Lock is { EffectivelyLocked:true } or { IsBroken:true }||w.Fixtures.DoorSpotOf(door) is not {} spot||
               !Finite(spot.Centre)||!Finite(spot.Outward)||!MeshReady(w,door.Position))return null;
            var normal=Flat(spot.Outward);
            if(normal.LengthSquared()<0.01f)return null;
            var at=charTable.Next[i].Position;
            fail="actor-not-on-native-assigned-home-floor-or-exterior-work-surface-unavailable";
            if(!MeshReady(w,at)||!w.Walkability.IsOnSurface(at.X,at.Z,at.Y)||
               (planned?Interior(w,at) is {} interior&&!IsHome(interior,home):
                        !IsHome(Interior(w,at),home)||c.Running?.Row.ToString()!="StayInHome")||
               w.Walkability.FloorNear(b.Position.X,b.Position.Z,b.Position.Y,8) is not {} goal||
               !MeshReady(w,goal)||Vector3.Distance(goal,b.Position)>8||Interior(w,goal) is not null||
               !w.Walkability.IsOnSurface(goal.X,goal.Z,goal.Y)||Vector3.Distance(at,goal)>250)return null;
            fail="";
            return new(who,c,b,home,door,at,goal,new Vector3(spot.Centre.X,spot.Foot,spot.Centre.Z),Vector2.Normalize(normal));
        }
        public void SlowWorld(World w)
        {
            if(!active||done||w.Tick<next)return;
            next=w.Tick+10;
            if(w.Tick>deadline){Stop(w,blocked??"bounded-timeout");return;}
            var s=Find(w,out var why);
            if(s is null){if(sent is not null)Stop(w,why);else Wait(w,why);return;}
            if(sent is not {} original)
            {
                paths=new PathService(w.Walkability,synchronous:false);
                sent=s;sentAt=w.Tick;
                id=paths.Submit(s.Actor,PathService.NpcOwner,s.From,s.Goal,CombatSteering.Radius(s.Cold),WaterCost.Of(s.Cold),s.Cold.RoadPreference);
                Note("REQUEST",new{w.Tick,actor,producer,door=s.Door.Id,start=Point(s.From),end=Point(s.Goal),portal=Point(s.Portal),actorOnNativeFloor=true,readOnly=true});
                return;
            }
            if(s.Actor!=original.Actor||!ReferenceEquals(s.Site,original.Site)||!ReferenceEquals(s.Door,original.Door)||
               s.Goal!=original.Goal||s.Portal!=original.Portal)
            {Stop(w,"scope-changed");return;}
            if(!planned)
            {
                if(w.Tick-sentAt>240||Vector3.Distance(s.From,original.From)>3){Stop(w,"stale-request-or-actor-origin-moved");return;}
                var results=paths!.Drain();
                if(results.Count==0)return;
                if(results.Count!=1||results[0].Id!=id||results[0].Character!=s.Actor){Stop(w,"path-answer-mismatch");return;}
                var r=results[0].Path;
                var pts=r.Points;
                bool mesh=r.Found&&!r.Unreachable&&!r.IsProvisional&&pts.Count is >0 and <=96&&r.Exact>=pts.Count&&
                          pts.All(p=>MeshReady(w,p))&&Vector3.Distance(pts[^1],s.Goal)<=3;
                bool crossing=false,outside=false;
                float length=0;
                var prev=original.From;
                foreach(var pt in pts)
                {
                    if(!Finite(pt)){mesh=false;break;}
                    length+=Vector3.Distance(prev,pt);
                    var key=Interior(w,pt);
                    if(key is null)outside=true;
                    else if(outside||!IsHome(key,s.HomeBuilding))mesh=false;
                    float a=Vector2.Dot(Flat(prev-s.Portal),s.Normal),b=Vector2.Dot(Flat(pt-s.Portal),s.Normal);
                    if(a*b<=0&&Math.Abs(a-b)>0.01f)
                    {
                        var cross=Vector3.Lerp(prev,pt,a/(a-b));
                        crossing|=Vector2.Distance(Flat(cross),Flat(s.Portal))<=18&&Math.Abs(cross.Y-s.Portal.Y)<=12;
                    }
                    prev=pt;
                }
                Note("PATH",new{w.Tick,actor,producer,door=s.Door.Id,r.Found,r.Unreachable,r.IsProvisional,r.Exact,points=pts.Count,
                    length=float.IsFinite(length)?(float?)length:null,residual=pts.Count==0||!Finite(pts[^1])?null:(float?)Vector3.Distance(pts[^1],s.Goal),
                    exactOwnedDoorCrossing=crossing,outside,
                    accepted=mesh&&crossing&&outside&&length<=600,walked=false,scope="plan only"});
                Dispose();
                if(!mesh||!crossing||!outside||length>600){Stop(w,"no-complete-exact-owned-portal-path");return;}
                planned=true;deadline=Math.Min(deadline,w.Tick+3000);lastActual=s.From;afterMotion=w.Tick;
                return;
            }
            // Natural actor movement only. The observer never schedules or assigns a trip.
            if(lastActual is {} last&&Vector3.Distance(last,s.From)>45){Stop(w,"noncontinuous-live-actor");return;}
            lastActual=s.From;
            if(!actualExit&&Interior(w,s.From) is null)
            {
                if(Vector3.Distance(s.From,s.Portal)>40){Stop(w,"natural-exit-not-witnessed-at-exact-door");return;}
                actualExit=true;
                Note("EXIT",new{w.Tick,actor,door=s.Door.Id,nativeRow=s.Cold.Running?.Row.ToString(),observerMutated=false});
            }
            if(actualExit&&w.Tick>afterMotion&&Vector3.Distance(s.From,s.Goal)<=18)
            {done=true;Note("NATURAL_ARRIVAL",new{w.Tick,actor,producer,worked=false,assigned=false,observerMutated=false});}
        }
    }
}
