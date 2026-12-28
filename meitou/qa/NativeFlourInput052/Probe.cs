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
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Qa;

/// Isolated test of one actual paid native batch; never staffs a worker or fills input directly.
public sealed class NativeFlourInput052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052", Town="155-rebirth-INGAME";
    const string Shop="43.11:12-Newwworld-INGAME", Silo="1930-gamedata.base", Wheat="1913-gamedata.base";
    const string Flour="1932-gamedata.base", Actor="1533661-rebirth.mod", Owner="defaultEmpireFactionSID";
    const int Units=10, TripUnits=2, Trips=5; const long MaxEach=40;
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_FLOUR_INPUT_"+k);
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
    static bool VerifiedFlourAssets(string game,string run)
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
    static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static Vector2 Flat(Vector3 v)=>new(v.X,v.Z);
    static bool VendorAlias(string? s)=>s==Shop||s=="12-Newwworld-INGAME";
    static bool Outdoor(World w,Vector3 p)=>Finite(p)&&string.IsNullOrEmpty(w.Walkability.InteriorNear(p,4));

    public void Initialize(ModContext ctx)
    {
        string? phase=Env("PHASE"),raw=Environment.GetEnvironmentVariable("MEITOU_DATA_DIR");
        string? game=Environment.GetEnvironmentVariable("KENSHI_PATH");
        if(phase is not ("seed" or "warm" or "cargo-cold")||Env("OPT")!="QA-FLOUR-PAID-WHEAT10"||raw is null||game is null||
            !Path.IsPathFullyQualified(raw)||!Path.IsPathFullyQualified(game)||!Plain(Lab)||
            !Child(game,Lab)||!Child(Environment.ProcessPath,Lab)||!Plain(game))return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        if(parent is null||!StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(parent),Lab)||
           !Path.GetFileName(parent).StartsWith("Flour052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(parent)||!Plain(profile)||
           !StringComparer.OrdinalIgnoreCase.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(game)),Path.Combine(parent,"game"))||
           !VerifiedFlourAssets(game,parent))return;
        string folder=Path.Combine(profile,"save"),save=Path.Combine(folder,Slot),quick=Path.Combine(save,"quick.save");
        if(phase=="cargo-cold")
        {
            string cold=Path.Combine(folder,"Bridge-QA-PaidCargo052-Cold");
            if(Env("CARGO_CUT")!="PAID-TRIP1-EXTERIOR-NEVER-PUT"||!Plain(folder)||!Plain(cold)||
               !Sha(Path.Combine(cold,"quick.save"),Env("COLD_SHA256"))||
               Env("CARGO_SHA256") is not {} cargo||!Regex.IsMatch(cargo,@"^[A-F0-9]{64}$")||
               Env("DISK_CARGO_SHA256") is not {} diskDigest||!Regex.IsMatch(diskDigest,@"^[A-F0-9]{64}$")||
               Env("OTHER_SHA256") is not {} other||!Regex.IsMatch(other,@"^[A-F0-9]{64}$")||
               !long.TryParse(Env("COLD_PURSE"),NumberStyles.None,CultureInfo.InvariantCulture,out long purse))return;
            if(!DiskCargo(cold,diskDigest)){ctx.Log("FLOUR_INPUT052_CARGO_DISK pass=False disk actor, slots or variant mismatch");return;}
            ctx.Log("FLOUR_INPUT052_CARGO_DISK pass=True native records matched");
            ctx.AddSystem("leb052-paid-cargo-cold",_=>new ColdCargo(ctx.Log,cold,cargo,other,purse),SystemAnchor.End);
            return;
        }
        if(phase=="seed")
        {
            if(Directory.Exists(save)||File.Exists(save))return;
            ctx.AddSystem("leb052-flour-empty-seed",_=>new Seed(ctx.Log,save,Env("NEAR_COHORT")=="exact-sho-outdoor-54021"),SystemAnchor.End);
            return;
        }
        string? fed=Env("FED"),empty=Env("EMPTY"),digest=Env("SEED_SHA256");
        if(!Plain(folder)||!Plain(save)||!File.Exists(quick)||(File.GetAttributes(quick)&FileAttributes.ReparsePoint)!=0||
           fed is null||empty is null||fed==empty||!Valid(fed)||!Valid(empty)||
           digest is null||!Regex.IsMatch(digest,@"^[A-F0-9]{64}$"))return;
        using var input=File.OpenRead(quick);
        if(Convert.ToHexString(SHA256.HashData(input))!=digest)return;
        if(Env("BUY_PLAN")!="5x2"||
           !StringComparer.OrdinalIgnoreCase.Equals(Environment.GetEnvironmentVariable("LEB052_CIVIC_LAB_ROOT"),Lab))return;
        ctx.AddSystem("leb052-flour-paid-input",_=>new Paid(ctx.Log,save,fed,empty,Env("CARGO_CUT")=="PAID-TRIP1-EXTERIOR-NEVER-PUT"),SystemAnchor.End);
    }

    static bool Valid(string s)=>s.Length is >0 and <=150&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.' or ':');
    static bool Recipe(Machine? m)=>m is {Data:{Unattended:false,IsProducer:true,IsResearch:false,IsFuelGenerator:false,MaxOperators:1,IsConsumer:false},
        Farm:null,Craft:null,Output:{} output,Inputs.Length:1}&&m.Inputs[0].Rate==Units&&m.Inputs[0].Takes(Wheat)&&output.Recipe.Item==Flour;
    static bool NativeTown(World w,out PopulationData pd,out TownSite town,out int owner)
    {
        pd=null!;town=null!;owner=-1;
        if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
           p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } t])return false;
        int n=p.FactionOfSite(t.Index);
        if(n<0||n==w.Player.Faction||p.FactionId(n)!=Owner)return false;
        pd=p;town=t;owner=n;return true;
    }
    static bool Exact(World w,BuildSite? b,TownSite t,int owner)=>b is {TownBuilt:true,Complete:true,Destroyed:false,Stowed:false}&&
        b.Record==Silo&&b.Owner==owner&&b.TownSiteIndex==t.Index&&w.ActiveZones?.Contains(b.Zone)==true;
    static bool Selected(World w,out CharacterId actor,out int index,out Inventory bag)
    {
        actor=CharacterId.None;index=-1;bag=null!;
        var pl=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(id=>w.Characters.TryResolveNext(id,out var i)&&
           w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
        if(pl is not [{ } id]||w.Players.Seats[0].Selection.Distinct().ToArray() is not [{ } selected]||selected!=id||
           !w.Characters.TryResolveNext(id,out int slot)||w.Characters.Cold(slot) is not
           {RecordId:Actor,IsPlayer:true,InCombat:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} inv})return false;
        actor=id;index=slot;bag=inv;return true;
    }
    static int Claims(World w,string key)
    {
        int n=0;
        for(int i=0;i<w.Characters.HighWater;i++)if(w.Characters.Cold(i) is {} c)n+=c.Jobs.Count(j=>j.Site==key);
        foreach(var p in w.Platoons.All)
            if(p.State.ToString()=="Unloaded"&&p.Stored is {} archived)
                foreach(var member in archived.Members)n+=member.Cold.Jobs.Count(j=>j.Site==key);
        return n;
    }
    static bool Empty(Machine m)=>m.Inputs[0].Count==0&&m.Inputs[0].Level==0&&m.Output!.Count==0&&m.Operators==0;

    static Vector3[] Plots(World w,Vector3 origin,Vector3 city,Vector3[]? candidates=null,Vector3? preselected=null)
    {
        var result=new List<Vector3>(2);
        if(preselected is {} first)result.Add(first);
        var regular=from radius in new[]{86f,110f,140f,165f,194f,218f}
                    from j in Enumerable.Range(0,12)
                    let angle=j*MathF.PI/6
                    select origin+radius*new Vector3(MathF.Cos(angle),0,MathF.Sin(angle));
        foreach(var aimed in candidates??regular.ToArray())
        {

            if(!WalkableSpots.Nearest(w.Walkability,Flat(aimed),out var point,14)||
               WalkableSpots.GroundLevel(w.Walkability,point) is not {} y||MathF.Abs(y-aimed.Y)>10||
               Vector2.DistanceSquared(point,Flat(city))>620*620||w.ActiveZones?.Contains(WorldLayout.ZoneOf(point.X,point.Y))!=true||
               w.Buildings.All.Any(b=>Vector2.DistanceSquared(Flat(b.Position),point)<75*75)||
               result.Any(b=>Vector2.DistanceSquared(Flat(b),point)<100*100))continue;
            var target=new Vector3(point.X,y,point.Y);
            if(!Outdoor(w,target))continue;
            bool clear=true;
            foreach(var off in new[]{new Vector2(26,0),new Vector2(-26,0),new Vector2(0,26),new Vector2(0,-26)})
            {
                var q=point+off;
                if(!w.Walkability.TryStand(q.X,q.Y,y,out float h)||MathF.Abs(h-y)>8||!Outdoor(w,new(q.X,h,q.Y))){clear=false;break;}
            }
            if(!clear)continue;
            var route=w.Walkability.FindPath(origin,target);
            if(!route.Found||route.Unreachable||route.IsProvisional||route.Points.Count==0||Vector3.Distance(route.Points[^1],target)>3f)continue;
            result.Add(target);
            if(candidates is not null||result.Count==2)return result.ToArray();
        }
        return [];
    }

    static bool DepositSurface(World w,Vector3 here,Vector3 station)=>
        Outdoor(w,here)&&Outdoor(w,station)&&Vector3.Distance(here,station)<=42&&
        MathF.Abs(here.Y-station.Y)<=10&&w.Walkability.IsOnSurface(here.X,here.Z,here.Y);

    static bool PathTo(World w,Vector3 from,Vector3 target)
    {
        var path=w.Walkability.FindPath(from,target);
        return path.Found&&!path.Unreachable&&!path.IsProvisional&&path.Points.Count!=0&&Vector3.Distance(path.Points[^1],target)<=3;
    }

    static (CharacterId Id,Vector3 At) NativeWitness(World w,int owner)
    {
        var c=w.Characters;
        for(int i=0;i<c.HighWater;i++)
        {
            if(c.Cold(i) is not {RecordId:"54021-rebirth.mod",IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} npc||
               npc.Faction!=owner||npc.Age<0.9f||npc.OrderQueue.Count!=0||npc.Operating||
               npc.Running?.Row.ToString()!="StayInHome"||!npc.Carrying.IsNone||!npc.CarriedBy.IsNone||CarrySystem.Asleep(c,i)||
               w.Squads.Find(npc.SquadId) is not {Shop:null} team||team.Ai?.Contract is not null||
               team.Faction!=owner||!team.Members.Contains(c.IdOf(i))||!c.IsAlive(c.IdOf(i))||
               !c.TryResolveNext(c.IdOf(i),out int slot)||slot!=i)continue;
            var at=c.Next[i].Position;
            if(Vector3.Distance(at,new(53607.20f,1034.24f,-94896.97f))<=90&&
               w.ActiveZones?.Contains(WorldLayout.ZoneOf(at.X,at.Z))==true&&Outdoor(w,at)&&
               string.IsNullOrEmpty(w.Walkability.InteriorNear(at,8)))return(c.IdOf(i),at);
        }
        return(CharacterId.None,default);
    }

    sealed class Seed(Action<string> log,string save,bool nearCohort):ITickSystem,IWorldReady
    {
        bool enabled,terminal;
        long next;
        string latest="no exact town or observer";
        public void Ready(World w,bool fromSave)=>enabled=!fromSave&&Local(w)&&string.IsNullOrEmpty(w.Start.SaveFolder)&&!Directory.Exists(save);
        void Fail(string s){terminal=true;log("FLOUR_INPUT052_SEED_END pass=False "+s);}
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<600||w.Tick<next)return;
            next=w.Tick+300;
            if(w.Tick>9500){Fail("no safe exact empty silo pair plot; last="+latest);return;}
            if(!NativeTown(w,out _,out var town,out int owner)||!Selected(w,out _,out int i,out _)||
               w.SystemOf<ConstructionSystem>() is not {} construction||construction.Data(Silo) is null||
               w.SystemOf<ProductionSystem>() is not {} power)return;
            var from=w.Characters.Next[i].Position;
            if(!Outdoor(w,from)||Vector2.Distance(Flat(from),Flat(town.Position))>580)return;
            Vector3[] plots;
            var witness=NativeWitness(w,owner);
            if(nearCohort)
            {
                if(witness.Id.IsNone){latest="no exact eligible local native 54021 exterior civilian";return;}
                latest="candidate seen; no bounded safe outdoor plot/bridge route";
                Vector3 bridge=new(53483.7f,1006.8246f,-94754.414f);
                var targets=(from x in new[]{53638f,53627f,53616f}
                             from z in new[]{-94847f,-94862f,-94877f,-94892f}
                             select new Vector3(x,1034,z)).ToArray();
                plots=[];
                foreach(var target in targets)
                {
                    if(Plots(w,from,town.Position,[target]) is not [var fedPlot])continue;
                    if(Vector3.Distance(witness.At,fedPlot)>250||MathF.Abs(witness.At.Y-fedPlot.Y)>20||
                       !string.Equals(w.Walkability.InteriorNear(witness.At,8),w.Walkability.InteriorNear(fedPlot,8),StringComparison.Ordinal)||
                       !PathTo(w,witness.At,fedPlot)||!w.Walkability.TryStand(bridge.X,bridge.Z,bridge.Y,out float height)||MathF.Abs(height-bridge.Y)>8||
                       !w.Walkability.TryStand(fedPlot.X+26,fedPlot.Z,fedPlot.Y,out float approachY)||MathF.Abs(approachY-fedPlot.Y)>8||
                       !DepositSurface(w,new(fedPlot.X+26,approachY,fedPlot.Z),fedPlot)||
                       !PathTo(w,new(bridge.X,height,bridge.Z),new(fedPlot.X+26,approachY,fedPlot.Z)))continue;
                    latest="candidate and fed plot resolved; no separated empty twin plot";
                    plots=Plots(w,from,town.Position,preselected:fedPlot);
                    if(plots.Length==2)break;
                }
            }
            else plots=Plots(w,from,town.Position);
            if(plots.Length!=2)return;
            var before=w.Buildings.All.Select(b=>b.Id).ToHashSet(StringComparer.Ordinal);
            terminal=true; // Never attempt another construction after this one bounded QA placement.
            construction.Inputs(w,[new DebugPlacePlayerBuildings(plots.Select(p=>new PlannedBuilding(Silo,p,Quaternion.Identity){TownOwned=true}).ToArray()){Tick=w.Tick}]);
            var added=w.Buildings.All.Where(b=>!before.Contains(b.Id)).ToArray();
            if(added.Length!=2){Fail("native placement did not create exactly two test sites");return;}
            var sites=plots.Select(p=>added.SingleOrDefault(b=>Vector3.Distance(b.Position,p)<=5)).ToArray();
            if(sites[0] is not {} a||sites[1] is not {} b||a.Id==b.Id||!Exact(w,a,town,owner)||!Exact(w,b,town,owner))
            {Fail("native town ownership/position did not match");return;}
            if(nearCohort)
            {
                if(!w.Walkability.TryStand(a.Position.X+26,a.Position.Z,a.Position.Y,out float rimY)||
                   !DepositSurface(w,new(a.Position.X+26,rimY,a.Position.Z),a.Position))
                {Fail("new placed silo does not retain exact outdoor east deposit surface");return;}
                if(!Outdoor(w,a.Position)||Vector3.Distance(witness.At,a.Position)>250||MathF.Abs(witness.At.Y-a.Position.Y)>20||
                   !string.Equals(w.Walkability.InteriorNear(witness.At,8),w.Walkability.InteriorNear(a.Position,8),StringComparison.Ordinal))
                {Fail("native civilian geometry no longer matches placed station");return;}
                log(FormattableString.Invariant($"FLOUR_INPUT052_NEAR_COHORT tick={w.Tick} candidate={witness.Id} record=54021-rebirth.mod candidateX={witness.At.X:R} candidateY={witness.At.Y:R} candidateZ={witness.At.Z:R} fed={a.Id} distance={Vector3.Distance(witness.At,a.Position):F2} noWorkerAssignment=True"));
            }
            var fed=power.Ensure(w,a);var empty=power.Ensure(w,b);
            if(!Recipe(fed)||!Recipe(empty)||!Empty(fed!)||!Empty(empty!)||Claims(w,a.Id)!=0||Claims(w,b.Id)!=0)
            {Fail("new test silos do not certify empty no-power native batch and no jobs");return;}
            log(FormattableString.Invariant($"FLOUR_INPUT052_SEED_END pass=True town={Town} owner={owner} fed={a.Id} empty={b.Id} fedX={a.Position.X:R} fedY={a.Position.Y:R} fedZ={a.Position.Z:R} emptyX={b.Position.X:R} emptyY={b.Position.Y:R} emptyZ={b.Position.Z:R} input=0/0 output=0/0 jobs=0/0 debugEmptyGeometryOnly=True noEnergy=True tick={w.Tick}"));
        }
    }

    static bool PlainWheat(ItemInstance x)=>x.Record==Wheat&&x.Type==FcsRecordType.Item&&x.ItemFunction==0&&x.StackLimit==1&&
        !x.Unique&&!x.Death&&!x.IsLocked&&!x.LockedOn&&x.Lock is null&&x.Contents is null&&x.Mark.Equals(StolenMark.None)&&
        x.Width>0&&x.Height>0&&float.IsFinite(x.Quality)&&x.Charges==1&&x.MaxCharges==1&&x.ChargeFraction is null&&
        x.LimbDamage==0&&x.LimbWear==0&&x.LimbStun==0;
    static string Finger(ItemInstance x)=>JsonSerializer.Serialize(new{x.Record,x.Type,x.MaterialId,x.CompanyId,x.ColourId,x.Tags,x.ModTag,x.Level,x.Quality,
        x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,x.ItemFunction,x.Width,x.Height,x.StackLimit,x.Charges,x.MaxCharges});
    static string Pack(Inventory g)=>string.Join("\n",g.All().Where(x=>x.Record!=Wheat)
        .Select(x=>JsonSerializer.Serialize(new{Variant=Finger(x),x.Section,x.X,x.Y,x.Quantity,Mark=x.Mark.ToString()})).OrderBy(x=>x,StringComparer.Ordinal));
    static ItemInstance[] Grain(Inventory g)=>g.All().Where(x=>x.Record==Wheat).Take(129).ToArray();

    static string CargoDigest(string text)=>Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
    static string Cargo(ItemInstance[] goods)=>CargoDigest(string.Join("\n",goods.Select(x=>JsonSerializer.Serialize(new{Variant=Finger(x),
        x.Section,x.X,x.Y,x.Quantity})).OrderBy(x=>x,StringComparer.Ordinal)));

    static string PersistedRow(string record,string? material,string? company,string? colour,string? modTag,int level,
        float quality,string? crafter,string? clan,string? players,string? uniform,int function,
        string section,int x,int y,int quantity,float charges)=>
        JsonSerializer.Serialize(new{record,material=material??"",company=company??"",colour=colour??"",modTag=modTag??"",
            level,quality,crafter=crafter??"",clan=clan??"",players=players??"",uniform=uniform??"",function,section,x,y,quantity,charges});
    static string DiskDigest(IEnumerable<string> rows)=>CargoDigest(string.Join("\n",rows.OrderBy(x=>x,StringComparer.Ordinal)));
    static string DiskProjection(ItemInstance[] rows)=>DiskDigest(rows.Select(x=>PersistedRow(x.Record,x.MaterialId,x.CompanyId,x.ColourId,
        x.ModTag,x.Level,x.Quality,x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,(int)x.ItemFunction,x.Section,x.X,x.Y,x.Quantity,x.Charges)));
    static bool DiskCargo(string slot,string expected)
    {
        try
        {
            foreach(var dir in Directory.EnumerateDirectories(slot))
            {
                if(!Plain(dir)||Directory.EnumerateDirectories(dir).Any())return false;
                if(Directory.EnumerateFiles(dir).Any(f=>(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0))return false;
            }
            if(Directory.EnumerateFiles(slot).Any(f=>(File.GetAttributes(f)&FileAttributes.ReparsePoint)!=0))return false;
            var disk=SaveGame.Load(slot);
            if(disk.Problems.Count!=0||disk.RejectedFiles.Count!=0||
               disk.Platoons.Where(p=>p.FactionId=="204-gamedata.base").Take(2).ToArray() is not [var squad]||
               squad.Characters is not [var actor]||actor.RecordId!=Actor||actor.OwnerFactionId!=squad.FactionId||
               squad.File is not {} file||actor.Inventory is not {} inv||!Finite(actor.Position)||
               Vector2.Distance(Flat(actor.Position),new Vector2(53084.754f,-95074.84f))>27)return false;
            var rows=SaveInventory.Read(file,inv).Where(x=>x.BaseId==Wheat).ToArray();
            if(rows.Length!=2||rows.Any(x=>x.Quantity!=1||x.Death||x.Unique||x.Lock is not null||
               !string.IsNullOrEmpty(x.StolenFrom)||x.Contents is {Count:>0}||x.Charges!=1)||
               rows.Select(x=>(x.Section,x.X,x.Y)).Distinct().Count()!=2)return false;
            return DiskDigest(rows.Select(x=>PersistedRow(x.BaseId,x.MaterialId,x.CompanyId,x.ColourId,x.ModTag,x.Level,x.Quality,
                x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,x.ItemFunction,x.Section,x.X,x.Y,x.Quantity,x.Charges)))==expected;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {return false;}
    }

    sealed class ColdCargo(Action<string> log,string save,string cargo,string other,long purse):IWorldReady
    {
        bool enabled;
        long first=-1;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&Local(w)&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        public void SlowWorld(World w)
        {
            if(!enabled)return;
            if(!Local(w)||!Selected(w,out _,out int i,out var bag))
            {
                if(first>=0){enabled=false;log("FLOUR_INPUT052_CARGO_COLD pass=False exact actor lost");}
                return;
            }
            var goods=Grain(bag);
            var position=w.Characters.Next[i].Position;
            if(goods.Length!=2||goods.Any(x=>x.Quantity!=1||!PlainWheat(x)||!bag.Items.Contains(x))||
               Cargo(goods)!=cargo||CargoDigest(Pack(bag))!=other||w.Player.Money!=purse||
               !Outdoor(w,position)||Vector2.Distance(Flat(position),new Vector2(53084.754f,-95074.84f))>27)
            {enabled=false;log("FLOUR_INPUT052_CARGO_COLD pass=False live bag or spawn mismatch");return;}
            if(first<0){first=w.Tick;return;}
            if(w.Tick-first<600)return;
            enabled=false;log($"FLOUR_INPUT052_CARGO_COLD pass=True first={first} tick={w.Tick} units=2 cargo={cargo} purse={purse} readOnly=True");
        }
    }

    sealed class Paid(Action<string> log,string save,string fedId,string emptyId,bool cargoCut):ITradeObserver,IWorldReady
    {
        bool enabled,terminal,ready,openRequested;
        int stage,receipts,sellerSquad,credited,pending,puts,trip,acquired;
        long next,stageTick,initialMoney,originalSeller,shelf,quoted,quotedUnit,quotedWindowBuyer,quotedWindowSeller,postBuyMoney,postBuySeller,totalPaid,rootBuyer,rootSeller,rootShelf,rootUnit;
        int rawCallbacks, externalNotices, externalCredits;
        long externalSellerCats;
        long nextTransit;
        string? variant,pack,sellerRecord,sellerHomeKey,sellerRuntimeKey;
        int sellerPlatoon,sellerFaction; ulong sellerStable; long sellerPaidTick;
        Meitou.Simulation.Factions.Squad? boundLiveSeller;
        CharacterId carrier=CharacterId.None,seller=CharacterId.None;
        TradeSale? receipt;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&Local(w)&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        public void Traded(World w,in TradeSale sale)
        {
            if(!enabled||terminal)return;
            bool expected=stage==1&&sale.Buyer.Character==carrier&&sale.Seller.Character==seller&&sale.Record==Wheat;
            if(!expected)
            {
                bool exactStoreParty=sale.Seller.Squad==sellerSquad&&sale.Seller.Faction==sellerFaction&&SellerBuilding(sale.Site);
                if(!seller.IsNone&&(exactStoreParty||sale.Seller.Character==seller||sale.Buyer.Character==seller)&&externalNotices++<32)
                {
                    long? balance=null;
                    string resolved="not-evaluated";
                    bool valid=variant is not null&&stage!=1&&exactStoreParty&&sale.Seller.Character.IsNone&&
                        (int)sale.Kind==0&&sale.Delivered&&!sale.Buyback&&sale.Units==1&&sale.Price>0&&sale.Price<=1000000&&
                        sale.Record!=Wheat&&sale.Buyer.Character!=carrier&&!sale.Buyer.Character.IsNone&&
                        w.Characters.TryResolveNext(sale.Buyer.Character,out int i)&&
                        w.Characters.Cold(i) is {IsPlayer:false} shopper&&shopper.SquadId==sale.Buyer.Squad&&shopper.Faction==sale.Buyer.Faction&&
                        sale.Buyer.Squad!=sellerSquad&&externalCredits<32;
                    if(valid)balance=SellerWallet(w,out resolved);
                    bool matched=valid&&balance==rootSeller+totalPaid+externalSellerCats+sale.Price&&
                        w.Player.Money==rootBuyer-totalPaid;
                    if(matched){externalSellerCats+=sale.Price;externalCredits++;}
                    log("FLOUR_INPUT052_VENDOR_EVENT "+JsonSerializer.Serialize(new{tick=w.Tick,sale.Tick,
                        buyer=sale.Buyer.Character.ToString(),buyerSquad=sale.Buyer.Squad,sellerActor=sale.Seller.Character.ToString(),
                        sellerEventSquad=sale.Seller.Squad,sellerEventFaction=sale.Seller.Faction,sale.Site,sale.Record,
                        sale.Units,sale.Price,kind=sale.Kind.ToString(),sale.Delivered,sale.Buyback,exactStoreParty,
                        actualSeller=balance,resolved,matched,attributedCats=externalSellerCats}));
                }
                return;
            }
            rawCallbacks++;
            log("FLOUR_INPUT052_BUY_CALLBACK "+JsonSerializer.Serialize(new{tick=w.Tick,receiptTick=sale.Tick,
                kind=sale.Kind.ToString(),sale.Units,sale.Price,actualUnit=sale.Units>0?(decimal?)sale.Price/sale.Units:null,
                sale.Delivered,sale.Buyback,buyer=sale.Buyer.Character.ToString(),seller=sale.Seller.Character.ToString(),
                quotedUnit,quotedTotal=quoted,buyerAtCallback=w.Player.Money,rawCallbacks}));
            if(sale.Kind==TradeSaleKind.WindowBuy&&!sale.Buyback&&sale.Delivered)
            {receipts++;receipt=sale;}
        }
        void End(string s){terminal=true;log("FLOUR_INPUT052_END "+s);}
        static string Digest(string s)=>Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(s)));
        static object ItemNote(ItemInstance x)=>new{x.Record,x.Quantity,x.Section,x.X,x.Y,x.Quality,x.StackLimit,x.Width,x.Height,
            x.Charges,x.MaxCharges,chargeBar=x.ChargeFraction is not null,stolen=x.StolenFrom,mark=x.Mark.ToString(),
            plain=PlainWheat(x),variant=Digest(Finger(x)),canonical=JsonSerializer.Deserialize<JsonElement>(Finger(x))};
        static object Rows(Inventory grid)=>Grain(grid).Select(ItemNote).ToArray();
        bool SellerBuilding(string? key)=>VendorAlias(key)&&
            (key==sellerHomeKey||key==sellerRuntimeKey||
             (VendorAlias(sellerHomeKey)||VendorAlias(sellerRuntimeKey)));
        long? SellerWallet(World w,out string reason)
        {
            if(!NativeTown(w,out _,out var town,out int owner)||owner!=sellerFaction||
               town.Buildings.Where(h=>VendorAlias(h.Key)||VendorAlias(h.RuntimeKey)).Take(2).ToArray() is not [{ } home]||
               home.Key!=sellerHomeKey||home.RuntimeKey!=sellerRuntimeKey||w.Fixtures.IsDestroyed(home))
            {reason="exact-authored-store-not-resolved";return null;}
            var live=w.Squads.Find(sellerSquad);
            var matches=w.Squads.All.Where(s=>s.Faction==sellerFaction&&SellerBuilding(s.Shop?.Building)).Take(2).ToArray();
            if(live is not null)
            {
                if(matches is not [{ } unique]||!ReferenceEquals(live,unique)||live.PlatoonId!=sellerPlatoon||
                   !w.Characters.TryResolveNext(live.Leader,out int leader)||w.Characters.Cold(leader) is not {} cc||
                   cc.RecordId!=sellerRecord||cc.Faction!=sellerFaction||cc.Medical is not {Dead:false}||
                   !live.Members.Contains(live.Leader)||
                   (sellerStable!=0?cc.LastingId.Value!=sellerStable:
                     !ReferenceEquals(live,boundLiveSeller)||live.Leader!=seller))
                {reason="live-squad-or-merchant-unbound";return null;}
                reason=sellerStable==0?"same-canonical-live-squad-and-actor":"exact-live-squad-lasting-actor";
                return live.Money;
            }
            if(matches.Length!=0){reason="other-live-squad-claims-authored-store";return null;}
            if(sellerPlatoon<=0){reason="canonical-live-squad-absent-and-no-bound-platoon";return null;}
            if(w.Platoons.Find(sellerPlatoon) is not {Stored:{} st} p||p.State.ToString()!="Unloaded")
            {reason="bound-platoon-not-unloaded-or-no-stored-snapshot";return null;}
            if(sellerPaidTick<=0||st.StoredTick<sellerPaidTick||p.Faction!=sellerFaction||p.SquadId!=sellerSquad||st.SquadId!=sellerSquad||!SellerBuilding(st.Shop?.Building)||
               st.Members.Count(m=>(sellerStable==0||m.Cold.LastingId.Value==sellerStable)&&m.Cold.RecordId==sellerRecord&&
                   m.Cold.Faction==sellerFaction&&m.Cold.Medical is {Dead:false})!=1)
            {reason="stored-shop-squad-or-merchant-unbound";return null;}
            reason="same-native-platoon-unloaded-store-squad";return p.Money;
        }        bool Purses(World w,long expectedBuyer,long expectedSeller,string checkpoint)
        {
            var balance=SellerWallet(w,out string reason);
            var ok=w.Player.Money==expectedBuyer&&balance==expectedSeller;
            log("FLOUR_INPUT052_PURSE "+JsonSerializer.Serialize(new{tick=w.Tick,trip=trip+1,checkpoint,ok,
                expectedBuyer,actualBuyer=w.Player.Money,expectedSeller,actualSeller=balance,resolution=reason,
                qaPaid=totalPaid,verifiedSeparateSellerCredits=externalSellerCats,creditedEvents=externalCredits,disposition=balance is null?"unverifiable":balance==expectedSeller?"unchanged":"actual-balance-drift",
                actor=seller.ToString(),sellerStable,sellerRecord,sellerSquad,sellerPlatoon,sellerFaction,sellerHomeKey,sellerRuntimeKey}));
            return ok;
        }
        void Transit(World w,object facts)
        {
            if(w.Tick<nextTransit)return;
            nextTransit=w.Tick+300;
            log("FLOUR_INPUT052_TRANSIT "+JsonSerializer.Serialize(new{tick=w.Tick,trip=trip+1,stage,stageTick,puts,facts}));
        }
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<next||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+30;
            if(w.Tick>39000||(stage is 1 or 3)&&w.Tick-stageTick>360||stage==2&&w.Tick-stageTick>5400){End($"pass=False bounded wait stage={stage} receipts={receipts} noRetry=True");return;}
            bool hasTown=NativeTown(w,out _,out var town,out int owner);
            bool selected=Selected(w,out var actor,out int i,out var bag);
            var production=w.SystemOf<ProductionSystem>();
            var a=w.Buildings.Find(fedId);
            var b=w.Buildings.Find(emptyId);
            bool exactFed=hasTown&&a is not null&&Exact(w,a,town,owner);
            bool exactTwin=hasTown&&b is not null&&Exact(w,b,town,owner);
            if(!hasTown||!selected||production is null||a is null||b is null||!exactFed||!exactTwin)
            {
                if(stage==2)Transit(w,new{hasTown,selected,production=production is not null,fed=a is not null,twin=b is not null,exactFed,exactTwin});
                return;
            }
            if(carrier.IsNone)carrier=actor;else if(carrier!=actor){End("pass=False exact actor changed");return;}
            var here=w.Characters.Next[i].Position;
            var fed=w.Machines.Find(fedId);var twin=w.Machines.Find(emptyId);
            if(!ready)
            {
                // Create only engine-native views for already empty complete QA geometry.
                // No input/output or energy field is ever written by this fixture.
                fed??=production.Ensure(w,a);twin??=production.Ensure(w,b);
                if(!Recipe(fed)||!Recipe(twin)||!Empty(fed!)||!Empty(twin!)||Claims(w,fedId)!=0||Claims(w,emptyId)!=0||Grain(bag).Length!=0)
                {End("pass=False manifest not virgin exact paired silo input and source pack");return;}
                pack=Pack(bag);ready=true;
                log($"FLOUR_INPUT052_READY town={Town} owner={owner} fed={fedId} empty={emptyId} input=0/0 output=0/0 jobs=0/0");
            }
            if(!Recipe(fed)||!Recipe(twin)||!Empty(twin!)||Claims(w,emptyId)!=0||Pack(bag)!=pack)
            {End("pass=False recipe/control or unrelated pack diverged");return;}
            var goods=Grain(bag);
            if(stage<3&&(fed!.Inputs[0].Count!=credited||fed.Inputs[0].Level!=0||fed.Output!.Count!=0||
               fed.Operators!=0||Claims(w,fedId)!=0))
            {End("pass=False exact target had work/stock before purchased handoff");return;}
            if(stage==0)
            {
                if(goods.Length!=0||trip>=Trips||credited!=acquired||credited!=trip*TripUnits){End("pass=False preowned wheat or invalid serialized trip");return;}
                if(w.SystemOf<TradeSystem>() is not {} trade||town.Buildings.Where(h=>VendorAlias(h.Key)||VendorAlias(h.RuntimeKey)).
                    Take(2).ToArray() is not [{ } shopHome]||w.Fixtures.IsDestroyed(shopHome))return;
                var vendors=w.Squads.All.Where(s=>s.Faction==owner&&VendorAlias(s.Shop?.Building)).Take(2).ToArray();
                if(vendors is not [{ } shop]||shop.Shop is not {} stock||
                   !w.Characters.TryResolveNext(shop.Leader,out int si)||
                   w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false},InCombat:false} sellerNative)return;
                var there=w.Characters.Next[si].Position;
                if(!Finite(here)||!Finite(there)||Vector3.Distance(here,there)>45||
                   !VendorAlias(w.Walkability.InteriorNear(here,1f))||!VendorAlias(w.Walkability.InteriorNear(there,1f)))return;
                if(seller.IsNone)
                {
                    seller=shop.Leader;sellerSquad=shop.Id;sellerPlatoon=shop.PlatoonId;sellerFaction=owner;
                    sellerStable=sellerNative.LastingId.Value;sellerRecord=sellerNative.RecordId;
                    sellerHomeKey=shopHome.Key;sellerRuntimeKey=shopHome.RuntimeKey;boundLiveSeller=shop;
                    var canonical=w.Squads.Find(sellerSquad);
                    var p=sellerPlatoon>0?w.Platoons.Find(sellerPlatoon):null;
                    log("FLOUR_INPUT052_VENDOR_BIND "+JsonSerializer.Serialize(new{tick=w.Tick,town=Town,owner,shopBuilding=stock.Building,
                        authoredKey=sellerHomeKey,runtimeKey=sellerRuntimeKey,actor=seller.ToString(),sellerStable,sellerRecord,
                        sellerSquad,sellerPlatoon,rosterMember=shop.Members.Contains(seller),canonical=ReferenceEquals(shop,canonical),
                        platoonState=p?.State.ToString(),platoonSquad=p?.SquadId,platoonStoredSquad=p?.Stored?.SquadId,platoonMoney=p?.Money,
                        crossColdActorProof=false}));
                    if(!SellerBuilding(stock.Building)||!ReferenceEquals(shop,canonical)||!shop.Members.Contains(seller)||
                       (sellerPlatoon>0&&(p is null||p.SquadId!=sellerSquad||p.Faction!=owner)))
                    {End("pass=False exact vendor lacks canonical economic actor or authored building identity");return;}
                }
                if(sellerSquad!=shop.Id||sellerPlatoon!=shop.PlatoonId||sellerStable!=sellerNative.LastingId.Value||
                   sellerRecord!=sellerNative.RecordId||!SellerBuilding(stock.Building)||
                   sellerHomeKey!=shopHome.Key||sellerRuntimeKey!=shopHome.RuntimeKey||
                   (sellerStable==0&&(!ReferenceEquals(shop,boundLiveSeller)||seller!=shop.Leader)))
                {End("pass=False exact vendor economic identity changed");return;}
                seller=shop.Leader;                if(!openRequested)
                {
                    openRequested=true;
                    w.Commands.Enqueue(new OpenTrade(carrier,seller){Tick=w.Tick+1});
                    return;
                }
                if(trade.PublishTrade(w,w.Players.Seats[0]) is not {} view||view.Trader!=seller||view.Customer!=carrier)return;
                if(Grain(stock.Stock) is not [{ } original]||original.Quantity<TripUnits||!PlainWheat(original))
                {End("pass=False seller lacks one exact extant plain native 2+ wheat source");return;}
                var offers=view.Stock.Where(x=>x.Record==Wheat&&x.Quantity==original.Quantity&&x.Quality==original.Quality&&
                   !x.Stolen&&x.UnitPrice>0&&x.UnitPrice<=MaxEach).Take(2).ToArray();
                if(offers is not [{ } row]||w.Player.Money<row.UnitPrice*TripUnits){End("pass=False exact native quote exceeds authorization/cats");return;}
                string nowVariant=Finger(original);
                if(trip==0)
                {
                    variant=nowVariant;rootShelf=original.Quantity;rootBuyer=w.Player.Money;rootSeller=shop.Money;rootUnit=row.UnitPrice;
                    if(rootShelf<Units){End("pass=False initial shelf does not cover five exact two-unit purchases");return;}
                }
                if(nowVariant!=variant||row.UnitPrice!=rootUnit||original.Quantity!=rootShelf-acquired||
                   w.Player.Money!=rootBuyer-totalPaid||shop.Money!=rootSeller+totalPaid+externalSellerCats)
                {End("pass=False exact seller stock, variant, or cumulative purses changed before trip");return;}
                shelf=original.Quantity;initialMoney=w.Player.Money;originalSeller=shop.Money;
                quotedUnit=row.UnitPrice;quoted=quotedUnit*TripUnits;quotedWindowBuyer=view.PlayerMoney;quotedWindowSeller=view.ShopMoney;
                receipts=0;rawCallbacks=0;receipt=null;stage=1;stageTick=w.Tick;
                log("FLOUR_INPUT052_BUY_QUOTE "+JsonSerializer.Serialize(new{tick=w.Tick,trip=trip+1,requested=TripUnits,
                    token=row.Token.ToString(),rowQty=row.Quantity,rowQuality=row.Quality,quotedUnit,quotedTotal=quoted,
                    physicalShelf=shelf,shelfRows=Rows(stock.Stock),buyerMoney=initialMoney,sellerSquadMoney=originalSeller,
                    windowBuyer=quotedWindowBuyer,windowSeller=quotedWindowSeller,carrierRows=Rows(bag),packDigest=Digest(pack!)}));
                w.Commands.Enqueue(new BuyItem(row.Token,TripUnits){Tick=w.Tick+1,Into=carrier});
                return;
            }
            if(stage==1)
            {
                if(receipt is not {} sale)
                {
                    if(rawCallbacks!=0){End("pass=False native callback did not authorize a delivered non-buyback WindowBuy noRetry=True");}
                    return;
                }
                var vendors=w.Squads.All.Where(s=>s.Id==sellerSquad&&s.Leader==seller&&VendorAlias(s.Shop?.Building)).Take(2).ToArray();
                if(vendors is not [{ } v]||v.Shop is not {} shop)return;
                var window=w.SystemOf<TradeSystem>()?.PublishTrade(w,w.Players.Seats[0]);
                bool sameWindow=window is not null&&window.Trader==seller&&window.Customer==carrier;
                long afterShelf=Grain(shop.Stock).Sum(x=>(long)x.Quantity);
                long afterBag=goods.Sum(x=>(long)x.Quantity);
                bool exactReceipt=receipts==1&&rawCallbacks==1&&sale.Units==TripUnits&&sale.Price==quoted;
                bool exactBuyer=initialMoney-w.Player.Money==quoted;
                bool exactSeller=v.Money-originalSeller==quoted;
                bool exactStock=shelf-afterShelf==TripUnits, exactPack=afterBag==TripUnits;
                bool exactVariant=goods.All(x=>PlainWheat(x)&&Finger(x)==variant);
                log("FLOUR_INPUT052_BUY_SETTLE "+JsonSerializer.Serialize(new{tick=w.Tick,receiptTick=sale.Tick,
                    receiptKind=sale.Kind.ToString(),sale.Units,sale.Price,quotedUnit,quotedTotal=quoted,receipts,rawCallbacks,
                    shelfBefore=shelf,shelfAfter=afterShelf,shelfRows=Rows(shop.Stock),buyerPackQty=afterBag,
                    buyerPackStacks=goods.Length,buyerPackRows=Rows(bag),unchangedOtherPack=Pack(bag)==pack,
                    buyerBefore=initialMoney,buyerAfter=w.Player.Money,sellerBefore=originalSeller,sellerAfter=v.Money,
                    windowBuyerBefore=quotedWindowBuyer,windowSellerBefore=quotedWindowSeller,
                    windowBuyerAfter=sameWindow?(long?)window!.PlayerMoney:null,windowSellerAfter=sameWindow?(long?)window!.ShopMoney:null,
                    exactReceipt,exactBuyer,exactSeller,exactStock,exactPack,exactVariant,noRetry=true}));
                // The native Buy applies inventory and both selected purse effects before ReportDeal.
                // A delivered short/altered result is not pending settlement and is never retried.
                if(!exactReceipt||!exactBuyer||!exactSeller||!exactStock||!exactPack||!exactVariant)
                {End($"pass=False purchase not reconciled receipt={exactReceipt} buyer={exactBuyer} seller={exactSeller} shelf={exactStock} pack={exactPack} variant={exactVariant} noRetry=True");return;}
                if(goods.Length!=TripUnits||goods.Any(x=>x.Quantity!=1||!bag.Items.Contains(x)))
                {End($"pass=False actual two paid units did not occupy two exact native main-grid cells; stacks={goods.Length} noRetry=True");return;}
                acquired+=TripUnits;totalPaid+=quoted;
                sellerPaidTick=sale.Tick;postBuyMoney=w.Player.Money;postBuySeller=v.Money;
                w.Commands.Enqueue(new CloseTrade(){Tick=w.Tick+1});
                stage=2;stageTick=w.Tick;
                log(FormattableString.Invariant($"FLOUR_INPUT052_PAID actor={Actor} vendor={Shop} sku={Wheat} trip={trip+1}/5 paid={quoted} totalPaid={totalPaid} sellerStock={shelf}->{shelf-TripUnits} carrier=0->2 packs={goods.Length} fed={fedId} fedX={a.Position.X:R} fedY={a.Position.Y:R} fedZ={a.Position.Z:R} oneNativeSale=True"));
                return;
            }
            if(stage==2)
            {
                if(goods.Length==0||goods.Sum(x=>x.Quantity)!=acquired-credited||
                   goods.Any(x=>!PlainWheat(x)||x.Quantity!=1||Finger(x)!=variant||!bag.Items.Contains(x)))
                {End("pass=False exact paid pack differs from remaining measured batch");return;}
                if(cargoCut)
                {
                    bool paid=trip==0&&puts==0&&credited==0&&receipts==1&&rawCallbacks==1&&acquired==2&&
                        quoted>0&&totalPaid==quoted&&goods.Length==2&&Pack(bag)==pack&&
                        Purses(w,postBuyMoney,rootSeller+totalPaid+externalSellerCats,"cargo-cut");
                    if(!paid){End("pass=False exact first paid cargo cut not reconciled");return;}
                    Vector3 exit=new(53084.754f,990.858f,-95074.84f);
                    if(!Outdoor(w,here)||Vector2.Distance(Flat(here),Flat(exit))>27||
                       !w.Walkability.IsOnSurface(here.X,here.Z,here.Y)||
                       !w.Walkability.TryStand(here.X,here.Z,here.Y,out float floor)||MathF.Abs(floor-here.Y)>4||
                       Vector3.Distance(here,a.Position)<=300||
                       w.Characters.Cold(i)?.OrderQueue.Count!=0)return;
                    log("FLOUR_INPUT052_CARGO_CUT "+JsonSerializer.Serialize(new{tick=w.Tick,actor=carrier.ToString(),
                        record=Actor,sku=Wheat,units=2,purse=postBuyMoney,paid=quoted,puts=0,
                        cargo=Cargo(goods),disk=DiskProjection(goods),other=CargoDigest(Pack(bag)),x=here.X,y=here.Y,z=here.Z,terminalWithoutPut=true}));
                    End("pass=True isolated paid cargo cut; no save or machine deposit by probe");
                    return;
                }
                var batch=goods.OrderBy(x=>x.Section,StringComparer.Ordinal).ThenBy(x=>x.Y).ThenBy(x=>x.X).First();
                if(!DepositSurface(w,here,a.Position))
                {
                    bool stand=w.Walkability.TryStand(here.X,here.Z,here.Y,out float standingY);
                    Transit(w,new{site=a.Id, actor=actor.ToString(), x=here.X,y=here.Y,z=here.Z,d=Vector3.Distance(here,a.Position),
                        dy=MathF.Abs(here.Y-a.Position.Y),actorOutdoor=Outdoor(w,here),siteOutdoor=Outdoor(w,a.Position),
                        actorInterior=w.Walkability.InteriorNear(here,4),siteInterior=w.Walkability.InteriorNear(a.Position,4),
                        onSurface=w.Walkability.IsOnSurface(here.X,here.Z,here.Y),stand,standingY=stand?(float?)standingY:null,
                        orderQueue=w.Characters.Cold(i)?.OrderQueue.Count});
                    return;
                }
                if(!Purses(w,postBuyMoney,rootSeller+totalPaid+externalSellerCats,"handoff"))
                {End("pass=False paid purses diverged before input or vendor no longer verifiable");return;}
                var token=new InventoryItemToken(-1,batch.Record,batch.Section,batch.X,batch.Y,batch.Quantity,batch.Quality);
                pending=batch.Quantity;puts++;stage=3;stageTick=w.Tick;
                log($"FLOUR_INPUT052_PUT_BEGIN trip={trip+1}/5 ordinal={puts} actor={carrier} tick={w.Tick}");
                w.Defer(new PutInMachine(carrier,token,fedId,Slot:0,X:-1,Count:pending){Tick=w.Tick+1});
                return;
            }
            int carried=goods.Sum(x=>x.Quantity);
            float actual=fed!.Inputs[0].Count;
            if(actual==credited&&carried==acquired-credited)return; // Await the one already-issued command; never repeat it.
            int expected=credited+pending;
            if(actual!=expected||carried!=acquired-expected||fed.Inputs[0].Level!=0||fed.Output!.Count!=0||
               goods.Any(x=>!PlainWheat(x)||Finger(x)!=variant)||!Purses(w,postBuyMoney,rootSeller+totalPaid+externalSellerCats,"handoff"))
            {End($"pass=False native put {puts} did not reconcile exactly input={actual} carried={carried} expected={expected}/{acquired-expected} noRetry=True");return;}
            if(expected<Units&&(Claims(w,fedId)!=0||fed.Operators!=0))
            {End("pass=False a partial native batch had staffing before ten; no retry");return;}
            log($"FLOUR_INPUT052_PUT ordinal={puts} requested={pending} input={credited}->{expected} carrier={acquired-credited}->{carried} tick={w.Tick}");
            credited=expected;pending=0;
            if(credited<acquired){stage=2;stageTick=w.Tick;return;}
            trip++;
            log($"FLOUR_INPUT052_TRIP_END trip={trip}/5 exactPaid=2 carrier=2->0 siloInput={credited} twinInput=0 totalPaid={totalPaid} noRetry=True tick={w.Tick}");
            if(credited!=Units){openRequested=false;stage=0;stageTick=w.Tick;return;}
            if(trip!=Trips||puts!=Units||totalPaid<=0||totalPaid>Units*MaxEach||
               !Purses(w,rootBuyer-totalPaid,rootSeller+totalPaid+externalSellerCats,"final"))
            {End("pass=False final cumulative paid ledger diverged");return;}
            End($"pass=True town={Town} actor={Actor} fed={fedId} empty={emptyId} sku={Wheat} paid={totalPaid} carrier=10->0 siloInput=0->10 twinInput=0 claimsBefore=0 outputBefore=0 nativePuts={puts} trips=5 guardsIntact=True noDebugSupply=True noWorkerAssignment=True verifiedSeparateSellerCredits={externalSellerCats} nativeCreditEvents={externalCredits}");
        }
    }
}
