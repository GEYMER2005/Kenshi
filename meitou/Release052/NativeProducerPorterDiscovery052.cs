#if LEB_PRODUCER_PORTER_DISCOVERY
using System.Numerics;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Discovery-only. This is not a reservation, production assignment, route certificate,
// native chooser claim, storage registration, withdrawal or deposit. It never writes a native row.
internal sealed class NativeProducerPorterDiscovery052(Action<string> log,IReadOnlyList<NativeProducerPorterDiscovery052.RoleDeclaration>? declarations=null):ITickSystem,IWorldReady
{
    internal enum Purpose { ConsumerInput, ResourceWarehouse }
    internal sealed record Candidate(string Town,string Owner,string Source,string Target,string Sku,
        string Producer,string Porter,Purpose Destination,string SourceRecord,string TargetRecord,
        string ProducerRole,string PorterRole,int PorterTaskCode,string PorterNativeTask,string PorterRoleRecord,string? PorterClaimOwner,bool StockChooserImplemented,bool RegisteredModGoal,int SourceUnits,int TargetRoom,float InputRate,int InputSlot,
        Vector3 ProducerContact,Vector3 SourceApproach,Vector3 TargetApproach,Vector3 PorterOrigin);
    internal sealed record Frame(World Scope,long Tick,long MachineVersion,Candidate[] Candidates,int Ambiguous,string Reason,int QualifiedProducers=0,int LiveDemands=0,int CandidateRows=0,RoleDeclaration[]? Declarations=null);
    internal sealed record RoleDeclaration(Purpose Purpose,int TaskCode,string TaskRecord,string OwnerMod);
    internal sealed record RoleSpec(Purpose Purpose,TaskType Task,string? Record,string? Owner,bool RegisteredModGoal);
    sealed record Config(bool Enabled,bool ReadOnly,RoleDeclaration[]? Roles=null);
    private World? _world;private long _next;private string? _last;
    const int MaxTowns=32,MaxSites=512,MaxActors=256,MaxRows=128,MaxGlobalMembershipVisits=262144;
    internal static void Register(ModContext context)
    {
        string path=Path.Combine(context.Folder,"producer-porter-discovery-052.json");
        if(!File.Exists(path))return;
        try
        {
            if(new FileInfo(path).Length is <=0 or >8192)throw new InvalidDataException("config length");
            if(!ParseConfig(File.ReadAllBytes(path),out var roles))return;
            context.AddSystem("leb052-native-producer-porter-discovery-only",_=>new NativeProducerPorterDiscovery052(context.Log,roles.ToArray()),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException){context.LogError("LEB052 producer/porter discovery refused: "+ex.GetType().Name);}
    }
    internal static bool ParseConfig(byte[] bytes,out RoleDeclaration[] roles)
    {
        roles=[];if(bytes.Length is <=0 or >8192)return false;
        using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=4});
        if(json.RootElement.ValueKind!=JsonValueKind.Object||DuplicateProperties(json.RootElement))throw new InvalidDataException("config shape");
        var cfg=json.RootElement.Deserialize<Config>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,Converters={new JsonStringEnumConverter<Purpose>(allowIntegerValues:false)}});
        if(cfg is not {Enabled:true,ReadOnly:true})return false;
        roles=cfg.Roles??[];if(!ValidDeclarations(roles))throw new InvalidDataException("role declarations");
        return true;
    }
    public void Ready(World w,bool fromSave){if(w.Settings.Server is null&&w.Players.Seats.Count==1&&NativeContactMethods)_world=w;}
    public void SlowWorld(World w)
    {
        if(!ReferenceEquals(_world,w)||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Tick<_next)return;
        _next=w.Tick+300;
        var result=Discover(w,declarations);
        // Emit on changed detached identity/reason only, not a stream of every native frame.
        string state=result.Reason+"|"+result.Ambiguous+"|"+string.Join(";",result.Candidates.Select(x=>$"{x.Town}/{x.Source}/{x.Target}/{x.Sku}/{x.Producer}/{x.Porter}/{x.Destination}"));
        if(state==_last)return;_last=state;
        log("LEB052_PRODUCER_PORTER DISCOVERY "+JsonSerializer.Serialize(new{result.Tick,result.MachineVersion,result.Reason,result.Ambiguous,result.QualifiedProducers,result.LiveDemands,result.CandidateRows,rows=result.Candidates,readOnly=true,routeCertified=false,assignment=false,custody=false},new JsonSerializerOptions{IncludeFields=true}));
    }
    static bool DuplicateProperties(JsonElement element)=>element.ValueKind switch
    {
        JsonValueKind.Object=>element.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).Any(g=>g.Count()!=1)||element.EnumerateObject().Any(x=>DuplicateProperties(x.Value)),
        JsonValueKind.Array=>element.EnumerateArray().Any(DuplicateProperties),_=>false
    };
    static bool Key(string? x)=>x is {Length:>0 and <=256}&&x==x.Trim()&&!x.Any(char.IsControl);
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool Loaded(World w,Vector3 p)
    {
        if(!Finite(p))return false;var z=WorldLayout.ZoneOf(p.X,p.Z);
        return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(p.X,p.Z);
    }
    static bool Surface(World w,Vector3 p)=>Loaded(w,p)&&w.Walkability.InteriorNear(p,4)==null&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&w.Walkability.TryStand(p.X,p.Z,p.Y,out var y)&&MathF.Abs(y-p.Y)<=1;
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
    // One world/catalog resolver for every endpoint type. TownGoods is the native ownership record,
    // not a nearest-building or faction-name match. All targets must already exist natively.
    sealed record Endpoint(TownBuilding Site,Machine Machine);
    internal static bool GoodsMatch(StealSource? source,string nativeSite,string building,string record,int owner,Vector3 position)=>
        owner>=0&&source is {} goods&&goods.Id==nativeSite&&goods.Building==building&&goods.Owner==owner&&goods.RecordId==record&&
        string.IsNullOrEmpty(goods.StandsIn)&&Finite(goods.Position)&&Finite(position)&&Vector3.Distance(goods.Position,position)<=.1f;
    static Endpoint? Resolve(World w,PopulationData p,ProductionSystem production,TownSite town,int owner,TownBuilding b)
    {
        if(!Key(b.Key)||!Key(b.BuildingId)||b.RuntimeKey is not null||b.CanHouse||b.HasInterior||b.IsShop||
           !Loaded(w,b.Position)||w.Fixtures.IsDestroyed(b)||p.LevelOwnerOf(b,owner)!=owner||
           town.Buildings.Count(q=>q.Key==b.Key)!=1||p.Sites.Sum(t=>t.Buildings.Count(q=>q.Key==b.Key))!=1||
           ProductionSystem.TownWorkOf(w,b) is not {} machine||machine.Site!=ProductionSystem.TownWorkId(b)||
           !ReferenceEquals(w.Machines.Find(machine.Site),machine)||machine.Data.Id!=b.BuildingId||machine.ShopStock||
           Vector3.Distance(machine.Position,b.Position)>.1f||
           production.OwnTownMachineOf(w,b.Key,owner)!=machine.Site||
           !GoodsMatch(production.TownGoods(machine.Site),machine.Site,b.Key,b.BuildingId,owner,b.Position)||
           w.Machines.All.Count(x=>x.Site==machine.Site||x.Data.Id==b.BuildingId&&Vector3.Distance(x.Position,b.Position)<=4)!=1||
           w.Fixtures.All.Any(x=>x.Id==b.Key||x.Building==b.Key||x.RecordId==b.BuildingId&&Vector3.Distance(x.Position,b.Position)<=4)||
           w.Squads.All.Any(s=>s.Shop is {} shop&&(shop.Building==b.Key||shop.Containers.Contains(b.Key)||shop.Containers.Contains(machine.Site))))return null;
        if(machine.Storage is {} grid&&(grid.Backpack is not null||w.Machines.All.Count(x=>ReferenceEquals(x.Storage,grid))!=1||
           w.Fixtures.All.Any(f=>ReferenceEquals(f.Contents,grid))||w.Squads.All.Any(s=>ReferenceEquals(s.Shop?.Stock,grid))||
           Enumerable.Range(0,w.Characters.HighWater).Any(i=>w.Characters.Cold(i)?.Inventory is {} bag&&(ReferenceEquals(bag,grid)||ReferenceEquals(bag.Backpack?.Contents,grid)))||
           w.Players.Seats.Any(seat=>ReferenceEquals(seat.Held?.Item.Contents,grid))))return null;
        // Re-decode the effective merged FCS data, rejecting a live machine/record mismatch.
        if(p.Db.Find(b.BuildingId) is not {} record||MachineData.From(p.Db,record) is not {} authored||
           !SameCatalogue(authored,machine.Data))return null;
        return new(b,machine);
    }
    internal static bool SameCatalogue(MachineData a,MachineData b)=>a.Id==b.Id&&a.Function==b.Function&&a.Functionality==b.Functionality&&
        a.Output==b.Output&&a.Inputs.SequenceEqual(b.Inputs)&&a.StorageLimit.SequenceEqual(b.StorageLimit)&&a.StorageWidth==b.StorageWidth&&a.StorageHeight==b.StorageHeight&&
        a.IsStorageBuilding==b.IsStorageBuilding&&a.IsProducer==b.IsProducer&&a.Unattended==b.Unattended&&(a.Farm is null)==(b.Farm is null);
    internal static bool StockOutput(Machine m,out string sku)
    {
        sku="";
        if(m.Data.Unattended||m.Data.IsResearch||m.Data.IsFuelGenerator||m.Data.IsCrafting||m.Craft is not null||
           !(m.Data.IsProducer||m.Data.Farm is not null)||(m.Data.Farm is null)!=(m.Farm is null)||!m.HasPower||m.Output is not {} output||
           m.Data.Output!=output.Recipe||!Key(output.Recipe.Item)||output.Recipe.Capacity<=0||output.Count<=0||output.Count>output.Recipe.Capacity||
           !float.IsFinite(output.Progress)||output.Progress<0||output.Progress>1||m.Operators!=1)return false;
        sku=output.Recipe.Item;return true;
    }
    internal static bool PassiveSku(ItemInfo? info)=>info is {Type:FcsRecordType.Item,Function:0,IsFood:false,TradeItem:true,Width:>0,Height:>0,Charges:>0 and <=1};
    internal static bool InputDemand(Machine target,string sku,out int index,out int room,out float rate)
    {
        index=-1;room=0;rate=0;
        if(!Key(sku)||target.Craft is not null||target.Data.IsCrafting||target.Data.IsResearch||target.Data.IsFuelGenerator||
           !(target.Data.IsProducer||target.Data.Farm is not null)||(target.Data.Farm is null)!=(target.Farm is null)||!target.HasPower)return false;
        var matching=target.Inputs.Select((x,i)=>(x,i)).Where(x=>x.x.Item==sku).Take(2).ToArray();
        if(matching is not [(var slot,var i)]||target.Data.Inputs.Count!=target.Inputs.Length||
           target.Data.Inputs[i]!=slot.Recipe||!target.FillOrder.Contains(slot)||slot.Count<0||slot.StrayCount!=0||
           slot.Level!=0||!float.IsFinite(slot.Rate)||slot.Rate<=0||slot.Recipe.Capacity<=0||slot.Count>slot.Recipe.Capacity||slot.FillRoom<=0)return false;
        index=i;room=slot.FillRoom;rate=slot.Rate;return true;
    }
    internal static bool WarehouseRoom(Machine target,ItemInfo info)
    {
        if(!PassiveSku(info)||!target.Data.IsStorageBuilding||target.ShopStock||target.Storage is not {} grid||
           grid.Backpack is not null||grid.Width!=target.Data.StorageWidth||grid.Height!=target.Data.StorageHeight||
           target.Craft is not null||target.Output is not null||target.Inputs.Length!=0||target.Operators!=0||
           !target.Data.Accepts(info.Id,info.Type))return false;
        // FindCell is read-only and requires a distinct full cell, never inferred merging.
        return grid.FindCell("main",info.Width,info.Height,out _,out _);
    }
    static bool Security(TaskType t)=>t is TaskType.PatrolTown or TaskType.Patrol or TaskType.ManTheGate
        or TaskType.StandAtGuardNodeHomebuilding or TaskType.StandAtGuardNodeHometownOutside
        or TaskType.StandAtGuardNodeHomebuildingIndoorsOnly or TaskType.StandAtBuildingGuardNode
        or TaskType.StandAtBuildingDefensiveNode or TaskType.ArrestTarget or TaskType.ArrestTargetsCarriedPerson
        or TaskType.ManATurret or TaskType.ManATurretOnBuilding or TaskType.RaidTown or TaskType.AttackTown
        or TaskType.WorkTheSlaves or TaskType.CarryWoundedSlaves or TaskType.Bodyguard;
    internal static TaskType RoleTask(Purpose purpose)=>purpose==Purpose.ConsumerInput?TaskType.FillMachine:TaskType.OperateStorage;
    internal static bool ValidDeclarations(IReadOnlyList<RoleDeclaration> roles)=>roles.Count<=16&&roles.All(x=>x is not null&&x.Purpose is Purpose.ConsumerInput or Purpose.ResourceWarehouse&&
        x.TaskCode>=SimulationExtensions.FirstModCode&&Key(x.TaskRecord)&&Key(x.OwnerMod))&&roles.Select(x=>x.TaskCode).Distinct().Count()==roles.Count&&roles.Select(x=>x.TaskRecord).Distinct(StringComparer.Ordinal).Count()==roles.Count;
    internal static RoleSpec? ResolveCustomRole(GameDatabase db,SimulationExtensions? extensions,RoleDeclaration role)
    {
        if(!ValidDeclarations([role])||extensions is null||db.Find(role.TaskRecord) is not {Type:FcsRecordType.AiTask} record)return null;
        var task=AiTask.From(record);var type=(TaskType)role.TaskCode;
        if(!RoleSafety.RecordSafe(task,type,role.TaskRecord)||
           !extensions.GoalTypes.TryGetValue(type,out var claim)||claim.Owner!=role.OwnerMod||extensions.TaskOwners.GetValueOrDefault(type)!=role.OwnerMod)return null;
        // Explicit semantic declaration plus actual loader claim, still not proof of dispatch or transaction authority.
        return new(role.Purpose,type,role.TaskRecord,role.OwnerMod,true);
    }
    internal static bool DeclaredRole(IEnumerable<AiGoal> active,IEnumerable<AiGoal> all,TaskType needed,int hour,AiGoal? current,string? exactRecord=null)
    {
        if(hour is <0 or >23||all.Any(g=>Security(g.Task.Type))||current is {} duty&&(Security(duty.Task.Type)||duty.Task.Priority is not(TaskPriority.NonUrgent or TaskPriority.Fluff)))return false;
        var exact=active.Where(g=>g.Task.Type==needed&&g.Task.Priority==TaskPriority.NonUrgent&&float.IsFinite(g.Weight)&&g.Weight>0&&g.InWindow(hour)).Take(2).ToArray();
        return exact is [var one]&&(exactRecord is null||one.Task.Id==exactRecord);
    }
    sealed record Worker(CharacterId Id,int Slot,CharacterCold Cold,Squad Team,AiRole Role,IReadOnlyList<AiGoal> Goals,IReadOnlyList<AiGoal> All);
    // One exact global census per serial observation; retain only locally relevant
    // identities. Saturate duplicate counts at two: the only admission is exactly one.
    // A truncated census is never accepted as uniqueness evidence.
    internal static Dictionary<CharacterId,int>? CountMembership(IEnumerable<CharacterId> all,IReadOnlySet<CharacterId> needed,int maxVisits,out int visited)
    {
        visited=0;
        if(maxVisits<0)return null;
        var counts=new Dictionary<CharacterId,int>();
        if(needed.Count==0)return counts;
        foreach(var id in all)
        {
            if(visited==maxVisits)return null;
            visited++;
            if(needed.Contains(id))counts[id]=Math.Min(2,counts.GetValueOrDefault(id)+1);
        }
        return counts;
    }
    static Worker? ResolveWorker(World w,PopulationData p,TownSite town,int owner,Squad team,CharacterId who,IReadOnlyDictionary<CharacterId,int> membership)
    {
        if(team.Town!=town.Index||team.Faction!=owner||team.Shop is not null||team.Ai is not {Contract:null,Current:{} pkg} mind||
           team.HomeBuilding is not {CanHouse:true} home||home.IsShop||w.Fixtures.IsDestroyed(home)||
           p.LevelOwnerOf(home,owner)!=owner||town.Buildings.Count(b=>ReferenceEquals(b,home))!=1||
           membership.GetValueOrDefault(who)!=1||!w.Characters.TryResolveNext(who,out int i)||!w.Characters.IsAlive(who)||
           w.Characters.Cold(i) is not {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} c||
           c.SquadId!=team.Id||c.Faction!=owner||c.NpcClass!=FundamentalType.Civilian||c.OrderQueue.Count!=0||c.Guarding||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
           c.HaulSite is not null||c.HaulFetch is not null||CarrySystem.Asleep(w.Characters,i)||!Surface(w,w.Characters.Next[i].Position))return null;
        var role=AiSystem.RoleOf(w,team,who,c);
        if(role is AiRole.Slave or AiRole.Unused)return null;
        return new(who,i,c,team,role,pkg.Goals(role).ToArray(),mind.Packages.SelectMany(g=>g.Package.Roles).SelectMany(g=>g).ToArray());
    }
    static bool Approach(World w,AiSystem ai,TownBuilding site,CharacterHot row,Vector3 from,out Vector3 point)
    {
        point=default;if(!NativeContactMethods||!Finite(from))return false;
        var marker=WorkMarker!(ai,w,site,from);
        if(!Finite(marker)||w.Walkability.FloorNear(marker.X,marker.Z,marker.Y,8) is not {} floor||!Surface(w,floor)||Vector3.Distance(marker,floor)>8)return false;
        row.Position=floor;row.Velocity=Vector3.Zero;row.Task=(byte)CharacterTask.Idle;
        if(!AtWorkplace!(ai,w,in row,site))return false;point=floor;return true;
    }
    static bool ProducerContact(World w,AiSystem ai,Endpoint source,Worker worker,int hour,out Vector3 contact)
    {
        contact=default;var c=worker.Cold;var row=w.Characters.Next[worker.Slot];
        if(!DeclaredRole(worker.Goals,worker.All,TaskType.AutoLabouringMines,hour,c.Ai?.Duty)||
           c.Ai is not {Behaviour:AiBehaviour.Work,WorkOperate:{} post,Step:TaskType.OperateMachinery}||!ReferenceEquals(post,source.Site)||
           !c.Operating||row.Task!=(byte)CharacterTask.Idle||row.Velocity.LengthSquared()>1||
           !AtWorkplace!(ai,w,in row,source.Site)||!Approach(w,ai,source.Site,row,row.Position,out contact)||Vector3.Distance(row.Position,contact)>4)return false;
        return true;
    }
    // Custom logistics are opt-in only: evaluate the same effective native role list
    // used by the chooser, not merely the authored package, and reject collisions
    // with race/faction own lists even when they are outside the current hour.
    static bool EffectivePorterRole(World w,Worker worker,RoleSpec spec,int hour,out IReadOnlyList<AiGoal> goals)
    {
        goals=worker.Goals;
        if(spec.RegisteredModGoal)
        {
            if(spec.Record is not {} record||worker.Cold.Ai is not {} ai||worker.Team.Ai is not {Current:{}} board)return false;
            goals=(board.RelaxWithLeader.Of(w,worker.Role)??board.Roles[(int)worker.Role]).ToArray();
            if(!RoleSafety.Admitted(goals,ai.RaceGoals,spec.Task,record,hour))return false;
        }
        return DeclaredRole(goals,worker.All,spec.Task,hour,worker.Cold.Ai?.Duty,spec.Record);
    }
    static bool PorterContact(World w,AiSystem ai,Endpoint source,Endpoint target,Worker worker,ItemInfo item,RoleSpec spec,int hour,out Vector3 from,out Vector3 to,out string actualRoleRecord)
    {
        from=to=default;actualRoleRecord="";var c=worker.Cold;var row=w.Characters.Next[worker.Slot];
        if(!EffectivePorterRole(w,worker,spec,hour,out var eligibleGoals)||c.Operating||worker.Team.AssignedWork is not null||c.Ai?.WorkActive==true||c.Race is not {} race||race.SpecialFood.Contains(item.Id)||
           c.Ai?.Duty is {} duty&&duty.Task.Type!=spec.Task&&duty.Task.Type is not(TaskType.StayInHome or TaskType.Idle or TaskType.StandStill)||
           row.Task!=(byte)CharacterTask.Idle||row.Velocity.LengthSquared()>1||c.Inventory is not {} bag||bag.Backpack is not null||
           bag.All().Any(i=>i.Record==item.Id)||!bag.FindCell("main",item.Width,item.Height,out _,out _)||
           !Approach(w,ai,source.Site,row,row.Position,out from)||!Approach(w,ai,target.Site,row,from,out to)||
           Vector3.Distance(row.Position,from)>280||Vector3.Distance(from,to) is <8 or >280)return false;
        actualRoleRecord=eligibleGoals.Single(g=>g.Task.Type==spec.Task&&(spec.Record is null||g.Task.Id==spec.Record)&&g.Task.Priority==TaskPriority.NonUrgent&&float.IsFinite(g.Weight)&&g.Weight>0&&g.InWindow(hour)).Task.Id;
        // Geometry only; actual independent full native paths and real goal/contact must be certified later.
        return true;
    }
    internal static Candidate[] SelectUnique(IEnumerable<Candidate> rows,out int ambiguous)
    {
        var a=rows.ToArray();
        bool Valid(Candidate x)=>Key(x.Town)&&Key(x.Owner)&&Key(x.Source)&&Key(x.Target)&&Key(x.Sku)&&Key(x.Producer)&&Key(x.Porter)&&Key(x.SourceRecord)&&Key(x.TargetRecord)&&Key(x.ProducerRole)&&Key(x.PorterRole)&&
            Key(x.PorterRoleRecord)&&x.PorterNativeTask==((TaskType)x.PorterTaskCode).ToString()&&x.StockChooserImplemented==(TaskBehaviours.Of((TaskType)x.PorterTaskCode)!=AiBehaviour.None)&&
            (x.RegisteredModGoal?x.PorterTaskCode>=SimulationExtensions.FirstModCode&&Key(x.PorterClaimOwner):x.PorterTaskCode==(int)RoleTask(x.Destination)&&x.PorterClaimOwner is null)&&
            x.Source!=x.Target&&x.Producer!=x.Porter&&x.SourceUnits>0&&x.TargetRoom>0&&Finite(x.ProducerContact)&&Finite(x.SourceApproach)&&Finite(x.TargetApproach)&&Finite(x.PorterOrigin)&&
            (x.Destination==Purpose.ConsumerInput?x.InputSlot>=0&&float.IsFinite(x.InputRate)&&x.InputRate>0:x.Destination==Purpose.ResourceWarehouse&&x.InputSlot==-1&&x.InputRate==0);
        a=a.Where(Valid).ToArray();
        // Reject repeated/competing physical endpoints AND actor conflict, not merely duplicate strings.
        var endpoints=new Dictionary<string,int>(StringComparer.Ordinal);
        var actors=new Dictionary<string,int>(StringComparer.Ordinal);
        static void Add(Dictionary<string,int> counts,string key)=>counts[key]=counts.GetValueOrDefault(key)+1;
        foreach(var row in a){Add(endpoints,row.Source);Add(endpoints,row.Target);Add(actors,row.Producer);Add(actors,row.Porter);}
        var selected=a.Where(x=>endpoints[x.Source]==1&&endpoints[x.Target]==1&&actors[x.Producer]==1&&actors[x.Porter]==1).ToArray();
        ambiguous=a.Length-selected.Length;
        return selected.OrderBy(x=>x.Town,StringComparer.Ordinal).ThenBy(x=>x.Source,StringComparer.Ordinal).ToArray();
    }
    internal static bool TryRebind(World w,Frame prior,Candidate proposed,out Candidate? current)
    {
        current=null;
        if(!ReferenceEquals(prior.Scope,w)||prior.Tick!=w.Tick||prior.MachineVersion!=w.Machines.Version||prior.Candidates.Count(x=>x==proposed)!=1)return false;
        var fresh=Discover(w,prior.Declarations);
        if(fresh.Tick!=prior.Tick||fresh.MachineVersion!=prior.MachineVersion||fresh.Candidates.Where(x=>x==proposed).Take(2).ToArray() is not [var exact])return false;
        current=exact;return true;
    }
    internal static Frame Discover(World w,IReadOnlyList<RoleDeclaration>? supplied=null)
    {
        var declarations=supplied?.ToArray()??[];
        Frame Fail(string reason)=>new(w,w.Tick,w.Machines.Version,[],0,reason,Declarations:declarations);
        if(!ValidDeclarations(declarations))return Fail("invalid-role-declaration");
        if(w.Settings.Server is not null||w.Players.Seats.Count!=1||!NativeContactMethods||w.SystemOf<PopulationSystem>()?.Data is not {} p||
           w.SystemOf<AiSystem>() is not {} ai||w.SystemOf<ProductionSystem>() is not {} production||!double.IsFinite(w.GameHours)||w.GameHours<0)return Fail("native-scope-unavailable");
        var roleSpecs=new List<RoleSpec>{new(Purpose.ConsumerInput,RoleTask(Purpose.ConsumerInput),null,null,false),new(Purpose.ResourceWarehouse,RoleTask(Purpose.ResourceWarehouse),null,null,false)};
        foreach(var declaration in declarations)
        {
            if(ResolveCustomRole(p.Db,ai.Extensions,declaration) is not {} spec)return Fail("unclaimed-or-incorrect-custom-role-declaration");
            roleSpecs.Add(spec);
        }
        var towns=p.Sites.Where(t=>Key(t.InstanceId)&&t.Buildings.Any(b=>Loaded(w,b.Position))).Take(MaxTowns+1).ToArray();
        if(towns.Length>MaxTowns)return Fail("bounded-town-census-exceeded");
        int seenSites=0,seenActors=0,producerCount=0,demandCount=0,localAmbiguous=0,hour=(int)(w.GameHours%24);var rows=new List<Candidate>();
        // Prequalify local rosters before the single bounded global membership scan.
        var rosters=new Dictionary<int,(int Owner,(Squad Team,CharacterId Id)[] Members)>();
        foreach(var town in towns)
        {
            if(p.Sites.Count(t=>t.InstanceId==town.InstanceId)!=1||p.FactionOfSite(town.Index) is not (>=0 and var owner)||owner==w.Player.Faction||!Key(p.FactionId(owner)))continue;
            var local=w.Squads.All.Where(s=>s.Town==town.Index&&s.Faction==owner).SelectMany(s=>s.Members.Select(id=>(s,id))).Take(MaxActors-seenActors+1).ToArray();
            seenActors+=local.Length;if(seenActors>MaxActors)return Fail("bounded-actor-census-exceeded");
            if(!rosters.TryAdd(town.Index,(owner,local)))return Fail("duplicate-native-town-index");
        }
        var required=rosters.Values.SelectMany(x=>x.Members).Select(x=>x.Id).ToHashSet();
        var membership=CountMembership(w.Squads.All.SelectMany(x=>x.Members),required,MaxGlobalMembershipVisits,out _);
        if(membership is null)return Fail("bounded-global-membership-census-exceeded");
        foreach(var town in towns)
        {
            if(!rosters.TryGetValue(town.Index,out var scoped))continue; var owner=scoped.Owner;
            var placements=town.Buildings.Where(b=>Loaded(w,b.Position)).ToArray();seenSites+=placements.Length;if(seenSites>MaxSites)return Fail("bounded-site-census-exceeded");
            var sites=placements.Select(b=>Resolve(w,p,production,town,owner,b)).OfType<Endpoint>().ToArray();
            var people=scoped.Members.Select(x=>ResolveWorker(w,p,town,owner,x.Team,x.Id,membership)).OfType<Worker>().ToArray();
            foreach(var source in sites)
            {
                if(!StockOutput(source.Machine,out string sku)||p.Items.Info(sku) is not {} item||!PassiveSku(item))continue;
                var producers=people.Where(a=>ProducerContact(w,ai,source,a,hour,out _)).Take(2).ToArray();
                if(producers.Length>1){localAmbiguous++;continue;}
                if(producers is not [var producer]||!ProducerContact(w,ai,source,producer,hour,out var producerContact))continue;producerCount++;
                foreach(var target in sites.Where(x=>x.Site.Key!=source.Site.Key&&!ReferenceEquals(x.Machine,source.Machine)))
                {
                    Purpose purpose;int index=-1,room;float rate=0;
                    if(InputDemand(target.Machine,sku,out index,out room,out rate))purpose=Purpose.ConsumerInput;
                    else if(WarehouseRoom(target.Machine,item)){purpose=Purpose.ResourceWarehouse;room=1;}
                    else continue;
                    demandCount++;
                    foreach(var porter in people.Where(a=>a.Id!=producer.Id))
                    foreach(var spec in roleSpecs.Where(x=>x.Purpose==purpose))
                    {
                        if(!PorterContact(w,ai,source,target,porter,item,spec,hour,out var from,out var to,out var roleRecord))continue;
                        rows.Add(new(town.InstanceId!,p.FactionId(owner)!,source.Machine.Site,target.Machine.Site,sku,producer.Id.ToString(),porter.Id.ToString(),purpose,
                            source.Machine.Data.Id,target.Machine.Data.Id,producer.Role.ToString(),porter.Role.ToString(),(int)spec.Task,spec.Task.ToString(),roleRecord,spec.Owner,TaskBehaviours.Of(spec.Task)!=AiBehaviour.None,spec.RegisteredModGoal,source.Machine.Output!.Count,room,rate,index,producerContact,from,to,w.Characters.Next[porter.Slot].Position));
                        if(rows.Count>MaxRows)return Fail("bounded-candidate-census-exceeded");
                    }
                }
            }
        }
        var unique=SelectUnique(rows,out int ambiguous);
        return new(w,w.Tick,w.Machines.Version,unique,ambiguous+localAmbiguous,unique.Length>0?"detached-native-role-and-endpoint-candidates-not-path-or-authority":"no-unique-eligible-native-candidate",producerCount,demandCount,rows.Count,declarations);
    }
}
#endif
