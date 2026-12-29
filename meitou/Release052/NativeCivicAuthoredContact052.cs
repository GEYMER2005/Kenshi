#if CIVIC_AUTHORED_CONTACT_QA
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Exact copied QA only. One native job at a naturally occupied authored workstation.
// This is an assignment seam, not a commodity writer, a new scheduler, or a release job.
internal sealed class NativeCivicAuthoredContact052(string save,string townId,string? onlySite,Action<string> log):ITickSystem,IWorldReady
{
    const string Lab=@"D:\Kenshi-LEB-Test";
    static StringComparison Compare=>StringComparison.OrdinalIgnoreCase;
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Hash(string path,string? expected)
    {
        if(expected is not {Length:64}||!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using var stream=File.OpenRead(path);return Convert.ToHexString(SHA256.HashData(stream))==expected;
    }
    internal static bool ExactScope(string path,string modFolder,string? expectedSaveSha)
    {
        if(!OperatingSystem.IsWindows()||expectedSaveSha is not {Length:64}||!Regex.IsMatch(expectedSaveSha,@"\A[A-F0-9]{64}\z")||Environment.GetEnvironmentVariable("LEB052_CIVIC_AUTHORED_CONTACT")!="QA-ONE-NATIVE-JOB"||!Path.IsPathFullyQualified(path)||!Path.IsPathFullyQualified(modFolder))return false;
        var run=Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
        var marker=Path.Combine(Lab,"checkpoint","test-file-fingerprints.json");
        if(run is null||!string.Equals(Path.GetDirectoryName(run),Lab,Compare)||!Regex.IsMatch(Path.GetFileName(run),@"\ACivicAuthored052-Run-[0-9]{8}-[0-9]{9}\z")||
           !string.Equals(path,Path.Combine(run,"profile","save","Bridge-QA-CivicAuthored052"),Compare)||
           !string.Equals(modFolder,Path.Combine(run,"game","mods","LivingEconomyBridge"),Compare)||
           !new[]{Path.GetPathRoot(Lab)!,Lab,run,Path.Combine(run,"profile"),Path.Combine(run,"profile","save"),path,Path.Combine(run,"game"),Path.Combine(run,"game","mods"),modFolder,Path.Combine(run,"client"),Path.Combine(Lab,"checkpoint"),Path.Combine(Lab,"game"),Path.Combine(Lab,"game","data")}.All(Plain)||
           !File.Exists(marker)||(File.GetAttributes(marker)&FileAttributes.ReparsePoint)!=0||new FileInfo(marker).Length is <=0 or >8192||
           Environment.ProcessPath is not {} exe||!exe.StartsWith(Path.Combine(run,"client")+Path.DirectorySeparatorChar,Compare)||
           !string.Equals(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"),Path.Combine(run,"profile"),Compare)||
           !string.Equals(Environment.GetEnvironmentVariable("KENSHI_PATH"),Path.Combine(run,"game"),Compare))return false;
        foreach(string asset in new[]{"data","locale"})
        {
            var target=Path.Combine(Lab,"game",asset);var link=new DirectoryInfo(Path.Combine(run,"game",asset));
            if(!Plain(target)||!link.Exists||(link.Attributes&FileAttributes.ReparsePoint)==0||
               link.ResolveLinkTarget(returnFinalTarget:false) is not DirectoryInfo direct||!Plain(direct.FullName)||!string.Equals(direct.FullName,target,Compare))return false;
        }
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"--load");
        if(at<0||at+1>=args.Length||args.Count(x=>x=="--load")!=1||args[at+1]!="Bridge-QA-CivicAuthored052"||args.Contains("--new-game")||args.Contains("--server")||!args.Contains("--no-gpu")||!Hash(Path.Combine(path,"quick.save"),expectedSaveSha))return false;
        using var fp=JsonDocument.Parse(File.ReadAllText(marker));
        string? Pin(string key)=>fp.RootElement.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
        return Hash(exe,Pin("testClient"))&&Hash(Path.Combine(Lab,"game","data","gamedata.base"),Pin("steamGameData"))&&
            Hash(Path.Combine(run,"game","kenshi_x64.exe"),Pin("steamExecutable"))&&Hash(Path.Combine(Lab,"game","kenshi_x64.exe"),Pin("steamExecutable"))&&Hash(Path.Combine(run,"client","Meitou.Simulation.dll"),"3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4")&&
            string.Equals(typeof(ProductionSystem).Assembly.Location,Path.Combine(run,"client","Meitou.Simulation.dll"),Compare);
    }
    delegate Vector3 Marker(AiSystem ai,World w,TownBuilding b,Vector3 from);
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? Bind<T>(string name,Type result,params Type[] args) where T:Delegate
    {
        var m=typeof(AiSystem).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic,null,args,null);
        if(m is null||m.DeclaringType!=typeof(AiSystem)||m.ReturnType!=result)return null;
        try{return m.CreateDelegate<T>();}catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly Marker? WorkMarker=Bind<Marker>("WorkMarker",typeof(Vector3),typeof(World),typeof(TownBuilding),typeof(Vector3));
    static readonly AtWork? AtWorkplace=Bind<AtWork>("AtWorkplace",typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    internal static bool NativeContactMethods=>WorkMarker is not null&&AtWorkplace is not null;
    static bool Security(TaskType t)=>t is TaskType.PatrolTown or TaskType.Patrol or TaskType.ManTheGate
        or TaskType.StandAtGuardNodeHomebuilding or TaskType.StandAtGuardNodeHometownOutside
        or TaskType.StandAtGuardNodeHomebuildingIndoorsOnly or TaskType.StandAtBuildingGuardNode
        or TaskType.StandAtBuildingDefensiveNode or TaskType.ArrestTarget or TaskType.ArrestTargetsCarriedPerson
        or TaskType.ManATurret or TaskType.ManATurretOnBuilding or TaskType.RaidTown or TaskType.AttackTown;
    internal static bool AuthorizedRole(IEnumerable<TaskType> roles,IEnumerable<TaskType> all,TaskType? duty)=>
        roles.Contains(TaskType.AutoLabouringMines)&&!all.Any(Security)&&(!duty.HasValue||!Security(duty.Value));
    internal static bool HourActive(float start,float end,double hour)=>double.IsFinite(hour)&&float.IsFinite(start)&&float.IsFinite(end)&&hour>=0&&hour<24&&start>=0&&start<=24&&end>=0&&end<=24&&
        (start<end?hour>=start&&hour<end:start>end&&(hour>=start||hour<end));
    internal static bool ExactlyOneBatch(float rate,int count,float level,int stray)=>
        float.IsFinite(rate)&&rate>0&&rate==MathF.Truncate(rate)&&count==rate&&level==0&&stray==0;
    internal static bool PostOneNative(CharacterCold worker,string site,bool admitted)=>admitted&&worker.Jobs.Count==0&&
        ProductionSystem.IsTownWork(site)&&site.Length>ProductionSystem.TownWorkPrefix.Length&&
        PermaJobs.Add(worker,TaskType.OperateMachinery,new PermaJob(TaskType.OperateMachinery,site){HaulReach=HaulReach.Private});
    static bool Surface(World w,Vector3 p)
    {
        if(!float.IsFinite(p.X)||!float.IsFinite(p.Y)||!float.IsFinite(p.Z))return false;
        var z=WorldLayout.ZoneOf(p.X,p.Z);
        return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&
            !w.Walkability.AwaitsMesh(p.X,p.Z)&&w.Walkability.InteriorNear(p,4)==null&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&
            w.Walkability.TryStand(p.X,p.Z,p.Y,out var y)&&MathF.Abs(y-p.Y)<=1;
    }
    static bool Contact(World w,AiSystem ai,TownBuilding building,int slot)
    {
        var actor=w.Characters.Next[slot];
        if(!Surface(w,actor.Position)||actor.Task!=(byte)CharacterTask.Idle||actor.Velocity.LengthSquared()>1||!NativeContactMethods)return false;
        Vector3 marker=WorkMarker!(ai,w,building,actor.Position);
        if(!float.IsFinite(marker.X)||!float.IsFinite(marker.Y)||!float.IsFinite(marker.Z)||w.Walkability.FloorNear(marker.X,marker.Z,marker.Y,8) is not {} floor||
           !Surface(w,floor)||Vector3.Distance(floor,marker)>8||Vector3.Distance(actor.Position,floor)>4)return false;
        return AtWorkplace!(ai,w,in actor,building); // read-only native actual row; no copied/teleported actor and no speculative path
    }
    static bool Worker(World w,PopulationData p,TownSite town,int owner,AiSystem ai,CharacterId who,Squad team,TownBuilding site,out CharacterCold cold)
    {
        cold=null!;
        if(team.Town!=town.Index||team.Faction!=owner||team.Shop is not null||team.Ai is not {Contract:null,Current:{} current} mind||team.AssignedWork is not null||
           team.HomeBuilding is not {CanHouse:true} home||town.Buildings.Where(x=>x.Key==home.Key).Take(2).ToArray() is not [var mapped]||!ReferenceEquals(home,mapped)||
           home.IsShop||w.Fixtures.IsDestroyed(home)||p.LevelOwnerOf(home,owner)!=owner||w.Squads.All.Sum(q=>q.Members.Count(m=>m==who))!=1||
           !w.Characters.TryResolveNext(who,out int i)||!w.Characters.IsAlive(who)||w.Characters.Cold(i) is not {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,
               IsImprisoned:false,InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} c||
           c.Faction!=owner||c.NpcClass!=FundamentalType.Civilian||c.OrderQueue.Count!=0||c.Guarding||c.Operating||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
           c.HaulSite is not null||c.HaulFetch is not null||CarrySystem.Asleep(w.Characters,i))return false;
        var role=AiSystem.RoleOf(w,team,who,c);
        if(role is AiRole.Slave or AiRole.Unused||!AuthorizedRole(current.Goals(role).Where(g=>g.Weight>0&&HourActive(g.Start,g.End,w.GameHours%24)).Select(g=>g.Task.Type),mind.Packages.SelectMany(g=>g.Package.Roles).SelectMany(g=>g).Select(g=>g.Task.Type),c.Ai?.Duty?.Task.Type)||
           c.Inventory.All().Any(it=>it.Record==ProductionSystem.TownWorkOf(w,site)?.Inputs[0].Item)||!Contact(w,ai,site,i))return false;
        cold=c;return true;
    }
    internal static bool PotentialSupply(MachineData? m,string raw)=>m is not null&&(m.Output?.Item==raw||m.IsCrafting||m.IsStorageBuilding&&m.Accepts(raw,FcsRecordType.Item));
    // Native 87 can fetch when Count reaches zero even while Level remains. An isolated no-supply trial refuses any known alternative source potential, not just current stock.
    static bool NoSupplyPotential(World w,PopulationData p,Machine target,TownBuilding site,int owner,string raw)
    {

        if(w.Machines.All.Any(m=>!ReferenceEquals(m,target)&&(PotentialSupply(m.Data,raw)||m.Craft is not null||m.Storage?.All().Any(i=>i.Record==raw)==true))||
           w.GroundItems.Count!=0||w.ItemSlots.Filled!=0||w.Fixtures.All.Any(f=>f.Contents?.All().Any(i=>i.Record==raw)==true))return false;
        foreach(var town in p.Sites.Where(t=>p.FactionOfSite(t.Index)==owner))
        foreach(var b in town.Buildings.Where(b=>b.Key!=site.Key&&!w.Fixtures.IsDestroyed(b)))
            if(p.Db.Find(b.BuildingId) is not {} record||PotentialSupply(MachineData.From(p.Db,record),raw))return false;
        foreach(var b in w.Buildings.All.Where(b=>b.Owner==owner&&!b.Destroyed&&b.Complete))
            if(p.Db.Find(b.Record) is not {} record||PotentialSupply(MachineData.From(p.Db,record),raw))return false;
        return true;
    }
    World? exactWorld; bool enabled,posted,finished; long next; Machine? bound; TownBuilding? boundSite; int boundOwner=-1; CharacterId holder=CharacterId.None; string? product,raw;
    int beforeCount,workFrames;
    void Note(string code,object v)=>log("CIVIC_AUTHORED052 "+code+" "+JsonSerializer.Serialize(v));
    public void Ready(World w,bool fromSave)
    {
        enabled=fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&string.Equals(w.Start.SaveFolder,save,Compare)&&NativeContactMethods;
        if(enabled){exactWorld=w;Note("ARMED",new{w.Tick,town=townId,onlySite,kind="strict-actual-contact-one-batch-no-supply-qa"});}
    }
    public void SlowWorld(World w)
    {
        if(!enabled||finished||!ReferenceEquals(w,exactWorld)||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,Compare)||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<AiSystem>() is not {} ai||w.SystemOf<ProductionSystem>() is not {} production)return;
        if(posted){
            if(bound is null||boundSite is null||raw is null||!NoSupplyPotential(w,p,bound,boundSite,boundOwner,raw)||!ReferenceEquals(w.Machines.Find(bound.Site),bound)||production.OwnTownMachineOf(w,boundSite.Key,boundOwner)!=bound.Site||!w.Characters.TryResolveNext(holder,out int slot)||w.Characters.Cold(slot) is not {} c||
               c.Jobs is not [{Type:TaskType.OperateMachinery,HaulReach:HaulReach.Private} job]||job.Site!=bound.Site||c.HaulSite is not null||c.HaulFetch is not null||
               c.Inventory?.All().Any(i=>i.Record==raw||i.Record==product)==true||bound.Inputs[0].Count+bound.Inputs[0].Level>beforeCount){finished=true;Note("END",new{w.Tick,pass=false,outcome="native-job-or-custody-changed-stop-no-retry"});return;}
            if(c.Operating&&c.OperateSite==bound.Site&&bound.Operators==1&&c.Running is {Source:TaskSource.Job,Row:TaskType.OperateMachinery}){workFrames++;if(workFrames==1)Note("WORK",new{w.Tick,actor=holder.ToString(),site=bound.Site});}
            if(bound.Output?.Count>0){finished=true;Note("END",new{w.Tick,pass=false,outcome="native-output-observed-independent-receipt-required",workFrames,output=bound.Output.Count,remaining=bound.Inputs[0].Count+bound.Inputs[0].Level,actor=holder.ToString(),site=bound.Site,product});}
            return;
        }
        if(w.Tick<next)return;next=w.Tick+300;
        if(p.Sites.Where(t=>t.InstanceId==townId).Take(2).ToArray() is not [var town]||p.FactionOfSite(town.Index) is not (>=0 and var owner)||owner==w.Player.Faction)return;
        var candidates=new List<(TownBuilding Site,Machine Machine,CharacterId Actor,CharacterCold Cold)>();
        var claimed=new HashSet<string>(StringComparer.Ordinal);
        void Seen(CharacterCold c){foreach(var job in c.Jobs)if(job.Site is {} key)claimed.Add(key);}
        for(int i=0;i<w.Characters.HighWater;i++)if(w.Characters.Cold(i) is {} c)Seen(c);
        foreach(var g in w.Platoons.All)if(g.Stored is {} archive)foreach(var m in archive.Members)Seen(m.Cold);
        foreach(var b in town.Buildings){
            var zone=WorldLayout.ZoneOf(b.Position.X,b.Position.Z);
            if(w.ActiveZones?.Contains(zone)!=true||w.LoadedZones?.Contains(zone)!=true||w.RequestedZones?.Contains(zone)!=true||w.Walkability.AwaitsMesh(b.Position.X,b.Position.Z)||b.RuntimeKey is not null||b.CanHouse||b.HasInterior||b.IsShop||w.Fixtures.IsDestroyed(b)||p.LevelOwnerOf(b,owner)!=owner||
               town.Buildings.Count(q=>q.Key==b.Key)!=1||ProductionSystem.TownWorkOf(w,b) is not {Farm:null,Craft:null,Storage:null,Operators:0,Output:{Count:0,Progress:0},Inputs:[var input]} machine||
               machine.Site!=ProductionSystem.TownWorkId(b)||production.OwnTownMachineOf(w,b.Key,owner)!=machine.Site||claimed.Contains(machine.Site)||claimed.Contains(b.Key)||
               onlySite is not null&&onlySite!=machine.Site||machine.Data is not {IsProducer:true,Unattended:false,Operable:true,IsResearch:false,IsFuelGenerator:false,PowerOutput:0,MaxOperators:>0}||
               !machine.HasPower||!ExactlyOneBatch(input.Rate,input.Count,input.Level,input.StrayCount)||!NoSupplyPotential(w,p,machine,b,owner,input.Item))continue;
            foreach(var t in w.Squads.All.Where(s=>s.Town==town.Index&&s.Faction==owner))foreach(var who in t.Members)
                if(Worker(w,p,town,owner,ai,who,t,b,out var c))candidates.Add((b,machine,who,c));
        }
        if(candidates.Count!=1){Note("WAIT",new{w.Tick,candidates=candidates.Count});return;}
        var pick=candidates[0];
        // SlowWorld is a serial native hook. No asynchronous candidate is retained across ticks.
        if(!PostOneNative(pick.Cold,pick.Machine.Site,true)){finished=true;Note("END",new{w.Tick,pass=false,outcome="native-job-refused"});return;}
        posted=true;bound=pick.Machine;boundSite=pick.Site;boundOwner=owner;holder=pick.Actor;raw=bound.Inputs[0].Item;product=bound.Output!.Recipe.Item;beforeCount=bound.Inputs[0].Count;
        Note("POST",new{w.Tick,actor=holder.ToString(),site=bound.Site,raw,product,beforeCount,owner=p.FactionId(owner),reach="Private",nativeContact=true,sourceTransfer=false,permanentQaJob=true});
    }
}
#endif
