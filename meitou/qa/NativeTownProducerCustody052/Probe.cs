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
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Qa.TownCustody;

public sealed class NativeTownProducerCustody052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_TOWN_CUSTODY_"+k);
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
    public void Initialize(ModContext ctx)
    {
        var prequalify=Env("PREQUALIFY")=="1";
        var dryFlag=Env("DRY_MATERIAL");
        var dryMaterial=dryFlag=="1";
        if(dryFlag is not null&&(!dryMaterial||!prequalify))return;
        var holyExact=Env("HOLY_EXACT")=="1";
        var source=Env("SOURCE")??"";var target=Env("TARGET")??"";
        if(Env("OPT")!="OBSERVE-NATIVE-92-93-ONLY"||Env("TOWN") is not {} town||!Key(town)||
           Env("OWNER") is not {} owner||!Key(owner)||
           (!prequalify&&(!Key(source)||!Key(target)||source==target))||(prequalify&&(Env("CAMERA_ONLY")=="1"||Env("SOURCE") is not null||Env("TARGET") is not null))||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||!Path.IsPathFullyQualified(rawProfile)||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||!Path.IsPathFullyQualified(rawGame))return;
        if(holyExact&&(prequalify||Env("CAMERA_ONLY")=="1"||town!="7-Newwworld-INGAME"||
            owner!="1083-gamedata.base"||source!="24.25:2948-Newwworld-INGAME"||target!="24.25:2748-Newwworld-INGAME"))return;
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));
            string game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||
               !Regex.IsMatch(Path.GetFileName(run),@"^TownCustody052-Run-[0-9]{8}-[0-9]{9}$")||
               !string.Equals(profile,Path.Combine(run,"profile"),PathCompare)||
               !string.Equals(game,Path.Combine(run,"game"),PathCompare)||
               !string.Equals(Path.GetFullPath(ctx.Folder),Path.Combine(game,"mods","LEBTownProducerCustody052QA"),PathCompare)||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run))return;
            ctx.AddSystem("leb052-native-town-producer-custody-read-only",_=>new Watch(ctx.Log,town,owner,source,target,Env("CAMERA_ONLY")=="1",prequalify,holyExact,dryMaterial),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("TOWN_CUSTODY052 refused isolate: "+ex.GetType().Name);}
    }
    static bool Key(string k)=>Regex.IsMatch(k,@"^[A-Za-z0-9.:-]{1,150}$");
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool MeshReady(World w,Vector3 v)=>Finite(v)&&w.ActiveZones?.Contains(WorldLayout.ZoneOf(v.X,v.Z))==true&&
        w.LoadedZones?.Contains(WorldLayout.ZoneOf(v.X,v.Z))==true&&!w.Walkability.AwaitsMesh(v.X,v.Z);
    static ItemInstance[] Rows(CharacterCold c,string sku)=>c.Inventory?.Searched(carriedBags:false)
        .Where(x=>x.Record==sku&&x.Section is "main" or "backpack_content").ToArray()??[];
    static bool Clean(ItemInstance x)=>x.Quantity>0&&!x.Death&&!x.Unique&&!x.IsLocked&&!x.LockedOn&&x.Lock is null&&
        x.Contents is null&&x.Mark.Equals(StolenMark.None)&&float.IsFinite(x.Quality)&&float.IsFinite(x.Charges)&&
        x.Charges==x.MaxCharges&&x.MaxCharges<=1;
    static string Digest(ItemInstance x)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new{x.Record,x.Type,x.Level,x.Quality,x.ItemFunction,x.MaterialId,x.CompanyId,x.ColourId,x.Charges,x.MaxCharges,
            x.Crafter,x.CrafterClan,x.CrafterPlayers,x.StackLimit,x.Tags,x.ModTag,x.Uniform})));
    sealed class Watch(Action<string> log,string townKey,string ownerKey,string donorKey,string targetKey,bool cameraOnly,bool prequalify,bool holyExact,bool dryMaterial):ITickSystem,IWorldReady,ITradeObserver
    {
        State state=new(Verdict.Waiting);
        bool active,done,externalTrade;
        long deadline,baselineCats,diagnosticNext;
        long lastSeen,nextCensus,nextViewer,nextStream;
        bool viewerSurface;
        readonly Prequalifier.DryHistory dryHistory=new();
        string? sku,otherHoldings,variant,blocker;
        CharacterId worker=CharacterId.None;
        Machine? boundDonor,boundTarget;
        Vector3? last,carryOrigin;
        bool walkedLoaded;
        Inventory? boundInventory;
        void Note(string code,object value)=>log("TOWN_CUSTODY052 "+code+" "+JsonSerializer.Serialize(value));
        void Stop(World w,string why){done=true;Note("STOP",new{w.Tick,why,worker=worker.ToString(),stage=state.Verdict.ToString(),proof=false});}
        void Missing(World w,string why)
        {
            if(worker!=CharacterId.None){Stop(w,why);return;}
            if(why!=blocker||w.Tick>=diagnosticNext){blocker=why;diagnosticNext=w.Tick+900;Note("WAIT",new{w.Tick,why});}
        }
        public void Ready(World w,bool fromSave)
        {
            active=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            deadline=w.Tick+84000;
            if(active)Note("ARMED",new{townKey,ownerKey,donorKey,targetKey,cameraOnly,readOnly=true});
            if(active&&dryMaterial)Note("DRY_ARMED",new{townKey,ownerKey,readOnly=true});
        }
        public void Traded(World w,in TradeSale sale)
        {
            if(!active||done||sku is null||sale.Record!=sku)return;
            // Deliberately strict: even a concurrent unrelated same-SKU trade prevents an isolated custody proof.
            if(worker!=CharacterId.None)externalTrade=true;
        }
        void Stream(World w)
        {
            const float x=52075,z=-9675;
            var zone=WorldLayout.ZoneOf(x,z);
            bool requested=w.RequestedZones?.Contains(zone)==true;
            bool loaded=w.LoadedZones?.Contains(zone)==true;
            bool activeZone=w.ActiveZones?.Contains(zone)==true;
            bool waitingMesh=w.Walkability.AwaitsMesh(x,z);
            float y=w.Walkability.TerrainHeight(x,z);
            bool comparable=requested&&loaded&&activeZone&&!waitingMesh&&float.IsFinite(y);
            Vector3? floor=comparable?w.Walkability.FloorNear(x,z,y,12):null;
            bool strict=floor is {} f&&Vector2.Distance(new(f.X,f.Z),new(x,z))<=3&&
                w.Walkability.IsOnSurface(f.X,f.Z,f.Y)&&w.Walkability.InteriorNear(f,1f) is null;
            var p=w.SystemOf<PopulationSystem>()?.Data;
            var matches=p?.Sites.Where(t=>t.InstanceId==townKey).Take(2).ToArray()??[];
            int owner=matches is [var town]?p!.FactionOfSite(town.Index):-1;
            bool exactTown=owner>=0&&p!.FactionId(owner)==ownerKey&&owner!=w.Player.Faction;
            var from=matches is [var a]?a.Buildings.Where(b=>b.Key==donorKey).Take(2).ToArray():[];
            var to=matches is [var b]?b.Buildings.Where(c=>c.Key==targetKey).Take(2).ToArray():[];
            bool exactSiteOwners=exactTown&&from is [var donor]&&to is [var target]&&
                p!.LevelOwnerOf(donor,owner)==owner&&p.LevelOwnerOf(target,owner)==owner&&
                !w.Fixtures.IsDestroyed(donor)&&!w.Fixtures.IsDestroyed(target);
            Note("STREAM",new{w.Tick,gameHours=w.GameHours,zone=zone.ToString(),requested,loaded,activeZone,waitingMesh,comparable,
                floor=floor is {} q&&Finite(q)?new{x=q.X,y=q.Y,z=q.Z}:null,strictSurface=strict,
                exactTown,exactSiteOwners,donorMatches=from.Length,targetMatches=to.Length,
                donorRecord=from.FirstOrDefault()?.BuildingId,targetRecord=to.FirstOrDefault()?.BuildingId,
                donorMachine=from is [var d]&&ProductionSystem.TownWorkOf(w,d) is not null,
                targetMachine=to is [var e]&&ProductionSystem.TownWorkOf(w,e) is not null,
                geometryAndLayoutOnly=true,playerLanding=false,custody=false,observerMutated=false});
        }
        public void SlowWorld(World w)
        {
            if(!active||done)return;
            if(w.Tick>deadline){Stop(w,blocker??"bounded-no-complete-92-93");return;}
            if(cameraOnly)
            {
                if(w.Tick>=nextStream){nextStream=w.Tick+90;Stream(w);}
                return;
            }
            if(!dryMaterial&&w.Tick>=nextViewer&&w.Players.Seats.Count==1)
            {
                nextViewer=w.Tick+150;
                var selected=w.Players.Seats[0].Selection.Take(2).ToArray();
                if(selected is [var viewer]&&w.Characters.TryResolveNext(viewer,out int vi)&&
                   w.Characters.Cold(vi) is {IsPlayer:true,RecordId:var viewerRecord,Medical:{Dead:false}} view&&viewerRecord==(townKey=="7-Newwworld-INGAME"?"1534418-rebirth.mod":"1533661-rebirth.mod"))
                {
                    var q=w.Characters.Next[vi].Position;
                    if(Finite(q))
                    {
                        viewerSurface=MeshReady(w,q)&&w.Walkability.InteriorNear(q,1f) is null&&w.Walkability.IsOnSurface(q.X,q.Z,q.Y)&&
                            Math.Abs(w.Walkability.TerrainHeight(q.X,q.Z)-q.Y)<=12;
                        Note("VIEWER",new{w.Tick,viewer=viewer.ToString(),x=q.X,y=q.Y,z=q.Z,surface=viewerSurface,
                            inCombat=view.InCombat,observerMutated=false});
                    }
                }
            }
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==townKey).Take(2).ToArray() is not [var town])
            {Missing(w,"exact-town-not-loaded");return;}
            int owner=p.FactionOfSite(town.Index);
            if(prequalify)
            {
                if(w.Tick<nextCensus)return;
                nextCensus=w.Tick+1500;
                if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=ownerKey)return;
                bool OwnedLoaded(TownBuilding b)=>!b.IsShop&&!w.Fixtures.IsDestroyed(b)&&
                    p.LevelOwnerOf(b,owner)==owner&&MeshReady(w,b.Position);
                // Dry mode counts all aliases before filtering state/ownership, so a hidden
                // duplicate cannot become an apparent unique physical workplace.
                var siteGroups=(dryMaterial?town.Buildings:town.Buildings.Where(OwnedLoaded))
                    .GroupBy(b=>b.Key,StringComparer.Ordinal).ToArray();
                var all=siteGroups.Where(g=>g.Count()==1)
                    .Select(g=>g.Single()).Where(OwnedLoaded).Take(129).ToArray();
                var residents=w.Squads.All.Where(g=>g.Town==town.Index&&g.Faction==owner&&g.Shop is null&&g.Ai?.Contract is null)
                    .SelectMany(g=>g.Members).Distinct().Take(257).ToArray();
                if(all.Length>128||residents.Length>256){Note("PREQUALIFY_LIMIT",new{w.Tick,readOnly=true});return;}
                var choices=new List<Prequalifier.Candidate>();
                var cohortTable=w.Characters;
                bool Surface(Vector3 q)=>MeshReady(w,q)&&w.Walkability.InteriorNear(q,4) is null&&
                    w.Walkability.IsOnSurface(q.X,q.Z,q.Y);
                bool AnchorContact(Vector3 point,TownBuilding b)=>Surface(point)&&Vector3.Distance(point,b.Position)<=45&&
                    MathF.Abs(point.Y-b.Position.Y)<=15&&string.Equals(w.Walkability.InteriorNear(point,1),
                        w.Walkability.InteriorNear(b.Position,1),StringComparison.Ordinal);
                Vector3[] Anchors(TownBuilding b,Vector3? actor=null)
                {
                    Vector2[] offsets=[new(0,0),new(12,0),new(-12,0),new(0,12),new(0,-12),
                                       new(24,0),new(-24,0),new(0,24),new(0,-24)];
                    var candidates=offsets.Select(o=>w.Walkability.FloorNear(b.Position.X+o.X,
                        b.Position.Z+o.Y,b.Position.Y,8)).Where(p=>p.HasValue).Select(p=>p!.Value);
                    if(actor is {} atContact)candidates=candidates.Prepend(atContact);
                    return candidates.Where(p=>AnchorContact(p,b)).Distinct().Take(9).ToArray();
                }
                bool Route(Vector3 a,Vector3 b)
                {
                    if(Vector3.Distance(a,b)>2000)return false;
                    var path=w.Walkability.FindPath(a,b);
                    return path.Found&&!path.Unreachable&&!path.IsProvisional&&path.Points.Count>0&&Vector3.Distance(path.Points[^1],b)<=3;
                }
                if(dryMaterial)
                {
                    var conflicts=siteGroups.Where(g=>g.Count()>1).ToArray();
                    var placed=all.Select(b=>(b,m:ProductionSystem.TownWorkOf(w,b)))
                        .Where(x=>x.m is not null).Select(x=>(x.b,m:x.m!)).ToArray();
                    var byKey=placed.ToDictionary(x=>x.b.Key,x=>x.b,StringComparer.Ordinal);
                    bool Dry(Machine m)=>m.Farm is null&&m.Storage is null&&m.Data.Resource!=MachineData.WaterResource&&
                        m.Data.Function!=MachineData.RainCollectorFunction;
                    var dryMachines=placed.Where(x=>Dry(x.m)).ToArray();
                    var demands=dryMachines.Where(x=>x.m.Craft is null&&!x.m.OutputBlocked&&x.m.Output is {Full:false})
                        .SelectMany(x=>x.m.FillOrder.Select(i=>(x.b,x.m,i)))
                        .Where(x=>x.i.Level==0&&x.i.FillRoom>0&&x.i.StrayCount==0&&
                            x.m.Inputs.Count(i=>i.Takes(x.i.Item))==1).ToArray();
                    var donors=dryMachines.Where(x=>x.m.Data.Function is 1 or 2 or 4 or 5 or 10 or 13 or 26&&
                        x.m.Output is {Count:>0} prod&&prod.Count<=prod.Recipe.Capacity).ToArray();
                    var endpointPairs=demands.SelectMany(target=>donors.Where(src=>!ReferenceEquals(src.m,target.m)&&
                        src.m.Data.Id!=target.m.Data.Id&&src.m.Output!.Recipe.Item==target.i.Item&&
                        Vector3.Distance(src.b.Position,target.b.Position)>110)
                        .Select(src=>new{target=target.b.Key,donor=src.b.Key,sku=target.i.Item,stock=src.m.Output!.Count}))
                        .ToArray();
                    var actorFailures=new Dictionary<string,int>(StringComparer.Ordinal);
                    foreach(var who in residents)
                    {
                        if(!cohortTable.IsAlive(who)||!cohortTable.TryResolveNext(who,out var auditSlot)||
                           cohortTable.Cold(auditSlot) is not {} c)
                        {
                            actorFailures["not-live"]=actorFailures.GetValueOrDefault("not-live")+1;continue;
                        }
                        var post=c.Ai?.WorkOperate?.Key;
                        var hasExact=post is not null&&(c.Ai?.WorkPost?.Key==post||c.Ai?.WorkBuilding?.Key==post);
                        var team=w.Squads.Find(c.SquadId);
                        var place=post is not null?byKey.GetValueOrDefault(post):null;
                        var q=cohortTable.Next[auditSlot].Position;
                        var gate=Prequalifier.DryActorGate(true,
                            c is {IsPlayer:false,Age:>=0.9f,SlaveState:0,SlaveOwner:<0,IsImprisoned:false,InCombat:false,Fleeing:false,
                                Medical:{Dead:false,Incapacitated:false}}&&c.Faction==owner,
                            c.NpcClass.ToString()=="Civilian",
                            team is {Shop:null}&&team.Town==town.Index&&team.Faction==owner&&team.Ai?.Contract is null&&team.Members.Contains(who),
                            hasExact,c.OrderQueue.Count==0&&!c.Guarding&&c.Operating&&c.Carrying.IsNone&&c.CarriedBy.IsNone,
                            place is not null,place is not null&&Vector3.Distance(q,place.Position)<=45&&Surface(q));
                        actorFailures[gate]=actorFailures.GetValueOrDefault(gate)+1;
                    }
                    Note("DRY_GATES",new{w.Tick,town=townKey,owner=ownerKey,aliasConflicts=conflicts.Length,
                        conflictingKeys=conflicts.Take(10).Select(g=>g.Key),nativeMachines=placed.Length,dryMachines=dryMachines.Length,
                        dryDemandSlots=demands.Length,positiveDryDonors=donors.Length,inRangeEndpointPairs=endpointPairs.Length,
                        examples=endpointPairs.Take(8),actorFirstRejection=actorFailures,
                        localSquadFirstRejection=w.Squads.All.Where(g=>g.Town==town.Index)
                            .GroupBy(g=>g.Faction!=owner?"foreign":g.Shop is not null?"shop":g.Ai?.Contract is not null?"contract":"same-owner-non-shop").ToDictionary(g=>g.Key,g=>g.Count()),
                        readOnly=true,independentMarginals=true});
                }
                var failures=new Dictionary<string,int>(StringComparer.Ordinal);
                var geometryRows=new List<object>();
                int pathChecks=0;
                foreach(var who in residents)
                {
                    if(!cohortTable.IsAlive(who)||!cohortTable.TryResolveNext(who,out var workerSlot)||
                       cohortTable.Cold(workerSlot) is not {IsPlayer:false,Age:>=0.9f,Faction:var faction,SlaveState:0,SlaveOwner:<0,
                           IsImprisoned:false,InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false},
                           Ai:{WorkOperate:{} post} mind} npc||
                       faction!=owner||npc.NpcClass.ToString()!="Civilian"||npc.OrderQueue.Count!=0||
                       npc.Guarding||npc.Operating==false||
                       (mind.WorkPost?.Key!=post.Key&&mind.WorkBuilding?.Key!=post.Key))continue;
                    if(w.Squads.Find(npc.SquadId) is not {Shop:null} team||team.Town!=town.Index||team.Faction!=owner||
                        team.Ai?.Contract is not null||!team.Members.Contains(who))continue;
                    if(dryMaterial&&(!npc.Carrying.IsNone||!npc.CarriedBy.IsNone))continue;
                    var key=post.Key;
                    if(all.Where(x=>x.Key==key).Take(2).ToArray() is not [var work]||
                       ProductionSystem.TownWorkOf(w,work) is not {} demandMachine)continue;
                    var workerPosition=cohortTable.Next[workerSlot].Position;
                    if(Vector3.Distance(workerPosition,work.Position)>45||!Surface(workerPosition))continue;
                    var demand=demandMachine.FillOrder.Select(x=>x.Item).ToHashSet(StringComparer.Ordinal);
                    foreach(var b in all)
                    {
                        if(b.Key==key||ProductionSystem.TownWorkOf(w,b) is not {Output:{Count:>0} outbox} src||
                           src.Data.Id==demandMachine.Data.Id||src.Data.Function is not (1 or 2 or 4 or 5 or 10 or 13 or 26)||
                           !demand.Contains(outbox.Recipe.Item))continue;
                        if(dryMaterial)
                        {
                            var inputs=demandMachine.Inputs.Where(x=>x.Takes(outbox.Recipe.Item)).Take(2).ToArray();
                            if(!Prequalifier.DryEligible(
                                distinctPhysical:!ReferenceEquals(src,demandMachine)&&Vector3.Distance(b.Position,work.Position)>110,
                                dryMachinePair:src.Farm is null&&src.Data.Resource!=MachineData.WaterResource&&
                                    src.Data.Function!=MachineData.RainCollectorFunction&&demandMachine.Farm is null&&
                                    demandMachine.Data.Resource!=MachineData.WaterResource&&demandMachine.Data.Function!=MachineData.RainCollectorFunction&&
                                    src.Storage is null&&demandMachine.Storage is null&&demandMachine.Craft is null&&
                                    !demandMachine.OutputBlocked&&demandMachine.Output is {Full:false},
                                exactInput:inputs is [{ } drySlot]&&drySlot.Item==outbox.Recipe.Item&&demandMachine.FillOrder.Contains(drySlot)&&drySlot.StrayCount==0,
                                level:inputs.Length==1?inputs[0].Level:float.NaN,
                                fillRoom:inputs.Length==1?inputs[0].FillRoom:0,
                                stock:outbox.Count,stockCapacity:outbox.Recipe.Capacity))
                            {
                                failures["dry-input-or-machine-gate"]=failures.GetValueOrDefault("dry-input-or-machine-gate")+1;
                                continue;
                            }
                        }
                        if(choices.Count>=64){Note("PREQUALIFY_LIMIT",new{w.Tick,readOnly=true});return;}
                        // Use the actually operating worker's exact contact first, not the
                        // authored building center as a presumed standable point.
                        var workAnchors=Anchors(work,workerPosition);
                        var donorAnchors=Anchors(b);
                        bool forward=false,both=false;
                        Vector3? to=null,from=null;
                        foreach(var a in workAnchors)
                        {
                            foreach(var donorPoint in donorAnchors)
                            {
                                if(pathChecks>=96)break;
                                pathChecks++;
                                if(!Route(a,donorPoint))continue;
                                forward=true;
                                if(!Route(donorPoint,a))continue;
                                both=true;from=a;to=donorPoint;break;
                            }
                            if(both||pathChecks>=96)break;
                        }
                        string status=both?"geometry-qualified":workAnchors.Length==0?"target-no-native-exterior-contact":
                            donorAnchors.Length==0?"donor-no-native-exterior-contact":pathChecks>=96?"route-budget-exhausted":
                            forward?"no-complete-return-path":"no-complete-forward-path";
                        failures[status]=failures.GetValueOrDefault(status)+1;
                        if(geometryRows.Count<16)geometryRows.Add(new {actor=who.ToString(),target=key,donor=b.Key,
                            targetContacts=workAnchors.Length,donorContacts=donorAnchors.Length,status,
                            from=from is {} f?new {f.X,f.Y,f.Z}:null,to=to is {} t?new {t.X,t.Y,t.Z}:null});
                        choices.Add(new(who.ToString(),key,b.Key,outbox.Recipe.Item,true,true,true,both,outbox.Count));
                    }
                }
                var eligible=pathChecks>=96?[]:Prequalifier.Select(choices);
                var repeated=dryMaterial?dryHistory.Observe(w.Tick,eligible):[];
                Note(dryMaterial?"DRY_PREQUALIFY":"PREQUALIFY",new{w.Tick,town=townKey,owner=ownerKey,loadedSites=all.Length,
                    liveRoster=residents.Length,observedMatches=choices.Count,geometryQualified=choices.Count(x=>x.Geometry),
                    ambiguous=Prequalifier.Ambiguous(choices),geometry=geometryRows,reasons=failures,unambiguous=eligible.Take(12),
                    readOnly=true,pickup=false,arrival=false,delivery=false});
                if(dryMaterial)Note("DRY_REPEAT",new{w.Tick,repeated=repeated.Take(12),readOnly=true});
                return;
            }
            if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=ownerKey||
               town.Buildings.Where(x=>x.Key==donorKey).Take(2).ToArray() is not [var donor]||
               town.Buildings.Where(x=>x.Key==targetKey).Take(2).ToArray() is not [var target]||
               donor.IsShop||target.IsShop||p.LevelOwnerOf(donor,owner)!=owner||p.LevelOwnerOf(target,owner)!=owner||
               w.Fixtures.IsDestroyed(donor)||w.Fixtures.IsDestroyed(target)||!MeshReady(w,donor.Position)||!MeshReady(w,target.Position))
            {Missing(w,"exact-authored-owned-active-distinct-sites-unconfirmed");return;}
            if(w.Tick>=nextCensus)
            {
                nextCensus=w.Tick+1500;
                var table=w.Characters;
                var groups=w.Squads.All.Where(x=>x.Town==town.Index&&x.Faction==owner).ToArray();
                var residents=groups.SelectMany(x=>x.Members).Distinct().Where(table.IsAlive)
                    .Select(x=>table.TryResolveNext(x,out int slot)?table.Cold(slot):null).Where(x=>x is {IsPlayer:false}).ToArray();
                var currentSource=ProductionSystem.TownWorkOf(w,donor);var currentTarget=ProductionSystem.TownWorkOf(w,target);
                // Recipe slots, current fill demand and authored workforce are different native facts.
                var fill=currentTarget?.FillOrder.Select(slot=>slot.Item).Take(16).ToArray();
                var rolePackages=groups.Select(g=>new{g.TemplateId, roles=g.Ai?.Packages
                    .SelectMany(p=>p.Package.Roles).SelectMany(role=>role)
                    .Select(goal=>goal.Task.Type).Distinct().ToArray()??[]}).ToArray();
                var matching=town.Buildings.Select(b=>(b,work:ProductionSystem.TownWorkOf(w,b)))
                    .Where(x=>currentSource?.Output is {} known&&x.work?.Output is {} output&&output.Recipe.Item==known.Recipe.Item)
                    .OrderBy(x=>Vector3.DistanceSquared(x.b.Position,target.Position)).Take(6)
                    .Select(x=>new{x.b.Key,x.work!.Data.Function,units=x.work.Output!.Count}).ToArray();
                var workSites=groups.SelectMany(g=>g.Members.Select(id=>(g,id)))
                    .Where(x=>table.IsAlive(x.id)&&table.TryResolveNext(x.id,out _))
                    .Select(x=>{table.TryResolveNext(x.id,out int i);return(x.g,x.id,who:table.Cold(i));})
                    .Where(x=>x.who?.Ai is {Step:TaskType.OperateMachinery or TaskType.OperateAutomaticMachinery}
                              ||x.who?.Ai?.WorkOperate is not null)
                    .OrderBy(x=>x.id.ToString(),StringComparer.Ordinal).Take(20)
                    .Select(x=>new {actor=x.id.ToString(), squad=x.g.Id, template=x.g.TemplateId,
                      record=x.who?.RecordId, nativeClass=x.who?.NpcClass.ToString(),
                      step=x.who?.Ai?.Step.ToString(), goal=x.who?.Ai?.Goal?.Task.Type.ToString(),
                      post=x.who?.Ai?.WorkPost?.Key, postRecord=x.who?.Ai?.WorkPost?.BuildingId,
                      workplace=x.who?.Ai?.WorkBuilding?.Key, operated=x.who?.Ai?.WorkOperate?.Key,
                      operatedRecord=x.who?.Ai?.WorkOperate?.BuildingId,
                      collect=x.who?.Ai?.CollectFrom?.Key, fillTarget=x.who?.Ai?.FillTo?.Key,
                      free=x.who is {Age:>=0.9f,SlaveState:0,SlaveOwner:<0,IsImprisoned:false},
                      teamTown=x.g.Town, teamShop=x.g.Shop is not null}).ToArray();                Note("DEMAND",new{w.Tick,gameHours=w.GameHours,town=townKey,
                    fillOrder=fill, sourceFunction=currentSource?.Data.Function, targetFunction=currentTarget?.Data.Function,
                    sourceCapacity=currentSource?.Output?.Recipe.Capacity, operated=residents.Count(x=>x?.Ai?.WorkOperate?.Key==targetKey),
                    authoredMachineryGroups=rolePackages.Count(x=>x.roles.Contains(TaskType.OperateAutomaticMachinery)||x.roles.Contains(TaskType.OperateMachinery)),
                    activeRows=residents.GroupBy(x=>x?.Ai?.Step.ToString()??"-").OrderByDescending(x=>x.Count()).Take(12)
                        .Select(x=>new{row=x.Key,n=x.Count()}), matching,workSites,readOnly=true});
                if(holyExact&&currentTarget?.Inputs.Where(x=>x.Takes("1914-gamedata.base")).Take(2).ToArray() is [var water])
                {
                    var weather=w.Weather?.At(currentTarget.Position.X,currentTarget.Position.Z);
                    Note("WATER_STATE",new{w.Tick,gameHours=w.GameHours,donor=donorKey,target=targetKey,
                        count=water.Count,level=water.Level,capacity=water.Recipe.Capacity,fillRoom=water.FillRoom,
                        inFillOrder=currentTarget.FillOrder.Contains(water),nativeAnyInputEmpty=currentTarget.HasEmptyInputs,
                        farmGrowth=currentTarget.Farm?.Growth,wetness=weather?.Wetness,roofed=currentTarget.Roofed,
                        donorUnits=currentSource?.Output?.Count,targetOperator=currentTarget.Operators,
                        collectorPlans=residents.Count(x=>x?.Ai?.Step==TaskType.CollectOutputResource&&x.Ai.CollectFrom?.Key==donorKey),
                        fillPlans=residents.Count(x=>x?.Ai?.Step==TaskType.FillMachine&&x.Ai.FillTo?.Key==targetKey),
                        fractionalProofSupported=false,readOnly=true});
                }
                Note("CENSUS",new{w.Tick,gameHours=w.GameHours,town=townKey,owner=ownerKey,groups=groups.Length,
                    liveResidents=residents.Length,freeAdults=residents.Count(x=>x is {Age:>=0.9f,SlaveState:0,SlaveOwner:<0,IsImprisoned:false}),
                    plan92=residents.Count(x=>x?.Ai?.Step==TaskType.CollectOutputResource),
                    plan93=residents.Count(x=>x?.Ai?.Step==TaskType.FillMachine),
                    sourceLoaded=currentSource is not null,targetLoaded=currentTarget is not null,sourceUnits=currentSource?.Output?.Count,
                    sourceSku=currentSource?.Output?.Recipe.Item,targetInputs=currentTarget?.Inputs.Select(x=>new{x.Item,x.Count,x.Level}),
                    viewerSurface,readOnly=true});
            }
            if(ProductionSystem.TownWorkOf(w,donor) is not {Output:{Count:>0}}&&boundDonor is null)
            {Missing(w,"no-existing-native-donor-with-physical-output");return;}
            var source=ProductionSystem.TownWorkOf(w,donor);var dest=ProductionSystem.TownWorkOf(w,target);
            if(source?.Output is not {} product||dest is not {Output:{} end}||
               ReferenceEquals(source,dest)||source.Data.Id==dest.Data.Id||source.Storage is not null||dest.Storage is not null||
               dest.Inputs.Where(x=>x.Rate>0&&x.Takes(product.Recipe.Item)).Take(2).ToArray() is not [var input]||
               Array.IndexOf(dest.Inputs,input)<0||Vector3.Distance(donor.Position,target.Position)<=110)
            {Missing(w,"no-existing-distinct-native-producer-recipe");return;}
            sku=product.Recipe.Item;
            if(holyExact&&sku!="1914-gamedata.base"){Missing(w,"unexpected-holy-donor-sku");return;}
            if(!Key(sku)||input.Level!=0){Missing(w,"unsupported-input-partial-level");return;}
            var chars=w.Characters;
            var people=Enumerable.Range(0,chars.HighWater).Where(i=>chars.IsAlive(chars.IdOf(i))&&chars.Cold(i)?.Inventory is not null).ToArray();
            bool Uses(TownBuilding? b,TownBuilding exact)=>b is not null&&ReferenceEquals(b,exact);
            bool AnyAction(CharacterCold c)=>Uses(c.Ai?.CollectFrom,donor)||Uses(c.Ai?.FillTo,target)||
                Uses(c.Ai?.WorkOperate,donor)||Uses(c.Ai?.WorkOperate,target);
            if(worker==CharacterId.None)
            {
                var picks=people.Where(i=>chars.Cold(i) is {IsPlayer:false,InCombat:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false},Ai:{}} c&&c.Faction==owner&&c.Age>=0.9f&&c.SlaveState==0&&c.SlaveOwner<0&&c.Animal is null&&
                   c.OrderQueue.Count==0&&c.Ai.Step==TaskType.CollectOutputResource&&Uses(c.Ai.CollectFrom,donor)&&
                   w.Squads.Find(c.SquadId) is {Shop:null} team&&team.Faction==owner&&team.Town==town.Index&&team.Members.Contains(chars.IdOf(i))&&
                   (!holyExact||(c.NpcClass.ToString()=="Civilian"&&!c.Guarding&&team.Ai?.Contract is null)))
                   .Take(2).ToArray();
                if(picks is not [var pick]){Missing(w,"no-unique-native-92-collector");return;}
                var candidate=chars.Cold(pick)!;var point=chars.Next[pick].Position;
                if(product.Count<=0||!MeshReady(w,point)||Vector3.Distance(point,donor.Position)>45||
                   Rows(candidate,sku).Length!=0||people.Any(i=>i!=pick&&AnyAction(chars.Cold(i)!)))
                {Missing(w,"no-independent-empty-carrier-baseline-or-competing-native-work");return;}
                worker=chars.IdOf(pick);boundInventory=candidate.Inventory;boundDonor=source;boundTarget=dest;
                baselineCats=w.Player.Money;
            }
            if(!ReferenceEquals(source,boundDonor)||!ReferenceEquals(dest,boundTarget)||
               !chars.TryResolveNext(worker,out int slot)||!chars.IsAlive(worker)||
               chars.Cold(slot) is not {IsPlayer:false,InCombat:false,IsImprisoned:false,Ai:{},Inventory:{} inv} cold||
               cold.Faction!=owner||cold.SlaveState!=0||cold.SlaveOwner>=0||cold.OrderQueue.Count!=0||!cold.Carrying.IsNone||!cold.CarriedBy.IsNone||
               (holyExact&&(cold.NpcClass.ToString()!="Civilian"||cold.Guarding||w.Squads.Find(cold.SquadId) is not {Shop:null} currentTeam||
                  currentTeam.Faction!=owner||currentTeam.Town!=town.Index||currentTeam.Ai?.Contract is not null||!currentTeam.Members.Contains(worker)))||
               !ReferenceEquals(inv,boundInventory)||w.Player.Money!=baselineCats)
            {Stop(w,"lost-native-actor-scope-inventory-or-money");return;}
            var at=chars.Next[slot].Position;
            if(!MeshReady(w,at)||last is {} old&&(w.Tick-lastSeen!=1||Vector3.Distance(old,at)>45))
            {Stop(w,"unloaded-or-discontinuous-exact-native-actor");return;}
            last=at;lastSeen=w.Tick;
            var rows=Rows(cold,sku);
            bool clean=rows.All(Clean)&&rows.Distinct(ReferenceEqualityComparer.Instance).Count()==rows.Length;
            if(clean&&rows.Length>0)
            {
                variant??=Digest(rows[0]);
                clean=rows.All(r=>Digest(r)==variant);
            }
            string others=JsonSerializer.Serialize(people.Where(i=>i!=slot).Select(i=>new{id=chars.IdOf(i).ToString(),
                qty=Rows(chars.Cold(i)!,sku).Sum(r=>r.Quantity)}).Where(x=>x.qty!=0).OrderBy(x=>x.id,StringComparer.Ordinal));
            otherHoldings??=others;
            bool otherUnchanged=others==otherHoldings&&!people.Any(i=>i!=slot&&AnyAction(chars.Cold(i)!));
            if(carryOrigin is {} first&&rows.Length>0&&Vector3.Distance(first,at)>=30)walkedLoaded=true;
            bool Contact(TownBuilding b)=>Vector3.Distance(at,b.Position)<=45&&Math.Abs(at.Y-b.Position.Y)<=15&&
                string.Equals(w.Walkability.InteriorNear(at,1f),w.Walkability.InteriorNear(b.Position,1f),StringComparison.Ordinal);
            var sample=new Sample(w.Tick,product.Count,rows.Sum(r=>r.Quantity),input.Count,end.Count,worker.ToString(),
                donorKey+"/"+targetKey,cold.Ai.Step==TaskType.CollectOutputResource&&Uses(cold.Ai.CollectFrom,donor),
                cold.Ai.Step==TaskType.FillMachine&&Uses(cold.Ai.FillTo,target),
                Contact(donor),Contact(target),
                otherUnchanged,externalTrade,clean,walkedLoaded);
            var prior=state.Verdict;state=Evidence.Advance(state,sample);
            if(state.Verdict==Verdict.Blocked){Stop(w,state.Reason!);return;}
            if(state.Verdict!=prior)
            {
                if(state.Verdict==Verdict.CarryObserved)carryOrigin=at;
                Note(state.Verdict.ToString().ToUpperInvariant(),new{sample,sku,variant,donor=donorKey,target=targetKey,
                    inputSlot=Array.IndexOf(dest.Inputs,input),lasting=cold.LastingId.Value>0?(ulong?)cold.LastingId.Value:null,
                    x=at.X,y=at.Y,z=at.Z,readOnly=true,commercialPurchase=false,provesExactLotAtSource=false});
            }
            if(state.Verdict==Verdict.Delivered)done=true;
        }
    }
}
