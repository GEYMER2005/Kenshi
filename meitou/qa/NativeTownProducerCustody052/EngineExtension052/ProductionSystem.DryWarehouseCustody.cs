#if MEITOU_DRY_QA
using System.Numerics;
using System.Text.Json;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;

namespace Meitou.Simulation;

internal sealed partial class DryQaCarryHost
{
#if MEITOU_DRY_WAREHOUSE_CUSTODY_QA
    internal const bool WarehouseCustodyCompiled=true;
#else
    internal const bool WarehouseCustodyCompiled=false;
#endif
    internal const TaskType WarehouseProductWalk=(TaskType)37213;
    private readonly bool _warehouseCustodyStage;
    private bool _productCarryRunning;
    private enum ProductStage { AwaitSourceWalk, SourceWalk, AwaitStoreWalk, StoreWalk, Delivered, Refused }
    private ProductStage _productStage;
    private ProductionSystem.PreparedWarehouseLot? _preparedProduct;
    private ItemInstance? _productUnit;
    private long _productPickupTick=-1,_productWalkTick=-1,_productLastTick=-1;
    private int _productMovingFrames,_productTransfers;
    private Vector3 _productWalkOrigin,_productLastPosition;
    private bool WarehouseCustodyClaims(SimulationExtensions extensions)=>!_warehouseCustodyStage||WarehouseCustodyCompiled&&extensions.TaskOwners.GetValueOrDefault(WarehouseProductWalk)==GoalOwner;
    private bool ExpectedProductBag(Inventory bag,string sku,bool held)
    {
        var units=bag.All().Where(i=>i.Record==sku).ToArray();
        return held?units is [var token]&&ReferenceEquals(token,_productUnit)&&token.Quantity==1&&token.Section=="main"&&bag.Items.Count(i=>ReferenceEquals(i,token))==1:units.Length==0;
    }
    private void ProductNote(string label,object value){try{_log?.Invoke("WAREHOUSE_CUSTODY052 "+label+" "+JsonSerializer.Serialize(value));}catch(Exception ex) when(ex is not OutOfMemoryException){}}
    private bool BeginProductCustody(World w,ProductCut q)
    {
        if(!WarehouseCustodyCompiled||!_warehouseCustodyStage||_productCarryRunning||_productLedger?.Current!=ProductionSystem.WarehouseReceiptLedger.Stage.Produced||
           !OwnedClaim(w)||!SameProductCut(w,out var fresh)||fresh.Porter!=q.Porter||!ModGoals.Holds(w,q.Slot,WarehouseProductGoal)||_routeHeldFrames<2)
            return FinishWarehouseRoute(w,"physical-custody-compiled-or-held-proof-refused",false);
        // Independent prospective phase really ends while stock and actor position are still unchanged.
        RouteNote("END",new{w.Tick,pass=true,outcome="native-product-goal-held-and-four-prospective-paths-only",outputTick=_routeOutputTick,miner=_routeMiner.ToString(),porter=_routePorter.ToString(),heldFrames=_routeHeldFrames,sourceCount=1,gridUnits=0,bagUnits=0,transfers=0,actualMovement=false,npcOrders=0,save=false});
        _preparedProduct=new(q.Source,q.Bag,q.Grid,q.Record);_productStage=ProductStage.AwaitSourceWalk;_productCarryRunning=true;
        ProductNote("BEGIN",new{w.Tick,miner=q.Miner.ToString(),porter=q.Porter.ToString(),source=q.Source.Site,warehouse=q.Store.Site,product=q.Record,sourceCount=1,bag=0,grid=0,routeHeld=true});return true;
    }
    private bool CurrentProductCut(World w,bool held,out ProductCut q)=>LiveProductCut(w,held?0:1,out q,held)&&q.Miner==_routeMiner&&q.Porter==_routePorter&&ReferenceEquals(q.Source,_routeSource)&&ReferenceEquals(q.Store,_routeStore)&&ReferenceEquals(q.Bag,_routeBag)&&ReferenceEquals(q.Grid,_routeGrid)&&q.Record==_routeRecord;
    private bool ProductStamp(World w,ProductCut q)=>ProductionSystem.DryCarryPlanner.NativeNavIsFresh(w.Walkability,_routeWalk,_routeNav,_routeMesh,_routeDoors)&&
        RouteSurface(w,w.Characters.Next[q.Slot].Position)&&RouteSurface(w,_routeSourcePoint)&&RouteSurface(w,_routeDepotPoint)&&
        MarkerFloor(w,q,q.SourceSite,_routeOrigin,out var freshSource)&&Vector3.Distance(freshSource,_routeSourcePoint)<=.1f&&
        MarkerFloor(w,q,q.StoreSite,_routeSourcePoint,out var freshStore)&&Vector3.Distance(freshStore,_routeDepotPoint)<=.1f;
    internal static bool ProductWalkSample(long tick,long lastTick,Vector3 position,Vector3 lastPosition)=>tick==lastTick+1&&FiniteRoute(position)&&FiniteRoute(lastPosition)&&Vector3.Distance(position,lastPosition)<=12;
    internal static bool ProductArrival(int frames,Vector3 actual,Vector3 from,Vector3 target,bool stopped,bool contact)=>
        frames>=2&&stopped&&contact&&FiniteRoute(actual)&&FiniteRoute(from)&&FiniteRoute(target)&&Vector3.Distance(actual,target)<=4&&Vector3.Distance(actual,from)>=MathF.Max(4,Vector3.Distance(from,target)-4);
    internal static StartResult StartProductWalk(World w,int slot,Vector3 goal)=>WarehouseCustodyCompiled&&ModGoals.Holds(w,slot,WarehouseProductGoal)?TaskStart.Walk(w,slot,goal,0,WarehouseProductWalk,TaskSource.Goal):StartResult.NotEligible;
    private bool ProductContact(World w,ProductCut q,TownBuilding site,Vector3 target)
    {
        var row=w.Characters.Next[q.Slot];return row.Task==(byte)CharacterTask.Idle&&row.Velocity.LengthSquared()<=1&&Vector3.Distance(row.Position,target)<=4&&RouteSurface(w,row.Position)&&ProductionSystem.DryCarryPlanner.ExactQuarryContact(w,q.Slot,site);
    }
    private bool IssueProductWalk(World w,ProductCut q,bool held)
    {
        var row=w.Characters.Next[q.Slot];var target=held?_routeDepotPoint:_routeSourcePoint;var initial=held?_routeSourcePoint:_routeOrigin;
        if(!LawfulIdle(w,q)||Vector3.Distance(row.Position,initial)>(held?4:1)||!CapacityForLeg(q,held)||w.SystemOf<LockSystem>() is not {} locks||!locks.CanLeave(w,q.Slot,new(target.X,target.Z))||!TaskStart.Eligible(w,q.Cold,WarehouseProductWalk))return FinishProductCustody(w,"prewalk-contact-capacity-or-permission-refused",false);
        if(StartProductWalk(w,q.Slot,target)!=StartResult.Started)return FinishProductCustody(w,"native-owned-walk-refused",false);
        _productWalkOrigin=_productLastPosition=row.Position;_productWalkTick=_productLastTick=w.Tick;_productMovingFrames=0;
        _productStage=held?ProductStage.StoreWalk:ProductStage.SourceWalk;
        ProductNote("WALK_ISSUED",new{w.Tick,porter=q.Porter.ToString(),leg=held?2:1,goal=(int)WarehouseProductGoal,row=(int)WarehouseProductWalk,from=RoutePoint(row.Position),to=RoutePoint(target),nativeAccepted=true});return true;
    }
    private bool CapacityForLeg(ProductCut q,bool held)=>!held?Capacity(q):_productUnit is {} token&&ExpectedProductBag(q.Bag,q.Record,true)&&q.Grid.FindCell("main",token.Width,token.Height,out _,out _);
    private static ProductionSystem.WarehouseCut NativeWarehouseCut(World w,ProductCut q)=>new(w.Tick,w.Machines.Version,q.Source.Output!.Count,q.Bag.All().Where(i=>i.Record==q.Record).Sum(i=>i.Quantity),q.Grid.All().Where(i=>i.Record==q.Record).Sum(i=>i.Quantity));
    private static ProductionSystem.WarehouseReceiptLedger.Cut ProductObserved(World w,ProductCut q)=>ProductionSystem.WarehouseReceiptLedger.Observe(w.Tick,w.Machines.Version,q.Source.Output!.Count,q.Bag,q.Grid);
    private bool RunProductCustody(World w)
    {
        try{return RunProductCustodySerial(w);}
        catch(Exception ex) when(ex is not OutOfMemoryException){return FinishProductCustody(w,"serial-product-exception:"+ex.GetType().Name,false);}
    }
    private bool RunProductCustodySerial(World w)
    {
        bool held=_productStage is ProductStage.AwaitStoreWalk or ProductStage.StoreWalk;
        if(!WarehouseCustodyCompiled||!ReferenceEquals(w,_world)||w.Characters.Phase!=TablePhase.Commit||!OwnedClaim(w)||!CurrentProductCut(w,held,out var q)||!ModGoals.Holds(w,q.Slot,WarehouseProductGoal)||q.Source.Operators!=0||!ProductStamp(w,q)||
           w.Tick<=_routeOutputTick||(!held&&w.Tick-_routeOutputTick>300)||(held&&(w.Tick<=_productPickupTick||w.Tick-_productPickupTick>900)))return FinishProductCustody(w,"live-scope-goal-navigation-or-time-changed",false);
        Volatile.Write(ref _productOffer,new(q.Porter,w.Tick));
        if(_productStage is ProductStage.AwaitSourceWalk or ProductStage.AwaitStoreWalk)return IssueProductWalk(w,q,held);
        if(_productStage is not(ProductStage.SourceWalk or ProductStage.StoreWalk))return FinishProductCustody(w,"unexpected-product-stage",false);
        var row=w.Characters.Next[q.Slot];var position=row.Position;var target=held?_routeDepotPoint:_routeSourcePoint;var site=held?q.StoreSite:q.SourceSite;
        if(!ProductWalkSample(w.Tick,_productLastTick,position,_productLastPosition)||w.Tick<=_productWalkTick||w.Tick-_productWalkTick>900)return FinishProductCustody(w,"discontinuous-native-product-walk",false);
        float advanced=Vector3.Distance(position,_productLastPosition);_productLastPosition=position;_productLastTick=w.Tick;
        if(TaskStart.OnAiWalk(w.Characters,q.Slot)&&q.Cold.Running is {Row:WarehouseProductWalk,Source:TaskSource.Goal}){if(advanced>.1f)_productMovingFrames++;return true;}
        if(!ProductArrival(_productMovingFrames,position,_productWalkOrigin,target,row.Task==(byte)CharacterTask.Idle&&row.Velocity.LengthSquared()<=1,ProductContact(w,q,site,target)))return FinishProductCustody(w,"native-walk-ended-without-exact-contact",false);
        ProductNote("ARRIVED",new{w.Tick,porter=q.Porter.ToString(),leg=held?2:1,frames=_productMovingFrames,position=RoutePoint(position),distance=Vector3.Distance(position,_productWalkOrigin),actualContact=true,heldGoal=true});
        if(_preparedProduct is null||_productLedger is null)return FinishProductCustody(w,"missing-prepared-native-ledger",false);
        var before=NativeWarehouseCut(w,q);var beforeObserved=ProductObserved(w,q);
        if(!held)
        {
            var canonical=q.Pop.Items.Create(q.Record,1);if(canonical is null)return FinishProductCustody(w,"native-product-factory-refused",false);
            var variant=ProductionSystem.WarehouseReceiptLedger.Of(canonical);
            var moved=_preparedProduct.TakePrepared(w.Machines,w.Tick,before,canonical);
            if(!moved.Committed||!ReferenceEquals(moved.Item,canonical))return FinishProductCustody(w,"native-product-pickup-refused",false);
            _productUnit=canonical;_productTransfers=1;_productPickupTick=w.Tick;
            if(moved.After!=NativeWarehouseCut(w,q)||!_productLedger.Pickup(w,ProductionSystem.DryQaTown,q.Owner,q.Source.Site,q.Store.Site,q.Record,q.Porter,beforeObserved,ProductObserved(w,q),canonical,variant,true,true))return FinishProductCustody(w,"invalid-native-product-pickup-receipt",false);
            ProductNote("PICKUP",new{w.Tick,porter=q.Porter.ToString(),token="product-1",product=q.Record,before=moved.Before,after=moved.After,sameObject=true});_productStage=ProductStage.AwaitStoreWalk;return true;
        }
        if(_productUnit is not {} token)return FinishProductCustody(w,"missing-held-product-token",false);
        var put=_preparedProduct.PutPrepared(w.Machines,w.Tick,before,token);
        if(!put.Committed||!ReferenceEquals(put.Item,token))return FinishProductCustody(w,"native-product-deposit-refused",false);
        _productTransfers=2;
        var saved=MachineSave.StorageItems(q.Grid).ToArray();
        if(put.After!=NativeWarehouseCut(w,q)||!_productLedger.Put(w,ProductionSystem.DryQaTown,q.Owner,q.Source.Site,q.Store.Site,q.Record,q.Porter,beforeObserved,ProductObserved(w,q),token,true,true,true)||
           saved is not [var written]||written.BaseId!=q.Record||written.Quantity!=1||written.X!=token.X||written.Y!=token.Y||q.Grid.Items is not [var stored]||!ReferenceEquals(stored,token))return FinishProductCustody(w,"invalid-native-product-deposit-receipt",false);
        ProductNote("PUT",new{w.Tick,porter=q.Porter.ToString(),token="product-1",product=q.Record,before=put.Before,after=put.After,sameObject=true,serializedUnits=1,x=token.X,y=token.Y});_productStage=ProductStage.Delivered;return FinishProductCustody(w,"one-native-produced-product-stored",true);
    }
    private bool FinishProductCustody(World w,string outcome,bool pass)
    {
        if(!_productCarryRunning)return true;
        _productCarryRunning=false;_warehouseRouteDone=true;_warehouseRouteRunning=false;Interlocked.Exchange(ref _productOffer,null);
        if(!pass)_productStage=ProductStage.Refused;
        if(_warehouseGoalStarted&&w.Characters.TryResolveNext(_routePorter,out int slot)&&ModGoals.Holds(w,slot,WarehouseProductGoal))ModGoals.Done(w,slot,WarehouseProductGoal);
        ProductNote("END",new{w.Tick,pass,outcome,miner=_routeMiner.ToString(),porter=_routePorter.ToString(),sourceCount=_routeSource?.Output?.Count,gridUnits=_routeGrid?.Items.Count,bagUnits=_routeBag?.All().Count(i=>i.Record==_routeRecord),transfers=_productTransfers,actualMovement=_productWalkTick>=0,npcOrders=0,save=false});return true;
    }
}
#endif
