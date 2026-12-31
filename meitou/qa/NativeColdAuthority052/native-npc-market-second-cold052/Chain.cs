using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
sealed class Chain(GameDatabase db,PopulationData data,ItemFactory items,SimulationExtensions ext,TaskType type,TaskType walkType,string record,string owner,ProductionSystem production,AiSystem ai,ITaskHandler movement,IWalkability ground,Discovery discovery,int maxLots):ITickSystem,IChooserOwner,IModGoal,ITaskOwner,ITaskHandler
{
    private CharacterId _producer,_porter;private TownBuilding _sourceSite=null!,_targetSite=null!;private Machine _source=null!,_target=null!;private int _owner;private bool _offer;
    private Vector3 origin,sourcePos,destPos;private PathResult p1=null!,r1=null!,p2=null!,r2=null!;private (int Count,float Level)[] _inputs=[];private World? _world;private Inventory? _bag;private InputSlot? _destInput;private (int Count,float Level)[] _targetBefore=[];private Discovery.Candidate? _candidate;private bool _started;private bool _finished;private int _round;private int _observedSource;private long _sourceTick=-1;private float _sourceProgress;public int NativeReplenished {get;private set;}private bool _roundReplenished;private string? _priorDeliveredSource,_priorDeliveredTarget;private CharacterId _priorDeliveredCarrier;private Vector3 _walkTarget,_legStart,_last;private bool _pathSeen;private float _maxDistance;private int _legFrames;
    public bool Enabled=true;public string? Fault {get;private set;}public int ObservedCandidates,Produced,Questions,Positives,Starts,Issues,NativeStarts,Picked,Deposited,Frames1,Frames2,Ends;
    public ItemInstance? Token {get;private set;}
    public sealed record Receipt(string Sku,string Source,string Target,CharacterId Carrier,int InputBefore,int InputAfter,long Tick);
    public List<Receipt> Receipts {get;}=[];
    public bool ReadyForNext=>_candidate==null&&!_finished&&Fault==null;
    public string Report=>$"produced={Produced} asks={Questions} positive={Positives} starts={Starts} issues={Issues} nativeStarts={NativeStarts} picked={Picked} deposited={Deposited} frames={Frames1}/{Frames2} ends={Ends}";
    bool Bind(World w,Discovery.Candidate c)
    {
        if(ground is not OpenGroundWalkability||_candidate!=null||Receipts.Any(r=>r.Source==c.Source||r.Sku==c.Sku)||Receipts.Count>0&&(c.Destination!=_priorDeliveredTarget||c.Porter!=_priorDeliveredCarrier||c.Source==_priorDeliveredSource)||c.Purpose!="ConsumerInput"||c.Tick!=w.Tick||c.RegistryVersion!=w.Machines.Version||w.Machines.Find(c.Source) is not {} source||w.Machines.Find(c.Destination) is not {} target||production.TownGoods(c.Source) is not {} sg||production.TownGoods(c.Destination) is not {} tg||sg.Owner!=c.Owner||tg.Owner!=c.Owner||source.Output is not {Count:1} output||output.Recipe.Item!=c.Sku||!w.Characters.TryResolveNext(c.Porter,out int s))return false;
        var a=data.Sites.SelectMany(t=>t.Buildings).Where(b=>b.Key==sg.Building).Take(2).ToArray();
        var b=data.Sites.SelectMany(t=>t.Buildings).Where(b=>b.Key==tg.Building).Take(2).ToArray();
        if(a is not [var ss]||b is not [var ts]||w.Characters.Cold(s)?.Inventory is not {} bag||target.Output is not {Count:0,Progress:0}||target.Operators!=0||target.Storage!=null||!target.Inputs.Select(i=>i.Recipe).SequenceEqual(target.Data.Inputs)||target.Inputs.Any(i=>i.Idle||i.Rate!=i.Recipe.Rate||i.Item!=i.Recipe.Item||i.Strays.Count!=0)||target.Inputs.Where(i=>i.Recipe.Item==c.Sku).Take(2).ToArray() is not [var input]||input.Rate<=0||input.Count>=input.Recipe.Capacity||input.Level!=0||input.Strays.Count!=0||!target.FillOrder.Contains(input))return false;
        _world=w;
        origin=w.Characters.Next[s].Position;sourcePos=WorkMarker(ai,w,ss,origin);destPos=WorkMarker(ai,w,ts,sourcePos);
        if(Vector3.Distance(origin,sourcePos)<8||Vector3.Distance(sourcePos,destPos)<8||!Dry(origin)||!Dry(sourcePos)||!Dry(destPos)||sourcePos!=sg.Position||destPos!=tg.Position)return false;
        p1=ground.FindPath(origin,sourcePos);r1=ground.FindPath(sourcePos,origin);p2=ground.FindPath(sourcePos,destPos);r2=ground.FindPath(destPos,sourcePos);
        if(!PathsOk)return false;
#if LEB_NPC_WORK_COLD_QA
        if(discovery.Resume is {} resume&&!resume.Reserve(w,c,production))return false;
#endif
        _producer=c.Producer;_porter=c.Porter;_sourceSite=ss;_targetSite=ts;_source=source;_target=target;_owner=c.Owner;_inputs=source.Inputs.Select(i=>(i.Count,i.Level)).ToArray();_bag=bag;_destInput=input;_targetBefore=target.Inputs.Select(i=>(i.Count,i.Level)).ToArray();
        _candidate=c;_roundReplenished=false;_observedSource=output.Count;_sourceProgress=output.Progress;_sourceTick=w.Tick;Produced++;_round++;Console.WriteLine($"GENERIC_BOUND t={w.Tick} source={c.Source} target={c.Destination} sku={c.Sku} owner={c.Owner} actor={c.Porter} producer={c.Producer} footprint={c.Width}x{c.Height}");return true;
    }
    bool Dry(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)&&p.Y>WorldWater.Height&&ground.IsOnSurface(p.X,p.Z,p.Y)&&ground.InteriorNear(p,4)==null&&_world is {} w&&w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true&&w.LoadedZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true&&w.RequestedZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true;
    public void Register(ChooserRegistry chooser)=>chooser.Goal(type,this);
    public void RegisterTasks(TaskHandlers tasks)=>tasks.Register(walkType,this);
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot state,TownBuilding site);
    delegate Vector3 Marker(AiSystem ai,World w,TownBuilding site,Vector3 from);
    static readonly AtWork Contact=typeof(AiSystem).GetMethod("AtWorkplace",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<AtWork>();
    static readonly Marker WorkMarker=typeof(AiSystem).GetMethod("WorkMarker",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<Marker>();
    bool Exact(PathResult route,Vector3 start,Vector3 end)
    {
        if(route is not {Found:true,IsProvisional:false,Unreachable:false}||route.Points.Count<2||route.Points.Count>128||route.Points[0]!=start||route.Points[^1]!=end)return false;
        float length=0;for(int i=1;i<route.Points.Count;i++){var a=route.Points[i-1];var b=route.Points[i];var span=Vector3.Distance(a,b);if(!float.IsFinite(span)||span>600||!ground.LineOfSight(a,b))return false;length+=span;int n=Math.Max(1,(int)Math.Ceiling(span/8));for(int j=0;j<=n;j++)if(!Dry(Vector3.Lerp(a,b,(float)j/n)))return false;}
        return length>=8&&length<=600;
    }
    bool PathsOk=>Exact(p1,origin,sourcePos)&&Exact(r1,sourcePos,origin)&&Exact(p2,sourcePos,destPos)&&Exact(r2,destPos,sourcePos);
    string Sku=>_source.Output!.Recipe.Item;
    static bool Plain(ItemInstance i,string sku)=>i.Record==sku&&i.Type==FcsRecordType.Item&&i.Quantity==1&&i.Contents is null&&!i.Death&&!i.Unique&&!i.IsLocked&&i.Lock is null&&i.Mark==StolenMark.None&&i.ItemFunction==0&&i.MaxCharges==1&&i.Charges==1&&i.Width>0&&i.Height>0;
    sealed record Variant(string Record,FcsRecordType Type,int Qty,string Material,string Company,int Level,int QualityBits,int ChargeBits,int MaxChargeBits,string Tags,StolenMark Mark,bool Death,bool Unique,bool Rotated,int Width,int Height,Inventory? Contents,string Crafter,string Clan,string Uniform,int Function);
    static Variant State(ItemInstance i)=>new(i.Record,i.Type,i.Quantity,i.MaterialId,i.CompanyId,i.Level,BitConverter.SingleToInt32Bits(i.Quality),BitConverter.SingleToInt32Bits(i.Charges),BitConverter.SingleToInt32Bits(i.MaxCharges),i.Tags,i.Mark,i.Death,i.Unique,i.Rotated,i.Width,i.Height,i.Contents,i.Crafter,i.CrafterClan,i.Uniform,i.ItemFunction);
    Variant? _variant;
    bool BagUnique(World w,Inventory bag)=>bag.Backpack is null&&w.Machines.All.All(m=>!ReferenceEquals(m.Storage,bag))&&w.Fixtures.All.All(f=>!ReferenceEquals(f.Contents,bag))&&w.Squads.All.All(s=>!ReferenceEquals(s.Shop?.Stock,bag))&&Enumerable.Range(0,w.Characters.HighWater).Count(i=>ReferenceEquals(w.Characters.Cold(i)?.Inventory,bag))==1&&Enumerable.Range(0,w.Characters.HighWater).All(i=>!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,bag));
    bool Cut(World w,out int slot,out CharacterCold cold,out Inventory bag,out InputSlot input)
    {
        slot=-1;cold=null!;bag=null!;input=null!;
        if(!Enabled||Fault!=null||!ReferenceEquals(w,_world)||_candidate is null||_round!=Produced||Deposited!=_round-1||!PathsOk||!ReferenceEquals(w.Walkability,ground)||_producer==_porter||!RoleSafety.Owned(db,ext,type,record,owner)||!ext.GoalTypes.TryGetValue(walkType,out var claim)||claim.Owner!=owner||ext.TaskOwners.GetValueOrDefault(walkType)!=owner||
           !ReferenceEquals(w.Machines.Find(_source.Site),_source)||!ReferenceEquals(w.Machines.Find(_target.Site),_target)||production.TownGoods(_source.Site) is not {} sg||production.TownGoods(_target.Site) is not {} tg||sg.Owner!=_owner||tg.Owner!=_owner||sg.Building!=_sourceSite.Key||tg.Building!=_targetSite.Key||sg.RecordId!=_sourceSite.BuildingId||tg.RecordId!=_targetSite.BuildingId||sg.Position!=sourcePos||tg.Position!=destPos||_source.Site==_target.Site||_source.Output?.Recipe.Item!=_candidate.Sku||
           _source.Output is not {} output||output.Count!=(Picked==_round-1?1:_observedSource)||!_source.Inputs.Select(i=>(i.Count,i.Level)).SequenceEqual(_inputs)||_source.Inputs.Any(i=>i.Strays.Count!=0)||!_target.Data.IsProducer||_target.Data.IsAutomatic||_target.ShopStock||_target.Storage!=null||_target.Operators!=0||_target.Output is not {Count:0,Progress:0}||!_target.Inputs.Select(i=>i.Recipe).SequenceEqual(_target.Data.Inputs)||_target.Inputs.Any(i=>i.Idle||i.Rate!=i.Recipe.Rate||i.Item!=i.Recipe.Item)||_destInput is not {} liveInput||_target.Inputs.Count(i=>i.Recipe.Item==Sku)!=1||!_target.Inputs.Any(i=>ReferenceEquals(i,liveInput))||!_target.FillOrder.Contains(liveInput)||liveInput.Count<0||liveInput.Count>=liveInput.Recipe.Capacity||liveInput.Level!=0||liveInput.Strays.Count!=0||_target.Inputs.Any(i=>i.Strays.Count!=0)||!_target.Inputs.Select(i=>(i.Count,i.Level)).SequenceEqual(_targetBefore)||
           items.Info(output.Recipe.Item) is not {Function:0,Charges:1} info||info.Width!=_candidate.Width||info.Height!=_candidate.Height||
           !w.Characters.TryResolveNext(_producer,out var p)||!w.Characters.TryResolveNext(_porter,out slot)||!w.Characters.IsAlive(_producer)||!w.Characters.IsAlive(_porter)||w.Characters.Cold(p) is not {IsPlayer:false} producer||producer.Faction!=_owner||w.Squads.Find(producer.SquadId)?.Members.Contains(_producer)!=true||
           w.Characters.Cold(slot) is not {IsPlayer:false,Ai:{} mind,Inventory:{} inv,InCombat:false,Fleeing:false,SlaveOwner:<0,SlaveState:0,IsImprisoned:false} porter||porter.Faction!=_owner||porter.SquadId==producer.SquadId||porter.NpcClass!=Meitou.Data.Gameplay.FundamentalType.Civilian||porter.Medical is {Dead:true} or {Incapacitated:true}||!porter.Carrying.IsNone||!porter.CarriedBy.IsNone||porter.Jobs.Count!=0||porter.OrderQueue.Count!=0||w.Squads.Find(porter.SquadId)?.Members.Contains(_porter)!=true||mind.Squad.Ai is not {Current:{}} board||!ReferenceEquals(inv,_bag)||!BagUnique(w,inv))return false;
        var towns=data.Sites.Where(t=>t.Buildings.Count(b=>ReferenceEquals(b,_sourceSite))==1&&t.Buildings.Count(b=>ReferenceEquals(b,_targetSite))==1).Take(2).ToArray();
        if(towns is not [var town]||data.FactionOfSite(town.Index)!=_owner||_sourceSite.Destroyed||_targetSite.Destroyed||_sourceSite.InsideOf!=null||_targetSite.InsideOf!=null)return false;
        if(Picked==_round-1?(inv.Items.Count!=0||!inv.FindCell("main",info.Width,info.Height,out _,out _)):(inv.Items.Count!=1||Token is null||!ReferenceEquals(inv.Items[0],Token)||!Plain(Token,Sku)||State(Token)!=_variant))return false;
        ref readonly var row=ref w.Characters.Next[slot];if(!Dry(row.Position)||!w.ActiveZones!.Contains(WorldLayout.ZoneOf(row.Position.X,row.Position.Z))||!w.LoadedZones!.Contains(WorldLayout.ZoneOf(row.Position.X,row.Position.Z))||!w.RequestedZones!.Contains(WorldLayout.ZoneOf(row.Position.X,row.Position.Z)))return false;
        var role=AiSystem.RoleOf(w,mind.Squad,_porter,porter);
        if(!RoleSafety.Admitted(board.RelaxWithLeader.Of(w,role)??board.Roles[(int)role],mind.RaceGoals,type,record,w.Hour))return false;
        cold=porter;bag=inv;input=liveInput;return true;
    }
    bool Held(World w,int slot)=>ModGoals.Holds(w,slot,type)&&w.Characters.Cold(slot)?.Ai?.Duty is {} duty&&duty.Task.Id==record;
    public void Schedule(World w)=>_offer=(_started||_candidate is {} c&&w.Tick-c.Tick<=300)&&Cut(w,out _,out _,out _,out _);
    public float Desire(in ModGoalAsk ask){Interlocked.Increment(ref Questions);bool pass=_offer&&ask.Id==_porter&&ask.Type==type&&ask.Targeting==TaskTargetType.Specific&&!ask.PlayerSide&&!ask.InCombat&&(ask.Self.Task==(byte)CharacterTask.Idle||ask.Running&&ask.Self.Task==(byte)CharacterTask.GoTo&&ask.RunningRow==walkType);if(pass)Interlocked.Increment(ref Positives);return pass?1:0;}
    public bool Start(World w,in ModGoalStart ask){if(_started||_candidate is null||w.Tick-_candidate.Tick>300||!Cut(w,out int slot,out var cold,out _,out _)||ask.Id!=_porter||ask.Slot!=slot||ask.Type!=type||!RoleSafety.Selected(cold.Ai?.Goal,type,record,ask.Targeting,w.Hour)||w.Characters.Next[slot].Position!=origin||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle)return false;_started=true;Starts++;Console.WriteLine($"NATIVE_START t={w.Tick} porter={ask.Id} stock={_source.Output!.Count}");return true;}
    bool Issue(World w,int slot,Vector3 target)
    {
        if(Issues>=_round*2||!Cut(w,out int exact,out _,out _,out _)||exact!=slot||!Held(w,slot)||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle)return false;
        _legStart=_last=w.Characters.Next[slot].Position;_walkTarget=target;_pathSeen=false;_maxDistance=0;_legFrames=0;
        if(Issues==(_round-1)*2&&(_legStart!=origin||target!=sourcePos)||Issues==_round*2-1&&(Picked!=_round||Vector3.Distance(_legStart,sourcePos)>2||target!=destPos||!ground.LineOfSight(_legStart,sourcePos)))return false;
        if(TaskStart.Walk(w,slot,target,0,walkType,TaskSource.Goal)!=StartResult.Started)return false;
        Issues++;Console.WriteLine($"NATIVE_WALK t={w.Tick} porter={_porter} leg={Issues} from={_legStart} target={target}");return true;
    }
    public void Start(World w,int slot,in TaskRequest request){if(w.Characters.IdOf(slot)!=_porter||request.Row!=walkType||request.Task!=CharacterTask.GoTo||request.Source!=TaskSource.Goal||request.Point!=_walkTarget||!Held(w,slot))throw new Exception("foreign/unowned native row start");NativeStarts++;movement.Start(w,slot,request);}
    public void End(World w,int slot,CharacterTask task,TaskEnd why)=>movement.End(w,slot,task,why);
    public bool Done(World w,int slot,CharacterTask task)=>movement.Done(w,slot,task);
    bool ObserveArrival(World w,int slot,CharacterCold cold,TownBuilding site)
    {
        ref readonly var row=ref w.Characters.Next[slot];
        if(!ground.IsOnSurface(row.Position.X,row.Position.Z,row.Position.Y)||!float.IsFinite(row.Position.X)||!float.IsFinite(row.Position.Y)||!float.IsFinite(row.Position.Z))throw new Exception("walk left synthetic surface");
        if(cold.PathRequest>0&&cold.PathExact==int.MaxValue&&(row.Flags&(ushort)MoveFlags.HasPath)!=0&&cold.Path.Length>0&&cold.PathStart==_legStart&&cold.Path[^1]==_walkTarget)_pathSeen=true;
        float step=Vector3.Distance(row.Position,_last);if(step>30*w.TickSeconds+.01f)throw new Exception("teleport-sized motion");if(step>.001f){_legFrames++;if(Issues%2==1)Frames1++;else Frames2++;_maxDistance=Math.Max(_maxDistance,Vector3.Distance(row.Position,_legStart));}_last=row.Position;
        return _pathSeen&&cold.WalkEnd==WalkEnd.Finished&&row.Task==(byte)CharacterTask.Idle&&Vector3.Distance(row.Position,_walkTarget)<=2&&_maxDistance>=Vector3.Distance(_legStart,_walkTarget)-2&&_legFrames>=5&&Contact(ai,w,in row,site)&&Vector3.Distance(WorkMarker(ai,w,site,row.Position),_walkTarget)<=.01f;
    }
    // Explicit QA-owned serial counter->object transaction. Not the stock arbitrary CollectFrom role.
    bool Pickup(World w,int slot,Inventory bag,InputSlot input)
    {
        if(Picked!=_round-1||Token is not null||!Held(w,slot)||!Cut(w,out int exact,out _,out var liveBag,out var liveInput)||slot!=exact||!ReferenceEquals(bag,liveBag)||!ReferenceEquals(input,liveInput)||_source.Operators!=0||_source.Output is not {Count:1} output||!Contact(ai,w,in w.Characters.Next[slot],_sourceSite))return false;
        #if LEB_NPC_WORK_COLD_QA
        if(discovery.Resume is {} resume&&!resume.Pickup(w,_candidate!))return false;
#endif
        var unit=items.Create(Sku,1);if(unit is null||!Plain(unit,Sku)||bag.Items.Count!=0||bag.LimitOf(unit)<1||!bag.FindCell("main",unit.Width,unit.Height,out int x,out int y))return false;
        // Preallocate list before the cut: exact empty native bag cell, one unit, no merge, no user callback between native insert and counter debit.
        bag.Items.EnsureCapacity(1);var variant=State(unit);long before=w.Machines.Version;
        if(!bag.AddTo("main",unit)){if(bag.Items.Count!=0||output.Count!=1)throw new Exception("pickup refusal changed custody");return false;}
        if(bag.Items.Count!=1||!ReferenceEquals(bag.Items[0],unit)||State(unit)!=variant||unit.Section!="main"||unit.X!=x||unit.Y!=y)throw new Exception("native insertion postcondition mismatch; stop");
        output.Count--;if(_source.Status==1)_source.Status=2;w.Machines.Touch();
        if(output.Count!=0||w.Machines.Version!=before+1||!_target.Inputs.Select(i=>(i.Count,i.Level)).SequenceEqual(_targetBefore))throw new Exception("pickup counter postcondition mismatch; stop");
        #if LEB_NPC_WORK_COLD_QA
        if(discovery.Resume is {} granted&&!granted.MarkPicked(w,_candidate!))throw new Exception("cold raw exclusive pickup receipt mismatch; stop");
#endif
        Token=unit;_variant=variant;Picked++;_observedSource=0;_sourceTick=w.Tick;_sourceProgress=output.Progress;Console.WriteLine($"QA_SERIAL_PICKUP t={w.Tick} porter={_porter} output=1->0 bag=0->1 source={_source.Site} owner={_owner} exactFactorySku={Sku} bagCell={unit.X},{unit.Y} variantFootprint={unit.Width}x{unit.Height} charges={unit.Charges}/{unit.MaxCharges}");return true;
    }
    delegate void FillNative(ProductionSystem p,World w,CharacterCold actor,Machine m);
    static readonly FillNative FillInputs=typeof(ProductionSystem).GetMethod("FillInputs",BindingFlags.Instance|BindingFlags.NonPublic)!.CreateDelegate<FillNative>();
    bool Deposit(World w,int slot,Inventory bag,InputSlot input)
    {
        if(Picked!=_round||Deposited!=_round-1||Token is not {} item||!Held(w,slot)||!Cut(w,out int exact,out var actor,out var liveBag,out var liveInput)||slot!=exact||!ReferenceEquals(bag,liveBag)||!ReferenceEquals(input,liveInput)||!Contact(ai,w,in w.Characters.Next[slot],_targetSite)||bag.Items.Count!=1||!ReferenceEquals(bag.Items[0],item)||!Plain(item,Sku)||State(item)!=_variant)return false;
        int idx=Array.IndexOf(_target.Inputs,input);if(idx<0)return false;var before=input.Count;long v=w.Machines.Version;
        // Exact stock native row93 underlying method, not a direct ingredient counter write:
        // only one witnessed physical token in a unique bag and only one matching target slot.
        FillInputs(production,w,actor,_target);
        if(bag.Items.Count!=0||item.Quantity!=0||input.Count!=before+1||input.Level!=0||_source.Output!.Count!=_observedSource||w.Machines.Version!=v+1||_target.Inputs.Where((i,n)=>n!=idx).Select(i=>(i.Count,i.Level)).Where((x,j)=>x!=_targetBefore.Where((_,n)=>n!=idx).ElementAt(j)).Any())throw new Exception("native FillInputs postcondition mismatch; stop");
        #if LEB_NPC_WORK_COLD_QA
        if(discovery.Resume is {} resume&&!resume.Complete(w,_candidate!))throw new Exception("cold raw claim conservation");
#endif
        Receipts.Add(new(Sku,_source.Site,_target.Site,_porter,before,input.Count,w.Tick));_priorDeliveredSource=_source.Site;_priorDeliveredTarget=_target.Site;_priorDeliveredCarrier=_porter;Deposited++;Console.WriteLine($"NATIVE_FILL_INPUT t={w.Tick} porter={_porter} bag=1->0 source={_source.Site} output={_observedSource} target={_target.Site} sku={Sku} input={before}->{input.Count} otherSlotsUnchanged=True");return true;
    }
    bool ObserveSource(World w)
    {
        if(Picked!=_round||_sourceTick==w.Tick)return true;
        if(_source.Output is not {} output||_sourceTick!=w.Tick-1||output.Count<_observedSource||output.Count>_observedSource+1)return false;
        if(output.Count>_observedSource)
        {
            if(_roundReplenished||_observedSource!=0||output.Count!=1||_sourceProgress<=0||!w.Characters.TryResolveNext(_producer,out var i)||w.Characters.Cold(i) is not {Operating:true,Ai:{Behaviour:AiBehaviour.Work} mind}||mind.Goal?.Task.Type!=TaskType.AutoLabouringMines||mind.WorkOperate?.Key!=_sourceSite.Key||_source.Operators!=1||!Contact(ai,w,in w.Characters.Next[i],_sourceSite))return false;
            NativeReplenished++;_roundReplenished=true;Console.WriteLine($"NATIVE_SOURCE_REPLENISHED t={w.Tick} actor={_producer} site={_source.Site} output=0->1 priorProgress={_sourceProgress:R} separateNativeLot=True");
        }
        _observedSource=output.Count;_sourceProgress=output.Progress;_sourceTick=w.Tick;return true;
    }
    public void SlowWorld(World w)
    {
        if(_finished)return;
        if(_candidate is null)
        {
            var rows=discovery.Scan(w);ObservedCandidates+=rows.Count;
            if(Enabled&&rows is [var row])Bind(w,row);
            return;
        }
        if(!_started||Deposited==_round||Fault!=null)return;
        if(!ObserveSource(w)){Fault="unwitnessed-source-change";return;}
        if(w.Tick-_candidate.Tick>900){Fault="bounded-actout-expired";return;}
        if(!ModGoals.Holds(w,_porter.Slot,type)){if(Issues>(_round-1)*2)Fault="native-owned-goal-lost";return;}
        if(!Cut(w,out int slot,out var cold,out var bag,out var input)){Fault="held native candidate lost; no retry";return;}
        if(Issues==(_round-1)*2){if(!Issue(w,slot,sourcePos))throw new Exception("native source walk refused");return;}
        if(!ObserveArrival(w,slot,cold,Issues%2==1?_sourceSite:_targetSite))return;
        Console.WriteLine($"NATIVE_ARRIVAL t={w.Tick} leg={Issues} porter={_porter} position={w.Characters.Next[slot].Position} frames={Frames1}/{Frames2} legFrames={_legFrames}");
        if(Issues%2==1){if(!Pickup(w,slot,bag,input)||!Issue(w,slot,destPos))throw new Exception("pickup or second walk refused; no retry");}
        else if(!Deposit(w,slot,bag,input))throw new Exception("deposit refused; no retry");
    }
    public void End(World w,int slot,CharacterId id,TaskType t,ModGoalEnd why){if(id!=_porter||t!=type)throw new Exception("foreign end");Ends++;Console.WriteLine($"NATIVE_END t={w.Tick} porter={id} reason={why}");
        if(Deposited!=_round){Fault="native-ended-without-deposit";return;}
        _candidate=null;_started=false;_offer=false;Token=null;_variant=null;_finished=Deposited>=maxLots;}
}
