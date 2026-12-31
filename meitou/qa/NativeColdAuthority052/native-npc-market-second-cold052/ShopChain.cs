using System.Numerics;
using System.Reflection;
using Meitou.Data;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Kidnap;
sealed class ShopChain(GameDatabase db,PopulationData data,ItemFactory items,SimulationExtensions ext,TaskType type,TaskType walkType,string record,string owner,ProductionSystem production,AiSystem ai,ITaskHandler movement,IWalkability ground,Discovery discovery):ITickSystem,IChooserOwner,IModGoal,ITaskOwner,ITaskHandler
{
    private CharacterId _producer,_porter;private TownBuilding _sourceSite=null!,_targetSite=null!;private Machine _source=null!;private Fixture _target=null!;private TownFixture _declared=null!;private Squad _seller=null!;private int _owner;private bool _offer;
    private Vector3 origin,sourcePos,destPos,sourceMarker;private PathResult p1=null!,r1=null!,p2=null!,r2=null!;private (int Count,float Level)[] _inputs=[];private World? _world;private Inventory? _bag,_grid;private Meitou.Simulation.Trading.Shop? _shop;private int _town;private Discovery.Candidate? _candidate;private bool _started;private Vector3 _walkTarget,_legStart,_last;private bool _pathSeen;private float _maxDistance;
    public bool Enabled=true;
#if LEB_NPC_WORK_COLD_QA
    internal long? ExactColdRestock {get;set;}
#endif
    long ExpectedRestock=long.MaxValue;long ActBudget=1200;public string? Fault {get;private set;}public int ObservedCandidates,Produced,Questions,Positives,Starts,Issues,NativeStarts,Picked,Deposited,Frames1,Frames2,Ends;
    public ItemInstance? Token {get;private set;}
    public ItemInstance? DepositedToken=>Deposited==1?Token:null;
    public string Report=>$"produced={Produced} asks={Questions} positive={Positives} starts={Starts} issues={Issues} nativeStarts={NativeStarts} picked={Picked} deposited={Deposited} frames={Frames1}/{Frames2} ends={Ends}";
    delegate Vector3? AtStoreSpot(World w,GameDatabase db,string id,Vector3 from);
    static readonly AtStoreSpot StoreSpot=typeof(TownDutySystem).GetMethod("StoreSpot",BindingFlags.Static|BindingFlags.NonPublic)!.CreateDelegate<AtStoreSpot>();
    bool Bind(World w,Discovery.Candidate c)
    {
        if(ground is not OpenGroundWalkability||_candidate!=null||c.Purpose!="ShopAssortment"||c.Tick!=w.Tick||c.RegistryVersion!=w.Machines.Version||w.Machines.Find(c.Source) is not {} source||production.TownGoods(c.Source) is not {} goods||goods.Owner!=c.Owner||source.Output is not {Count:1} output||output.Recipe.Item!=c.Sku||w.Fixtures.Find(c.Destination) is not {} counter||counter.Owner!=c.Owner||counter.Contents is not {} grid||!w.Characters.TryResolveNext(c.Porter,out int s)||w.Characters.Cold(s)?.Inventory is not {} bag)return false;
        var sourceRows=data.Sites.SelectMany(t=>t.Buildings.Where(b=>b.Key==goods.Building).Select(b=>(Town:t,Building:b))).Take(2).ToArray();
        if(sourceRows is not [var ss]||data.FactionOfSite(ss.Town.Index)!=c.Owner)return false;
        var parents=ss.Town.Buildings.Where(b=>b.Key==counter.Building).Take(2).ToArray();if(parents is not [var house]||house.Fixtures.Where(f=>f.Id==counter.Id&&f.SellsToShoppers).Take(2).ToArray() is not [var declared])return false;
        var sellers=w.Squads.All.Where(x=>x.Faction==c.Owner&&x.Town==ss.Town.Index&&x.Shop is {Building:{} key} shop&&key==house.Key&&shop.Containers.SequenceEqual(new[]{counter.Id})).Take(2).ToArray();if(sellers is not [var seller])return false;
        #if LEB_NPC_WORK_COLD_QA
        if(ExactColdRestock is {} deadline){if(seller.Shop?.NextRestockTick!=deadline||deadline-w.Tick<1200)return false;ExpectedRestock=deadline;}
#endif
        _world=w;origin=w.Characters.Next[s].Position;sourceMarker=WorkMarker(ai,w,ss.Building,origin);
        // Actual native WorkMarker plus a prospective stopped exterior contact on the carrier's approach.
        // This synthetic offset avoids the earlier raw courier at the exact centre. Copy only, never move actors.
        var direction=origin-sourceMarker;direction.Y=0;if(!float.IsFinite(direction.Length())||direction.Length()<20)return false;
        sourcePos=sourceMarker+12*Vector3.Normalize(direction);sourcePos.Y=sourceMarker.Y;
        var prospective=w.Characters.Next[s];prospective.Position=sourcePos;prospective.Velocity=Vector3.Zero;prospective.Task=(byte)CharacterTask.Idle;
        if(!Contact(ai,w,in prospective,ss.Building)||StoreSpot(w,db,counter.Id,sourcePos) is not {} targetSpot)return false;destPos=targetSpot;
        prospective.Position=destPos;if(!Sales.StoreContact(w,in prospective,counter.Id)||!Dry(origin)||!Dry(sourcePos)||!Dry(destPos)||sourceMarker!=goods.Position)return false;
        p1=ground.FindPath(origin,sourcePos);r1=ground.FindPath(sourcePos,origin);p2=ground.FindPath(sourcePos,destPos);r2=ground.FindPath(destPos,sourcePos);if(!PathsOk)return false;
#if LEB_NPC_WORK_COLD_QA
        if(ExactColdRestock!=null)
        {
            float Length(PathResult route)=>route.Points.Zip(route.Points.Skip(1),(x,y)=>Vector3.Distance(x,y)).Sum();
            float speed=w.Characters.Next[s].WalkSpeed;
            if(!float.IsFinite(speed)||speed<=0||!float.IsFinite(w.TickSeconds)||w.TickSeconds<=0)return false;
            double ticks=Math.Ceiling((Length(p1)+Length(p2))/(speed*w.TickSeconds))+120;
            if(!double.IsFinite(ticks)||ticks>2400||ExpectedRestock-w.Tick<=ticks)return false;
            ActBudget=Math.Max(1200,(long)ticks);Console.WriteLine($"COLD_NATIVE_PATH_BUDGET t={w.Tick} lengths={Length(p1):R}/{Length(p2):R} speed={speed:R} budget={ActBudget}");
        }
#endif
        _producer=c.Producer;_porter=c.Porter;_sourceSite=ss.Building;_targetSite=house;_source=source;_target=counter;_declared=declared;_seller=seller;_owner=c.Owner;_bag=bag;_grid=grid;_shop=seller.Shop;_town=ss.Town.Index;_inputs=source.Inputs.Select(i=>(i.Count,i.Level)).ToArray();_candidate=c;Produced++;
        Console.WriteLine($"GENERIC_SHOP_BOUND t={w.Tick} source={c.Source} counter={c.Destination} sku={c.Sku} owner={c.Owner} actor={c.Porter} producer={c.Producer} sourceMarker={sourceMarker} contact={sourcePos} shopSpot={destPos}");return true;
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
        float length=0;for(int i=1;i<route.Points.Count;i++){var a=route.Points[i-1];var b=route.Points[i];float span=Vector3.Distance(a,b);if(!float.IsFinite(span)||span>600||!ground.LineOfSight(a,b))return false;length+=span;int n=Math.Max(1,(int)Math.Ceiling(span/8));for(int j=0;j<=n;j++)if(!Dry(Vector3.Lerp(a,b,(float)j/n)))return false;}return length>=8&&length<=600;
    }
    bool PathsOk=>Exact(p1,origin,sourcePos)&&Exact(r1,sourcePos,origin)&&Exact(p2,sourcePos,destPos)&&Exact(r2,destPos,sourcePos);
    string Sku=>_source.Output!.Recipe.Item;
    static bool Plain(ItemInstance i,string sku)=>i.Record==sku&&i.Type==FcsRecordType.Item&&i.Quantity==1&&i.Contents is null&&!i.Death&&!i.Unique&&!i.IsLocked&&i.Lock is null&&i.Mark==StolenMark.None&&i.ItemFunction==0&&i.MaxCharges==1&&i.Charges==1&&i.Width>0&&i.Height>0;
    sealed record Variant(string Record,FcsRecordType Type,int Qty,string Material,string Company,int Level,int QualityBits,int ChargeBits,int MaxChargeBits,string Tags,StolenMark Mark,bool Death,bool Unique,bool Rotated,int Width,int Height,Inventory? Contents,string Crafter,string Clan,string Uniform,int Function,string Colour,string CrafterPlayers,int StackLimit);
    static Variant State(ItemInstance i)=>new(i.Record,i.Type,i.Quantity,i.MaterialId,i.CompanyId,i.Level,BitConverter.SingleToInt32Bits(i.Quality),BitConverter.SingleToInt32Bits(i.Charges),BitConverter.SingleToInt32Bits(i.MaxCharges),i.Tags,i.Mark,i.Death,i.Unique,i.Rotated,i.Width,i.Height,i.Contents,i.Crafter,i.CrafterClan,i.Uniform,i.ItemFunction,i.ColourId,i.CrafterPlayers,i.StackLimit);
    Variant? _variant;
    bool GridUnique(World w,Inventory bag,Inventory grid)=>!ReferenceEquals(bag,grid)&&bag.Backpack is null&&grid.Backpack is null&&w.Machines.All.All(m=>!ReferenceEquals(m.Storage,bag)&&!ReferenceEquals(m.Storage,grid))&&w.Fixtures.All.Count(f=>ReferenceEquals(f.Contents,grid))==1&&ReferenceEquals(_target.Contents,grid)&&w.Fixtures.All.All(f=>!ReferenceEquals(f.Contents,bag))&&w.Squads.All.All(s=>!ReferenceEquals(s.Shop?.Stock,bag)&&!ReferenceEquals(s.Shop?.Stock,grid))&&Enumerable.Range(0,w.Characters.HighWater).Count(i=>ReferenceEquals(w.Characters.Cold(i)?.Inventory,bag))==1&&Enumerable.Range(0,w.Characters.HighWater).All(i=>!ReferenceEquals(w.Characters.Cold(i)?.Inventory,grid)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,grid)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,bag));
    bool Cut(World w,out int slot,out CharacterCold cold,out Inventory bag,out Inventory grid)
    {
        slot=-1;cold=null!;bag=null!;grid=null!;
        bool Reject(string why){if(_started&&Issues>0&&Deposited==0)Console.WriteLine($"CUT_REJECT tick={w.Tick} why={why} producer={_producer} porter={_porter} shop={_seller.Shop?.Building} grid={_target.Contents?.Items.Count} output={_source.Output?.Count}");return false;}
        if(!Enabled||Fault!=null||_candidate is null||!ReferenceEquals(w,_world)||Produced!=1||Deposited!=0||!PathsOk||!ReferenceEquals(w.Walkability,ground)||_producer==_porter||!RoleSafety.Owned(db,ext,type,record,owner)||!ext.GoalTypes.TryGetValue(walkType,out var claim)||claim.Owner!=owner||ext.TaskOwners.GetValueOrDefault(walkType)!=owner)return Reject("base");
        if(!ReferenceEquals(w.Machines.Find(_source.Site),_source)||!ReferenceEquals(w.Fixtures.Find(_target.Id),_target)||production.TownGoods(_source.Site) is not {} sg||sg.Owner!=_owner||sg.Building!=_sourceSite.Key||sg.RecordId!=_sourceSite.BuildingId||sg.Position!=sourceMarker||_target.Site!=_town||_target.Position!=_declared.Position||_target.Owner!=_owner||_target.Building!=_targetSite.Key||_target.Id!=_declared.Id||_target.RecordId!=_declared.RecordId||!_declared.SellsToShoppers||_target.Kind!=FixtureKind.Container||_target.Lock is {EffectivelyLocked:true}||!ReferenceEquals(w.Squads.Find(_seller.Id),_seller)||_seller.Faction!=_owner||_seller.Town!=_town||_seller.HomeBuilding?.Key!=_targetSite.Key||_seller.Shop is not {} shop||!ReferenceEquals(shop,_shop)||shop.Terms.Site!=_town||shop.Building!=_targetSite.Key||!shop.Containers.SequenceEqual(new[]{_target.Id})||shop.Stock.Items.Count!=0||shop.VendorAway||shop.Terms.Faction!=_owner||shop.Fills!=1||shop.NextRestockTick!=ExpectedRestock)return Reject("fixture-owner-shop");
        if(_source.Output is not {} output||output.Count!=(Picked==0?1:0)||!_source.Inputs.Select(x=>(x.Count,x.Level)).SequenceEqual(_inputs)||_source.Inputs.Any(x=>x.Strays.Count!=0)||_target.Contents is not {} storage||!ReferenceEquals(storage,_grid)||storage.Width!=_declared.StorageWidth||storage.Height!=_declared.StorageHeight||storage.Items.Count!=0)return Reject("stock-grid");
        if(items.Info(output.Recipe.Item) is not {Function:0,Charges:1} info||!storage.FindCell("main",info.Width,info.Height,out _,out _))return Reject("capacity-item");
        if(!w.Characters.TryResolveNext(_producer,out var p)||!w.Characters.TryResolveNext(_porter,out slot)||!w.Characters.IsAlive(_producer)||!w.Characters.IsAlive(_porter)||w.Characters.Cold(p) is not {IsPlayer:false} producer||producer.Faction!=_owner||w.Squads.Find(producer.SquadId)?.Members.Contains(_producer)!=true)return Reject("producer");
        if(w.Characters.Cold(slot) is not {IsPlayer:false,Ai:{} mind,Inventory:{} inv,InCombat:false,Fleeing:false,SlaveOwner:<0,SlaveState:0,IsImprisoned:false} porter||porter.Faction!=_owner||porter.SquadId==producer.SquadId||porter.NpcClass!=Meitou.Data.Gameplay.FundamentalType.Civilian||porter.Medical is {Dead:true} or {Incapacitated:true}||!porter.Carrying.IsNone||!porter.CarriedBy.IsNone||porter.Jobs.Count!=0||porter.OrderQueue.Count!=0||w.Squads.Find(porter.SquadId)?.Members.Contains(_porter)!=true||mind.Squad.Ai is not {Current:{}} board)return Reject("porter");
        if(!ReferenceEquals(inv,_bag)||!GridUnique(w,inv,storage)||w.Squads.All.Count(s=>s.Shop?.Containers.Contains(_target.Id)==true)!=1||data.Sites.Count(t=>t.Index==_town&&data.FactionOfSite(t.Index)==_owner&&t.Buildings.Count(b=>ReferenceEquals(b,_sourceSite))==1&&t.Buildings.Count(b=>ReferenceEquals(b,_targetSite))==1)!=1)return Reject("alias");
        if(Picked==0?(inv.Items.Count!=0||!inv.FindCell("main",info.Width,info.Height,out _,out _)):(inv.Items.Count!=1||Token is null||!ReferenceEquals(inv.Items[0],Token)||!Plain(Token,Sku)||State(Token)!=_variant))return Reject("bag-token");
        ref readonly var row=ref w.Characters.Next[slot];if(!Dry(row.Position))return Reject("surface");
        var role=AiSystem.RoleOf(w,mind.Squad,_porter,porter);
        if(!RoleSafety.Admitted(board.RelaxWithLeader.Of(w,role)??board.Roles[(int)role],mind.RaceGoals,type,record,w.Hour))return Reject("role");
        cold=porter;bag=inv;grid=storage;return true;
    }
    bool Held(World w,int slot)=>ModGoals.Holds(w,slot,type)&&w.Characters.Cold(slot)?.Ai?.Duty is {} duty&&duty.Task.Id==record;
    public void Schedule(World w)=>_offer=(_started||_candidate is {} c&&w.Tick-c.Tick<=300)&&Cut(w,out _,out _,out _,out _);
    public float Desire(in ModGoalAsk ask){Interlocked.Increment(ref Questions);bool pass=_offer&&ask.Id==_porter&&ask.Type==type&&ask.Targeting==TaskTargetType.Specific&&!ask.PlayerSide&&!ask.InCombat&&(ask.Self.Task==(byte)CharacterTask.Idle||ask.Running&&ask.Self.Task==(byte)CharacterTask.GoTo&&ask.RunningRow==walkType);if(pass)Interlocked.Increment(ref Positives);return pass?1:0;}
    public bool Start(World w,in ModGoalStart ask){if(_started||_candidate is null||w.Tick-_candidate.Tick>300||!Cut(w,out int slot,out var cold,out _,out _)||ask.Id!=_porter||ask.Slot!=slot||ask.Type!=type||!RoleSafety.Selected(cold.Ai?.Goal,type,record,ask.Targeting,w.Hour)||w.Characters.Next[slot].Position!=origin||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle)return false;_started=true;Starts++;Console.WriteLine($"NATIVE_START t={w.Tick} porter={ask.Id} stock={_source.Output!.Count}");return true;}
    bool Issue(World w,int slot,Vector3 target)
    {
        if(Issues>=2||!Cut(w,out int exact,out _,out _,out _)||exact!=slot||!Held(w,slot)||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle)return false;
        _legStart=_last=w.Characters.Next[slot].Position;_walkTarget=target;_pathSeen=false;_maxDistance=0;
        if(Issues==0&&(_legStart!=origin||target!=sourcePos)||Issues==1&&(Picked!=1||Vector3.Distance(_legStart,sourcePos)>2||target!=destPos||!ground.LineOfSight(_legStart,sourcePos)))return false;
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
        float step=Vector3.Distance(row.Position,_last);if(step>30*w.TickSeconds+.01f)throw new Exception("teleport-sized motion");if(step>.001f){if(Issues==1)Frames1++;else Frames2++;_maxDistance=Math.Max(_maxDistance,Vector3.Distance(row.Position,_legStart));}_last=row.Position;
        return _pathSeen&&cold.WalkEnd==WalkEnd.Finished&&row.Task==(byte)CharacterTask.Idle&&Vector3.Distance(row.Position,_walkTarget)<=2&&_maxDistance>=Vector3.Distance(_legStart,_walkTarget)-2&&(Issues==1?Frames1:Frames2)>=5&&(Issues==1?Contact(ai,w,in row,site)&&Vector3.Distance(WorkMarker(ai,w,site,row.Position),sourceMarker)<=.01f:Sales.StoreContact(w,in row,_target.Id));
    }
    // Explicit QA-owned serial counter->object transaction. Not the stock arbitrary CollectFrom role.
    bool Pickup(World w,int slot,Inventory bag,Inventory grid)
    {
        if(Picked!=0||Token is not null||!Held(w,slot)||!Cut(w,out int exact,out _,out var liveBag,out var liveGrid)||slot!=exact||!ReferenceEquals(bag,liveBag)||!ReferenceEquals(grid,liveGrid)||_source.Operators!=0||_source.Output is not {Count:1} output||!Contact(ai,w,in w.Characters.Next[slot],_sourceSite))return false;
        var unit=items.Create(Sku,1);if(unit is null||!Plain(unit,Sku)||bag.Items.Count!=0||bag.LimitOf(unit)<1||!bag.FindCell("main",unit.Width,unit.Height,out int x,out int y)||!grid.FindCell("main",unit.Width,unit.Height,out _,out _))return false;
        // Preallocate list before the cut: exact empty native bag cell, one unit, no merge, no user callback between native insert and counter debit.
        bag.Items.EnsureCapacity(1);var variant=State(unit);long before=w.Machines.Version;
        if(!bag.AddTo("main",unit)){if(bag.Items.Count!=0||output.Count!=1)throw new Exception("pickup refusal changed custody");return false;}
        if(bag.Items.Count!=1||!ReferenceEquals(bag.Items[0],unit)||State(unit)!=variant||unit.Section!="main"||unit.X!=x||unit.Y!=y)throw new Exception("native insertion postcondition mismatch; stop");
        output.Count--;if(_source.Status==1)_source.Status=2;w.Machines.Touch();
        if(output.Count!=0||w.Machines.Version!=before+1||grid.Items.Count!=0)throw new Exception("pickup counter postcondition mismatch; stop");
        Token=unit;_variant=variant;Picked++;Console.WriteLine($"QA_SERIAL_PICKUP t={w.Tick} porter={_porter} output=1->0 bag=0->1 source={_source.Site} owner={_owner} exactFactorySku={Sku} bagCell={unit.X},{unit.Y} variantFootprint={unit.Width}x{unit.Height} charges={unit.Charges}/{unit.MaxCharges}");return true;
    }
    bool Deposit(World w,int slot,Inventory bag,Inventory grid)
    {
        if(Picked!=1||Deposited!=0||Token is not {} item||!Held(w,slot)||!Cut(w,out int exact,out _,out var liveBag,out var liveGrid)||slot!=exact||!ReferenceEquals(bag,liveBag)||!ReferenceEquals(grid,liveGrid)||!Sales.StoreContact(w,in w.Characters.Next[slot],_target.Id)||bag.Items.Count!=1||!ReferenceEquals(bag.Items[0],item)||!Plain(item,Sku)||State(item)!=_variant||grid.Items.Count!=0||grid.LimitOf(item)<1||!grid.FindCell("main",item.Width,item.Height,out int x,out int y))return false;
        grid.Items.EnsureCapacity(1);long before=w.Machines.Version;var nativeToken=new InventoryItemToken(0,item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality){Tags=item.Tags};
        if(!InventoryCommands.Transfer(bag,nativeToken,grid,"main",x,y)){if(bag.Items.Count!=1||!ReferenceEquals(bag.Items[0],item)||grid.Items.Count!=0||State(item)!=_variant)throw new Exception("native refusal changed custody");return false;}
        if(bag.Items.Count!=0||grid.Items.Count!=1||!ReferenceEquals(grid.Items[0],item)||State(item)!=_variant||item.Section!="main"||item.X!=x||item.Y!=y||_source.Output!.Count!=0)throw new Exception("native deposit postcondition mismatch; stop");
        w.Machines.Touch();if(w.Machines.Version!=before+1)throw new Exception("native deposit version mismatch; stop");
        Deposited++;Console.WriteLine($"NATIVE_DEPOSIT t={w.Tick} porter={_porter} bag=1->0 counter=0->1 sameObject=True source={_source.Site} sourceOutput=0 counter={_target.Id} owner={_owner} sku={item.Record} gridCell={item.X},{item.Y} gridSize={grid.Width}x{grid.Height}");return true;
    }
    public void SlowWorld(World w)
    {
        if(_candidate is null){var rows=discovery.Scan(w);ObservedCandidates+=rows.Count;var shopRows=rows.Where(r=>r.Purpose=="ShopAssortment").Take(2).ToArray();if(Enabled&&shopRows is [var row])Bind(w,row);return;}
        if(!_started||Deposited!=0||Fault!=null)return;
        if(w.Tick-_candidate.Tick>ActBudget){Fault="bounded-actout-expired";return;}
        if(!ModGoals.Holds(w,_porter.Slot,type)){if(Issues>0)Fault="native-owned-goal-lost";return;}
        if(!Cut(w,out int slot,out var cold,out var bag,out var grid)){Fault="held native candidate lost; no retry";return;}
        if(Issues==0){if(!Issue(w,slot,sourcePos))throw new Exception("native source walk refused");return;}
        if(!ObserveArrival(w,slot,cold,Issues==1?_sourceSite:_targetSite))return;
        Console.WriteLine($"NATIVE_ARRIVAL t={w.Tick} leg={Issues} porter={_porter} position={w.Characters.Next[slot].Position} frames={Frames1}/{Frames2}");
        if(Issues==1){if(!Pickup(w,slot,bag,grid)||!Issue(w,slot,destPos))throw new Exception("pickup or second walk refused; no retry");}
        else if(!Deposit(w,slot,bag,grid))throw new Exception("deposit refused; no retry");
    }
    public void End(World w,int slot,CharacterId id,TaskType t,ModGoalEnd why){if(id!=_porter||t!=type)throw new Exception("foreign end");if(Deposited!=1)Fault="ended-before-deposit";Ends++;Console.WriteLine($"NATIVE_END t={w.Tick} porter={id} reason={why}");}
}
