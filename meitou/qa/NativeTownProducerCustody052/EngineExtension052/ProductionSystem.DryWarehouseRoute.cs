#if MEITOU_DRY_QA
using System.Numerics;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Navigation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;

namespace Meitou.Simulation;

// Separate post-output phase: actual native goal hold and prospective routes only.
// This file must never call TakePrepared/PutPrepared, movement, or a stock counter write.
internal sealed partial class DryQaCarryHost
{
#if MEITOU_DRY_WAREHOUSE_ROUTE_QA
    internal const bool WarehouseRouteCompiled=true;
#else
    internal const bool WarehouseRouteCompiled=false;
#endif
    internal const TaskType WarehouseProductGoal=(TaskType)37211;
    internal const TaskType WarehouseProductWait=(TaskType)37212;
    private readonly bool _warehouseRouteStage;
    private bool _warehouseRouteRunning,_warehouseRouteDone,_warehouseGoalStarted;
    private long _routeOutputTick=-1,_routeRequestTick=-1,_routeLastHold=-1;
    private int _routeHeldFrames;
    private string? _warehouseRouteRefusal,_routeLastWait;
    private ProductionSystem.WarehouseReceiptLedger? _productLedger;
    private Machine? _routeSource,_routeStore;
    private Inventory? _routeBag,_routeGrid;
    private CharacterId _routeMiner=CharacterId.None,_routePorter=CharacterId.None;
    private string? _routeRecord;
    private readonly PathService?[] _routeServices=new PathService?[4];
    private readonly long[] _routeIds=new long[4];
    private readonly PathResult?[] _routeAnswers=new PathResult?[4];
    private IWalkability? _routeWalk;
    private NavmeshWalkability? _routeNav;
    private NavWorld? _routeMesh;
    private int _routeDoors;
    private Vector3 _routeOrigin,_routeSourcePoint,_routeDepotPoint;
    private sealed record ProductOffer(CharacterId Porter,long Tick);
    private ProductOffer? _productOffer;
    internal bool WarehouseRoutePending=>_warehouseRouteRunning&&!_warehouseRouteDone;
    internal static bool WarehouseOutputEligible(bool opted,bool compiled,bool warehouse,bool rawTerminal,ProductionSystem.DryTwoLotLedger.Stage stage,int delivered)=>
        opted&&compiled&&warehouse&&rawTerminal&&stage==ProductionSystem.DryTwoLotLedger.Stage.ObservedOutput&&delivered==2;
    private void RegisterWarehouseRoute(ChooserRegistry chooser){if(_warehouseRouteStage&&WarehouseRouteCompiled&&_warehouseStage&&Two)chooser.Goal(WarehouseProductGoal,this);}
    private bool WarehouseRouteClaims(SimulationExtensions extensions)=>!_warehouseRouteStage||WarehouseRouteCompiled&&_warehouseStage&&Two&&
        extensions.GoalTypes.TryGetValue(WarehouseProductGoal,out var goal)&&goal.Owner==GoalOwner&&extensions.TaskOwners.GetValueOrDefault(WarehouseProductWait)==GoalOwner&&WarehouseCustodyClaims(extensions);
    private void RouteNote(string label,object value){if(_log is null)return;try{_log("WAREHOUSE_ROUTE052 "+label+" "+JsonSerializer.Serialize(value));}catch(Exception ex) when(ex is not OutOfMemoryException){}}
    private sealed record ProductCut(PopulationData Pop,int Owner,TownBuilding SourceSite,TownBuilding StoreSite,Machine Source,Machine Store,CharacterId Miner,CharacterId Porter,int Slot,CharacterCold Cold,Inventory Bag,Inventory Grid,string Record);
    private bool LiveProductCut(World w,int expectedStock,out ProductCut cut,bool held=false)
    {
        cut=null!;
        if(!ReferenceEquals(w,_world)||!_warehouseStage||!_warehousePassed||w.Start.FromSave||!string.IsNullOrEmpty(w.Start.SaveFolder)||w.Settings.Server is not null||w.Players.Seats.Count!=1||
           w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ProductionSystem>() is not {} production||
           !ProductionSystem.DryCarryPlanner.Scope(w,out var cohort,out _,out var sourceSite,out _,out var source)||cohort.Who!=_warehouseMiner||
           p.Sites.Where(t=>t.InstanceId==ProductionSystem.DryQaTown&&t.Town.Id==ProductionSystem.DryQaTownRecord).Take(2).ToArray() is not [var town]||
           p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=ProductionSystem.DryQaOwner||owner==w.Player.Faction||
           town.Buildings.Where(x=>x.Key==ProductionSystem.DryQaDepot&&x.BuildingId=="2940-gamedata.base").Take(2).ToArray() is not [var storeSite]||
           storeSite.CanHouse||storeSite.IsShop||storeSite.HasInterior||w.Fixtures.IsDestroyed(storeSite)||p.LevelOwnerOf(storeSite,owner)!=owner||
           p.LevelOwnerOf(sourceSite,owner)!=owner||production.OwnTownMachineOf(w,sourceSite.Key,owner)!=source.Site||
           ProductionSystem.TownWorkOf(w,storeSite) is not {Storage:{Width:6,Height:3,Items.Count:0} grid,Output:null,Inputs:[],Operators:0} store||
           !ReferenceEquals(store,_warehouseMachine)||!ReferenceEquals(w.Machines.Find(store.Site),store)||
           w.Machines.All.Count(x=>x.Site==store.Site||x.Data.Id==storeSite.BuildingId&&Vector3.Distance(x.Position,storeSite.Position)<=4)!=1||
           w.Fixtures.All.Any(x=>x.Id==storeSite.Key||x.Building==storeSite.Key||x.RecordId==storeSite.BuildingId&&Vector3.Distance(x.Position,storeSite.Position)<=4)||
           production.OwnTownMachineOf(w,storeSite.Key,owner)!=store.Site||production.OwnTownMachineOf(w,storeSite.Key,owner+1)!=null||MachineSave.StorageItems(grid).Any()||
           source.Output is not {} output||output.Count!=expectedStock||source.Site==store.Site||!store.Data.Accepts(output.Recipe.Item,FcsRecordType.Item)||
           _warehousePorter==_warehouseMiner||_warehousePorter.IsNone||!w.Characters.TryResolveNext(_warehousePorter,out int slot)||!w.Characters.IsAlive(_warehousePorter)||
           w.Characters.Cold(slot) is not {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag} c||
           c.Faction!=owner||c.NpcClass.ToString()!="Civilian"||c.Guarding||c.Operating||c.OrderQueue.Count!=0||c.HaulSite is not null||c.HaulFetch is not null||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
           !WarehouseRole(w,_warehousePorter,c,true)||bag.Backpack is not null||grid.Backpack is not null||ReferenceEquals(bag,grid)||bag.All().Any(i=>i.Record==ProductionSystem.DryQaRaw)||!ExpectedProductBag(bag,output.Recipe.Item,held)||
           !LoadedPoint(w,sourceSite.Position)||!LoadedPoint(w,storeSite.Position))return false;
        cut=new(p,owner,sourceSite,storeSite,source,store,cohort.Who,_warehousePorter,slot,c,bag,grid,output.Recipe.Item);return true;
    }
    private static bool FiniteRoute(Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
    private static bool LoadedPoint(World w,Vector3 p)
    {
        if(!FiniteRoute(p))return false;var z=WorldLayout.ZoneOf(p.X,p.Z);return z.ToString()=="44.11"&&w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(p.X,p.Z);
    }
    private static bool RouteSurface(World w,Vector3 p)=>LoadedPoint(w,p)&&w.Walkability.InteriorNear(p,4)==null&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&w.Walkability.TryStand(p.X,p.Z,p.Y,out var y)&&MathF.Abs(y-p.Y)<=1;
    private void ObserveWarehouseOutputCut(World w,CharacterId miner,int stock)
    {
        if(!_warehouseRouteStage||!WarehouseRouteCompiled||_warehouseRouteRefusal is not null)return;
        // Observe the actual porter bag/grid and produced count every adjacent operated frame.
        if(!LiveProductCut(w,stock,out var q)||q.Miner!=miner){_warehouseRouteRefusal="actual-product-scope-or-porter-unavailable-at-operation";return;}
        _productLedger??=new(w,ProductionSystem.DryQaTown,q.Owner,q.Source.Site,q.Store.Site,q.Record);
        var observed=ProductionSystem.WarehouseReceiptLedger.Observe(w.Tick,w.Machines.Version,stock,q.Bag,q.Grid);
        if(!_productLedger.Produced(w,ProductionSystem.DryQaTown,q.Owner,q.Source.Site,q.Store.Site,q.Record,q.Porter,observed,true,
            stock==1&&_two is {Current:ProductionSystem.DryTwoLotLedger.Stage.ObservedOutput,Delivered:2}))_warehouseRouteRefusal="adjacent-physical-product-ledger-refused";
    }
    private void BeginWarehouseRoute(World w,CharacterId miner)
    {
        if(!_warehouseRouteStage)return;
        if(!WarehouseOutputEligible(_warehouseRouteStage,WarehouseRouteCompiled,_warehouseStage,_twoTerminal,_two?.Current??ProductionSystem.DryTwoLotLedger.Stage.Refused,_two?.Delivered??0)||
           _warehouseRouteRefusal is not null||_productLedger?.Current!=ProductionSystem.WarehouseReceiptLedger.Stage.Produced||!LiveProductCut(w,1,out var q)||q.Miner!=miner)
        {FinishWarehouseRoute(w,_warehouseRouteRefusal??"actual-produced-output-scope-refused",false);return;}
        _routeOutputTick=w.Tick;_routeMiner=q.Miner;_routePorter=q.Porter;_routeSource=q.Source;_routeStore=q.Store;_routeBag=q.Bag;_routeGrid=q.Grid;_routeRecord=q.Record;
        _warehouseRouteRunning=true;
        RouteNote("BEGIN",new{w.Tick,miner=miner.ToString(),porter=q.Porter.ToString(),source=q.Source.Site,warehouse=q.Store.Site,product=q.Record,sourceCount=1,bag=0,grid=0,rawOutputReceipt=true,routeOnly=true});
    }
    private bool SameProductCut(World w,out ProductCut q)=>LiveProductCut(w,1,out q)&&q.Miner==_routeMiner&&q.Porter==_routePorter&&ReferenceEquals(q.Source,_routeSource)&&ReferenceEquals(q.Store,_routeStore)&&ReferenceEquals(q.Bag,_routeBag)&&ReferenceEquals(q.Grid,_routeGrid)&&q.Record==_routeRecord;
    private static bool LawfulIdle(World w,ProductCut q)
    {
        var row=w.Characters.Next[q.Slot];return row.Task==(byte)CharacterTask.Idle&&row.Velocity.LengthSquared()<=1&&RouteSurface(w,row.Position)&&
            !Carrying.CarrySystem.Asleep(w.Characters,q.Slot)&&TaskStart.Eligible(w,q.Cold,WarehouseProductWait);
    }
    private static bool MarkerFloor(World w,ProductCut cut,TownBuilding site,Vector3 origin,out Vector3 goal)
    {
        goal=default;if(w.SystemOf<AiSystem>() is not {} ai||ProductionSystem.DryCarryPlanner.NativeNav(w.Walkability) is not {} nav)return false;
        var marker=ai.WorkMarker(w,site,origin);
        if(!FiniteRoute(marker)||nav.FloorNear(marker.X,marker.Z,marker.Y,8) is not {} floor||!RouteSurface(w,floor)||Vector3.Distance(marker,floor)>8)return false;
        var sample=w.Characters.Next[cut.Slot];sample.Position=floor;sample.Velocity=Vector3.Zero;sample.Task=(byte)CharacterTask.Idle;
        if(!ai.AtWorkplace(w,in sample,site))return false;goal=floor;return true;
    }
    internal static bool ExactWarehouseRoute(PathResult path,Vector3 from,Vector3 to,Func<Vector3,bool> safe)
    {
        // Distinct new prospective route: refinery to warehouse is shorter than old quarry leg.
        // Min length derives from actual straight distance minus endpoint residual allowance, not a blind lower bound.
        if(!FiniteRoute(from)||!FiniteRoute(to)||Vector3.Distance(from,to) is <8 or >280)return false;
        var a=ProductionSystem.DryCarryPlanner.AuditRoute(path,from,to,safe);
        return a.RemainingLengthCouldQualify&&a.Length is >=4 and <=600&&safe(from)&&safe(to);
    }
    private bool Capacity(ProductCut q)
    {
        var item=q.Pop.Items.Create(q.Record,1); // detached native factory canary, never inserted into any inventory.
        return item is {Type:FcsRecordType.Item,Quantity:1,Unique:false,Death:false,IsLocked:false,Lock:null,IsFood:false,ItemFunction:0,Contents:null,Buyback:null,Rotated:false}&&
            item.Mark==StolenMark.None&&item.Width>0&&item.Height>0&&item.Charges==item.MaxCharges&&item.MaxCharges is 0 or 1&&float.IsFinite(item.Quality)&&
            q.Bag.FindCell("main",item.Width,item.Height,out _,out _)&&q.Grid.FindCell("main",item.Width,item.Height,out _,out _);
    }
    private static object RoutePoint(Vector3 p)=>new{p.X,p.Y,p.Z};
    private bool RouteFresh(World w,ProductCut q)=>w.Tick>=_routeRequestTick&&w.Tick-_routeRequestTick<=300&&
        ProductionSystem.DryCarryPlanner.NativeNavIsFresh(w.Walkability,_routeWalk,_routeNav,_routeMesh,_routeDoors)&&Vector3.Distance(w.Characters.Next[q.Slot].Position,_routeOrigin)<=1&&
        RouteSurface(w,_routeOrigin)&&RouteSurface(w,_routeSourcePoint)&&RouteSurface(w,_routeDepotPoint)&&
        MarkerFloor(w,q,q.SourceSite,_routeOrigin,out var freshSource)&&Vector3.Distance(freshSource,_routeSourcePoint)<=.1f&&
        MarkerFloor(w,q,q.StoreSite,_routeSourcePoint,out var freshStore)&&Vector3.Distance(freshStore,_routeDepotPoint)<=.1f;
    private (Vector3 From,Vector3 To) RouteEnds(int n)=>n switch{0=>(_routeOrigin,_routeSourcePoint),1=>(_routeSourcePoint,_routeOrigin),2=>(_routeSourcePoint,_routeDepotPoint),_=>(_routeDepotPoint,_routeSourcePoint)};
    private bool AllRoutes(World w)
    {
        for(int n=0;n<4;n++){var (from,to)=RouteEnds(n);if(_routeAnswers[n] is not {} path||!ExactWarehouseRoute(path,from,to,p=>RouteSurface(w,p)))return false;}return true;
    }
    internal bool RunWarehouseRoute(World w)
    {
        if(!WarehouseRoutePending)return false;
        if(_productCarryRunning)return RunProductCustody(w);
        if(w.Characters.Phase!=TablePhase.Commit||!ReferenceEquals(w,_world)||!OwnedClaim(w)||!SameProductCut(w,out var q))return FinishWarehouseRoute(w,"post-output-native-custody-scope-changed",false);
        if(w.Tick<=_routeOutputTick||w.Tick-_routeOutputTick>300)return FinishWarehouseRoute(w,"post-output-contact-time-bound",false);
        if(_routeRequestTick<0)
        {
            if(!LawfulIdle(w,q)||q.Source.Operators!=0)
            {string why="await-lawful-natural-idle-and-unoperated-output";if(_routeLastWait!=why){_routeLastWait=why;RouteNote("WAIT",new{w.Tick,actor=q.Porter.ToString(),task=((CharacterTask)w.Characters.Next[q.Slot].Task).ToString(),operators=q.Source.Operators});}return true;}
            if(!Capacity(q))return FinishWarehouseRoute(w,"native-product-capacity-refused",false);
            _routeOrigin=w.Characters.Next[q.Slot].Position;
            if(!MarkerFloor(w,q,q.SourceSite,_routeOrigin,out _routeSourcePoint)||!MarkerFloor(w,q,q.StoreSite,_routeSourcePoint,out _routeDepotPoint)||
               Vector3.Distance(_routeOrigin,_routeSourcePoint) is <8 or >280||Vector3.Distance(_routeSourcePoint,_routeDepotPoint) is <8 or >280||
               w.SystemOf<LockSystem>() is not {} locks||!locks.CanLeave(w,q.Slot,new(_routeSourcePoint.X,_routeSourcePoint.Z))||!locks.CanLeave(w,q.Slot,new(_routeDepotPoint.X,_routeDepotPoint.Z))||
               ProductionSystem.DryCarryPlanner.NativeNav(w.Walkability) is not {} nav)return FinishWarehouseRoute(w,"native-stationary-source-or-warehouse-marker-refused",false);
            _routeWalk=w.Walkability;_routeNav=nav;_routeMesh=nav.World;_routeDoors=nav.Doors.Version;_routeRequestTick=w.Tick;
            for(int n=0;n<4;n++){var (from,to)=RouteEnds(n);var service=_routeServices[n]=new(w.Walkability,synchronous:false);_routeIds[n]=service.Submit(q.Porter,PathService.NpcOwner,from,to,CombatSteering.Radius(q.Cold),WaterCost.Of(q.Cold),q.Cold.RoadPreference);}
            RouteNote("REQUEST",new{w.Tick,porter=q.Porter.ToString(),origin=RoutePoint(_routeOrigin),source=RoutePoint(_routeSourcePoint),warehouse=RoutePoint(_routeDepotPoint),paths=4,capacity=true,prospectiveOnly=true});return true;
        }
        if(!RouteFresh(w,q)||!LawfulIdle(w,q)||q.Source.Operators!=0||!Capacity(q))return FinishWarehouseRoute(w,"route-cut-stale-or-natural-idle-lost",false);
        if(Volatile.Read(ref _productOffer) is null&&!_warehouseGoalStarted)
        {
            for(int n=0;n<4;n++){var responses=_routeServices[n]!.Drain();if(responses.Count==0)continue;if(_routeAnswers[n] is not null||responses is not [var answer]||answer.Id!=_routeIds[n]||answer.Character!=q.Porter)return FinishWarehouseRoute(w,"unexpected-native-path-answer",false);_routeAnswers[n]=answer.Path;}
            if(_routeAnswers.Any(p=>p is null))return true;
            var audits=Enumerable.Range(0,4).Select(n=>{var (from,to)=RouteEnds(n);return ProductionSystem.DryCarryPlanner.AuditRoute(_routeAnswers[n]!,from,to,p=>RouteSurface(w,p));}).ToArray();
            if(!AllRoutes(w)){RouteNote("PATH_REFUSED",new{w.Tick,porter=q.Porter.ToString(),audits});return FinishWarehouseRoute(w,"complete-native-prospective-path-refused",false);}
            RouteNote("PATH_CERTIFIED",new{w.Tick,porter=q.Porter.ToString(),audits,paths=4,sourceCount=1,bag=0,grid=0,actualMovement=false});
            Volatile.Write(ref _productOffer,new(q.Porter,w.Tick));return true;
        }
        if(!_warehouseGoalStarted){Volatile.Write(ref _productOffer,new(q.Porter,w.Tick));return true;}
        if(!ModGoals.Holds(w,q.Slot,WarehouseProductGoal)||q.Cold.Running is not {Row:WarehouseProductWait,Source:TaskSource.Goal})return FinishWarehouseRoute(w,"native-product-goal-hold-lost",false);
        if(_routeLastHold>=0&&w.Tick!=_routeLastHold+1)return FinishWarehouseRoute(w,"nonadjacent-native-hold",false);
        _routeLastHold=w.Tick;_routeHeldFrames++;Volatile.Write(ref _productOffer,new(q.Porter,w.Tick));
        if(_routeHeldFrames>=2){RouteNote("HELD",new{w.Tick,porter=q.Porter.ToString(),goal=(int)WarehouseProductGoal,wait=(int)WarehouseProductWait,frames=_routeHeldFrames,sourceCount=1,bag=0,grid=0,actualMovement=false});if(_warehouseCustodyStage)return BeginProductCustody(w,q);return FinishWarehouseRoute(w,"native-product-goal-held-and-four-prospective-paths-only",true);}
        return true;
    }
    private float WarehouseRouteDesire(in ModGoalAsk ask)
    {
        var offer=Volatile.Read(ref _productOffer);return WarehouseRoutePending&&offer is not null&&ask.Id==offer.Porter&&ask.Role==AiRole.Leader&&!ask.PlayerSide&&!ask.IsAnimal&&!ask.InCombat&&ask.Carrying.IsNone&&ask.Tick>=offer.Tick&&ask.Tick-offer.Tick<=1?1f:0f;
    }
    private bool WarehouseRouteStart(World w,in ModGoalStart ask)
    {
        if(!WarehouseRoutePending||_warehouseGoalStarted||!OwnedClaim(w)||Volatile.Read(ref _productOffer) is not {} offered||ask.Id!=offered.Porter||
           !SameProductCut(w,out var q)||q.Slot!=ask.Slot||!LawfulIdle(w,q)||q.Source.Operators!=0||!Capacity(q)||!RouteFresh(w,q)||!AllRoutes(w))return false;
        if(!StartProductWait(w,ask.Slot))return false;
        _warehouseGoalStarted=true;RouteNote("START",new{w.Tick,porter=q.Porter.ToString(),goal=(int)WarehouseProductGoal,wait=(int)WarehouseProductWait,nativeAccepted=true,actualMovement=false});return true;
    }
    internal static bool StartProductWait(World w,int slot)=>TaskStart.Start(w,slot,new TaskRequest(CharacterTask.Idle,WarehouseProductWait,TaskSource.Goal))==StartResult.Started;
    private void WarehouseRouteEnd(World w,int slot,CharacterId who,ModGoalEnd why)
    {
        if(WarehouseRoutePending&&_warehouseGoalStarted&&who==_routePorter&&ReferenceEquals(w,_world)){if(_productCarryRunning)FinishProductCustody(w,"native-product-goal-ended:"+why,false);else FinishWarehouseRoute(w,"native-product-goal-ended:"+why,false);}
    }
    private bool FinishWarehouseRoute(World w,string outcome,bool pass)
    {
        if(_warehouseRouteDone)return true;
        _warehouseRouteDone=true;_warehouseRouteRunning=false;Interlocked.Exchange(ref _productOffer,null);
        if(_warehouseGoalStarted&&w.Characters.TryResolveNext(_routePorter,out int slot)&&ModGoals.Holds(w,slot,WarehouseProductGoal))ModGoals.Done(w,slot,WarehouseProductGoal);
        RouteNote("END",new{w.Tick,pass,outcome,outputTick=_routeOutputTick,miner=_routeMiner.ToString(),porter=_routePorter.ToString(),heldFrames=_routeHeldFrames,sourceCount=_routeSource?.Output?.Count,gridUnits=_routeGrid?.Items.Count,bagUnits=_routeBag?.All().Count(i=>i.Record==_routeRecord),transfers=0,actualMovement=false,npcOrders=0,save=false});return true;
    }
    private void DisposeWarehouseRoute(){foreach(var s in _routeServices)s?.Dispose();Interlocked.Exchange(ref _productOffer,null);}
}
#endif
