#if LEB_PRODUCER_PORTER_VOLUNTARY
using System.Numerics;
using Meitou.Simulation.Movement;
using System.Text.Json;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using static LivingEconomyBridge.Meitou.NativeProducerPorterDiscovery052;

namespace LivingEconomyBridge.Meitou;

// A one-shot, no-act-out native chooser witness. No task, movement, job, inventory,
// production or save operations. An authored NPC may voluntarily select its own goal.
internal sealed class NativeVoluntaryPorter052 : ITickSystem,IWorldReady,IChooserOwner,IModGoal
{
    internal sealed record Offer(Candidate Row,CharacterId Actor,int Faction,int Squad,int Town,string Package,AiRole Role,long Tick);
    readonly Action<string> _log;
    readonly RoleDeclaration[] _roles;
    World? _world;
    Offer? _offer,_started;
    long _next,_startTick,_until;
    int _offerLogs;
    bool _done;
    internal NativeVoluntaryPorter052(Action<string> log,RoleDeclaration[] roles){_log=log;_roles=roles;}
    internal static void Register(ModContext context)
    {
        if(Environment.GetEnvironmentVariable("LEB052_VOLUNTARY_PORTER_QA")!="CHOOSER-HOLD-ONLY")return;
        var path=Path.Combine(context.Folder,"producer-porter-voluntary-052.json");
        if(!File.Exists(path))return;
        try
        {
            if(!ExactScope(context.Folder)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0||new FileInfo(path).Length is <=0 or >8192||!ParseConfig(File.ReadAllBytes(path),out var roles)||!OwnedRoles(context.Id,roles))return;
            foreach(var role in roles)context.AddGoalType((TaskType)role.TaskCode,"LEB voluntary logistics witness");
            context.AddSystem("leb052-voluntary-porter-hold-only",_=>new NativeVoluntaryPorter052(context.Log,roles),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException)
        {context.LogError("LEB052 voluntary porter refused: "+ex.GetType().Name);}
    }

    const string Lab=@"D:\Kenshi-LEB-Test";
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    internal static bool RunName(string? name)=>name is not null&&System.Text.RegularExpressions.Regex.IsMatch(name,@"\AVoluntaryPorter052-Run-[0-9]{8}-[0-9]{9}\z");
    static bool Pin(string path,string? hash)
    {
        if(hash is not {Length:64}||!File.Exists(path)||(File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using var f=File.OpenRead(path);return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(f))==hash;
    }
    static bool ExactScope(string folder)
    {
        if(!OperatingSystem.IsWindows()||!Path.IsPathFullyQualified(folder))return false;
        var cmp=StringComparison.OrdinalIgnoreCase;
        string? run=Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(folder)));
        if(run is null||!RunName(Path.GetFileName(run))||!string.Equals(Path.GetDirectoryName(run),Lab,cmp)||
            !string.Equals(folder,Path.Combine(run,"game","mods","LivingEconomyBridge"),cmp)||
            !new[]{Lab,run,Path.Combine(run,"game"),Path.Combine(run,"game","mods"),folder,Path.Combine(run,"profile"),Path.Combine(run,"client"),Path.Combine(Lab,"game"),Path.Combine(Lab,"checkpoint")}.All(Plain)||
            Environment.ProcessPath is not {} exe||!string.Equals(exe,Path.Combine(run,"client","MeitouClient.exe"),cmp)||
            !string.Equals(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"),Path.Combine(run,"profile"),cmp)||
            !string.Equals(Environment.GetEnvironmentVariable("KENSHI_PATH"),Path.Combine(run,"game"),cmp))return false;
        string[] args=Environment.GetCommandLineArgs();
        if(!args.Contains("--no-gpu")||args.Count(x=>x=="--new-game")!=1||args.Contains("--load")||args.Contains("--server"))return false;
        foreach(string asset in new[]{"data","locale"})
        {
            var target=Path.Combine(Lab,"game",asset);var link=new DirectoryInfo(Path.Combine(run,"game",asset));
            if(!Plain(target)||!link.Exists||(link.Attributes&FileAttributes.ReparsePoint)==0||
               link.ResolveLinkTarget(false) is not DirectoryInfo actual||!Plain(actual.FullName)||!string.Equals(actual.FullName,target,cmp))return false;
        }
        var marker=Path.Combine(Lab,"checkpoint","test-file-fingerprints.json");
        if(!File.Exists(marker)||(File.GetAttributes(marker)&FileAttributes.ReparsePoint)!=0||new FileInfo(marker).Length is <=0 or >8192)return false;
        using var doc=JsonDocument.Parse(File.ReadAllBytes(marker));
        string? HashOf(string key)=>doc.RootElement.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
        var engine=Path.Combine(run,"client","Meitou.Simulation.dll");
        return Pin(exe,HashOf("testClient"))&&Pin(Path.Combine(run,"game","kenshi_x64.exe"),HashOf("steamExecutable"))&&
            Pin(Path.Combine(Lab,"game","data","gamedata.base"),HashOf("steamGameData"))&&
            Pin(engine,"3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4")&&
            string.Equals(typeof(World).Assembly.Location,engine,cmp);
    }

    internal static bool OwnedRoles(string owner,RoleDeclaration[] roles)=>roles.Length>0&&ValidDeclarations(roles)&&roles.All(x=>x.OwnerMod==owner);
    public void Ready(World w,bool fromSave)
    {
        // Fresh isolated witness only; no durable held claims, no save replay.
        if(!fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&NativeContactMethods){_world=w;_until=w.Tick+36000;_log("LEB052_VOLUNTARY_PORTER ARMED "+JsonSerializer.Serialize(new{tick=w.Tick,until=_until,routeCertified=false,ordersIssued=0,stockMutations=0,taskStarted=false}));}
    }
    public void Register(ChooserRegistry chooser)
    {
        foreach(var role in _roles)chooser.Goal((TaskType)role.TaskCode,this);
    }
    internal static bool Matches(Offer o,CharacterId actor,int faction,int squad,int town,string? package,AiRole role,TaskType type,long tick,bool safeIdle)=>
        safeIdle&&tick>=o.Tick&&tick-o.Tick<=30&&actor==o.Actor&&faction==o.Faction&&squad==o.Squad&&town==o.Town&&package==o.Package&&role==o.Role&&(int)type==o.Row.PorterTaskCode;
    public float Desire(in ModGoalAsk ask)
    {
        // Parallel callback only reads immutable serial offer + sanctioned ask view.
        var offer=Volatile.Read(ref _offer);
        return offer is {} o&&ask.Targeting==TaskTargetType.Specific&&Matches(o,ask.Id,ask.Faction,ask.SquadId,ask.Town,ask.Package,ask.Role,ask.Type,ask.Tick,
            !ask.PlayerSide&&!ask.IsAnimal&&!ask.InCombat&&ask.Carrying.IsNone&&ask.Self.Alive&&ask.Self.Task==(byte)CharacterTask.Idle&&ask.Self.Velocity.LengthSquared()<=1)?1f:0f;
    }
    static Offer? Bind(World w,Frame frame,Candidate row)
    {
        if(!row.RegisteredModGoal||!TryRebind(w,frame,row,out _))return null;
        var actors=w.Squads.All.SelectMany(s=>s.Members.Where(c=>c.ToString()==row.Porter).Select(c=>(s,c))).Take(2).ToArray();
        if(actors is not [(var team,var actor)]||!w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not {} cold||
           team.Ai is not {Current:{} pkg} mind||!AiSystem.Holds(w.Characters.Next[slot],cold))return null;
        return new(row,actor,team.Faction,team.Id,mind.Town,pkg.Id,AiSystem.RoleOf(w,team,actor,cold),w.Tick);
    }
    bool Fresh(World w,Offer offered,out Offer? fresh)
    {
        fresh=null;if(!ReferenceEquals(w,_world)||w.Settings.Server is not null||w.Players.Seats.Count!=1)return false;
        var frame=Discover(w,_roles);
        if(frame.Candidates.Where(c=>c==offered.Row).Take(2).ToArray() is not [var row])return false;
        fresh=Bind(w,frame,row);
        return fresh is {} f&&Matches(offered,f.Actor,f.Faction,f.Squad,f.Town,f.Package,f.Role,(TaskType)f.Row.PorterTaskCode,w.Tick,true);
    }
    public bool Start(World w,in ModGoalStart ask)
    {
        var offer=Volatile.Read(ref _offer);
        if(_done||w.Tick>=_until||_started is not null||offer is not {} o||!Fresh(w,o,out var f)||f is null||
           ask.Id!=f.Actor||ask.Slot!=f.Actor.Slot||ask.Squad.Id!=f.Squad||(int)ask.Type!=f.Row.PorterTaskCode||
           !RoleSafety.Selected(w.Characters.Cold(ask.Slot)?.Ai?.Goal,ask.Type,f.Row.PorterRoleRecord,ask.Targeting,w.Hour))return false; // exact native current role
        // Only native chooser can call this callback. The native engine installs its
        // Held record after true; idle needs no TaskStart. Do not equate Start with Holds.
        _started=f;_startTick=w.Tick;
        Emit("START",w,f,"native-callback-before-held");
        return true;
    }
    public void End(World w,int slot,CharacterId id,TaskType type,ModGoalEnd why)
    {
        if(_started is not {} o||o.Actor!=id||slot!=id.Slot||(int)type!=o.Row.PorterTaskCode)return;
        _started=null;Volatile.Write(ref _offer,null);_done=true;
        Emit("END",w,o,"native-ended-"+why);
    }
    public void SlowWorld(World w)
    {
        if(_done||!ReferenceEquals(w,_world))return;
        if(_started is {} o)
        {
            bool holds=w.Characters.TryResolveNext(o.Actor,out int slot)&&slot==o.Actor.Slot&&ModGoals.Holds(w,slot,(TaskType)o.Row.PorterTaskCode);
            bool exactDuty=holds&&RoleSafety.Selected(w.Characters.Cold(slot)?.Ai?.Duty,(TaskType)o.Row.PorterTaskCode,o.Row.PorterRoleRecord,TaskTargetType.Specific,w.Hour);
            if(!exactDuty||w.Tick>=_until||!Fresh(w,o,out _))
            {
                _started=null;Volatile.Write(ref _offer,null);_done=true;
                if(holds)ModGoals.Done(w,o.Actor.Slot,(TaskType)o.Row.PorterTaskCode);
                Emit("END",w,o,"held-or-exact-cut-lost");return;
            }
            if(w.Tick<=_startTick)return;
            Emit("HELD",w,o,"native-held-fresh-no-act-out");
            // Release immediately. No future enrolment or retries in this world.
            _started=null;Volatile.Write(ref _offer,null);_done=true;
            ModGoals.Done(w,o.Actor.Slot,(TaskType)o.Row.PorterTaskCode);
            Emit("END",w,o,"released-after-independent-held");
            return;
        }
        if(w.Tick>=_until){_done=true;Volatile.Write(ref _offer,null);_log("LEB052_VOLUNTARY_PORTER END "+JsonSerializer.Serialize(new{tick=w.Tick,reason="bounded-no-held-claim",routeCertified=false,ordersIssued=0,stockMutations=0,taskStarted=false}));return;}
        if(w.Tick<_next)return;_next=w.Tick+15;
        var frame=Discover(w,_roles);
        var options=frame.Candidates.Where(c=>c.RegisteredModGoal&&_roles.Any(r=>r.TaskCode==c.PorterTaskCode&&r.OwnerMod==c.PorterClaimOwner&&r.TaskRecord==c.PorterRoleRecord)).Take(2).ToArray();
        var candidate=options is [var row]?Bind(w,frame,row):null;
        var prior=Volatile.Read(ref _offer);Volatile.Write(ref _offer,candidate);
        if(_offerLogs<64&&candidate is {} n&&(prior is null||prior.Row!=n.Row||prior.Actor!=n.Actor)&&++_offerLogs>0)Emit("OFFER",w,n,"unique-live-candidate-no-route");
    }
    void Emit(string marker,World w,Offer o,string reason)=>_log("LEB052_VOLUNTARY_PORTER "+marker+" "+JsonSerializer.Serialize(new{tick=w.Tick,reason,actor=o.Actor.ToString(),row=o.Row,role=o.Role.ToString(),o.Package,routeCertified=false,ordersIssued=0,stockMutations=0,taskStarted=false},new JsonSerializerOptions{IncludeFields=true}));
}
#endif
