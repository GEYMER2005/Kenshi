using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using LivingEconomyBridge.ConnectedOrder;
using LivingEconomyBridge.Meitou;
using LivingEconomyBridge.Trading;
using Meitou.Data.Ui;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;
// A single native-window acceptance fixture, never part of a candidate/production DLL.
internal sealed class NativeRemainderQa(Action<string> log,string save,ulong traderStable):ITickSystem,IModSaveData,ITradeObserver,IStorageFilter
{
    const string ControlSku="1914-gamedata.base", Backup="1-zone18.35-INGAME";
    const string ControlWarehouse="2-zone18.35-INGAME";
    string Warehouse=ControlWarehouse;
    System.Numerics.Vector3 altPosition;
    string? altStorage;
    bool altReady;
    int closedWait;
    const BindingFlags Internal = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    string Item=ControlSku;
    static bool Alternate => Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT")=="other";
    sealed record Ticket(CharacterId Trader,NativeRemainderPrompt Prompt);
    sealed record ClickArm(CharacterId Trader,int Row,HeldItemView View);
    static ClickArm? armed;
    static NativeAvailabilityFrame.Frame[] availability=[];
    static int availabilityDiagnostic;
    static PropertyInfo? nativeSession,nativeSnapshot;
    static int pressed,location,badgeFrames;
    static FieldInfo? shownTrader,playerField,frontendField,inventoryPlayerField;
    static PropertyInfo? frontendProp,pendingProp;
    static FieldInfo? pendingField;
    static MethodInfo? confirm,menuPause,askQuantity;
    static PropertyInfo? quantityPanel;
    static int requestedUnits;
    static Ticket? ticket;
    static Action<string>? trace;
    static int uiStage,answer;
    sealed record SavedLease(int Version,string Order,ulong Seller,ulong Buyer,int Units,long BuyerCats,long SellerCats,long BuyerGoods,long UnitPrice,string Shop,string Item,LocalPhysicalDelivery.Job? ClosedJob=null);
    SavedLease? held;
    bool broken;
    static bool ColdSettled=>Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT")=="settled";
    public void Write(System.IO.Stream output) => System.Text.Json.JsonSerializer.Serialize(output,held);
    public void Read(System.IO.Stream input)
    {
        try
        {
            held=System.Text.Json.JsonSerializer.Deserialize<SavedLease>(input);
            // Old QA snapshots had a legacy preview identifier alongside the
            // independently persisted, paid physical order. Upgrade only this
            // closed form if the real receipt binds the entire original order.
            if(held is {Version:2,ClosedJob:{Receipt:{}}} old&&old.ClosedJob is {} prior&&prior.Receipt is {} historic&&
               historic.Sale.Order==prior.Lease.Order&&historic.Sale.Record==old.Item&&prior.Lease.Record==old.Item&&
               historic.Sale.Buyer==old.Buyer&&historic.Sale.Seller==old.Seller&&historic.Sale.Counter==old.Shop&&
               historic.Sale.Units==old.Units&&historic.Sale.UnitPrice==old.UnitPrice)
                held=old with {Version=3,Order=prior.Lease.Order.ToString("D")};
            broken=held is not null&&(held.Version is not (2 or 3)||held.UnitPrice<=0||held.Units!=2||held.Seller==0||held.Buyer==0||
                 !Guid.TryParse(held.Order,out _)||held.BuyerCats<0||held.SellerCats<0||held.BuyerGoods<3);
            if(held?.ClosedJob is {} settled&&(held.Version!=3||held.Order!=settled.Lease.Order.ToString("D")||!delivery.RegisterClosedOnLoad(settled)))broken=true;
        }
        catch(System.Text.Json.JsonException){broken=true;}
    }
    bool FreeExact(long stock,int q)=>!broken&&held is null&&q==2&&stock>=q;
    int stage; ItemInstance? capacitySample;
    long startingMoney,startingOwned,shopMoney;
    NativeSplitAttempt? attempt;
    NativeRemainderPrompt? dialog;
    readonly NativeOfferBinding controller=new();
    ManagedBusinessStock.Authority? policy;
    readonly ManagedEscrow isolation=new();
    readonly PhysicalReservation reservation=new();
    string? vault;
    readonly LocalPhysicalDelivery delivery=new();
    PhysicalReservation.Lease? shipment;
    ulong shipmentSeller;
    long nextCrew, nextRoute;
    bool added;
    LocalPhysicalDelivery.Stage lastSignal;
    public bool Allows(World w,CharacterId actor,string site,StorageUse uses,string? sku)=>isolation.Allows(w,actor,site,uses,sku);
    bool ReadyVault(World w,string authorizedOwner,ItemInstance sample)
    {
        if(w.SystemOf<PopulationSystem>()?.Data is not {LevelBuildingIds:{}} p||
           w.SystemOf<ProductionSystem>() is not {} nativeProd||
           w.SystemOf<ConstructionSystem>() is not {} cons||
           w.Buildings.Find(Warehouse) is not {Complete:true,Destroyed:false,TownBuilt:true} existing||
           p.FactionId(existing.Owner)!=authorizedOwner)return false;
        var rec=p.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
               .Select(r=>nativeProd.Data(r.StringId)).FirstOrDefault(m=>m is {IsStorage:true}&&m.TakesByHand(sample.Record,sample.Type));
        if(rec is null||cons.Data(rec.Id) is not {} data)return false;
        var root=new System.Numerics.Vector2(existing.Position.X,existing.Position.Z);
        foreach(float radius in new[]{90f,120f,150f})
        foreach(var axis in new[]{System.Numerics.Vector2.UnitX,-System.Numerics.Vector2.UnitX,System.Numerics.Vector2.UnitY,-System.Numerics.Vector2.UnitY})
        {
            if(!WalkableSpots.Nearest(w.Walkability,root+radius*axis,out var near,14)||
               WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(y-existing.Position.Y)>16||
               w.Buildings.All.Any(x=>System.Numerics.Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<42*42))continue;
            var z=WorldLayout.ZoneOf(near.X,near.Y);
            if(w.ActiveZones?.Contains(z)!=true)continue;
            var site=new BuildSite{Id=w.Buildings.NewId(z,p.LevelBuildingIds),Record=data.Id,Name=data.Name,
              Position=new(near.X,y,near.Y),Rotation=System.Numerics.Quaternion.Identity,Owner=existing.Owner,Complete=true,Destroyed=false,
              TownBuilt=true,TownSiteIndex=existing.TownSiteIndex,Town=existing.Town,InNoTown=existing.InNoTown,ForeignTown=existing.ForeignTown,
              LevelTown=existing.LevelTown,Target=data.Target,Rate=data.Rate,Progress=data.Target,
              Materials=data.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
            w.Buildings.Add(site);
            if(nativeProd.Ensure(w,site) is not {Data.IsStorage:true,Storage:{Items.Count:0},ShopStock:false})return false;
            vault=site.Id;
            return isolation.TryProtect(w,new ManagedEscrow.AllowedScope(site.Id,authorizedOwner,save));
        }
        return false;
    }
    NativeOfferBinding.Prompt? nativePrompt;
    TradeSale? received;
    Guid expectedNative;
    public void Traded(World w,in TradeSale sale)
    {
        if(expectedNative!=Guid.Empty&&sale.Record==Item&&sale.Kind==TradeSaleKind.WindowBuy)received=sale;
    }

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          false)return; ulong seller=0;
        var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows",false);
        var inventory=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.InventoryWindows",false);
        var lift=inventory?.GetMethod("LiftAt",Internal,null,[typeof(string),typeof(UiControl),typeof(System.Numerics.Vector2)],null);
        var target=ui?.GetMethod("AddTraderContent",Internal,null,[typeof(List<UiControl>)],null);
        shownTrader=ui?.GetField("ShownTrader",Internal);
        playerField=ui?.GetFields(Internal).SingleOrDefault(f=>f.FieldType.Name=="PlayerInterface");
        var player=playerField?.FieldType;
        nativeSession=player?.GetProperty("Session",Internal);
        nativeSnapshot=nativeSession?.PropertyType.GetProperty("CurrentSnapshot",Internal|BindingFlags.Public);
        inventoryPlayerField=inventory?.GetFields(Internal).SingleOrDefault(f=>f.FieldType==player);
        quantityPanel=player?.GetProperty("StackSplitDialog",Internal);
        askQuantity=quantityPanel?.PropertyType.GetMethod("Ask",Internal,null,[typeof(HeldItemView),typeof(Action<int>)],null);
        confirm=player?.GetMethod("Confirm",Internal,null,[typeof(string),typeof(string),typeof(Action),typeof(string),
            typeof(ValueTuple<string,Action>?),typeof(string),typeof(bool)],null);
        menuPause=player?.GetMethod("UpdateMenuPause",Internal,null,Type.EmptyTypes,null);
        frontendProp=player?.GetProperty("Frontend",Internal);
        frontendField=player?.GetField("Frontend",Internal);
        var frontend=frontendProp?.PropertyType??frontendField?.FieldType;
        pendingProp=frontend?.GetProperty("PendingConfirmation",Internal);
        pendingField=frontend?.GetField("PendingConfirmation",Internal);
        if(nativeSnapshot?.PropertyType!=typeof(WorldSnapshot)||shownTrader?.FieldType!=typeof(CharacterId)||target?.ReturnType!=typeof(void)||confirm?.ReturnType!=typeof(void)||
           playerField is null||inventoryPlayerField is null||askQuantity?.ReturnType!=typeof(void)||lift?.ReturnType!=typeof(bool)||(pendingProp is null&&pendingField is null))
        {c.LogError($"QA_NATIVE_REMAINDER unsupported native modal signature: player={player!=null} confirm={confirm!=null} pending={pendingProp!=null||pendingField!=null}");return;}
        trace=c.Log;
        c.Harmony.Patch(target,postfix:new HarmonyMethod(typeof(NativeRemainderQa).GetMethod(nameof(NativeWindow),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.Harmony.Patch(lift!,prefix:new HarmonyMethod(typeof(NativeRemainderQa).GetMethod(nameof(InputRequest),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.AddSystem("native-remainder-qa",_=>new NativeRemainderQa(c.Log,p,seller),SystemAnchor.End);
    }
    static bool InputRequest(object __instance,string __0,UiControl __1,ref bool __result)
    {
        if(__0!="trader" || Volatile.Read(ref armed) is not {} a ||
           !__1.Properties.TryGetValue("TradeItem",out var token) || !int.TryParse(token,out int row) || row!=a.Row)
            return true;
        if(inventoryPlayerField?.GetValue(__instance) is not {} player || quantityPanel?.GetValue(player) is not {} pane)return true;
        if(Interlocked.CompareExchange(ref pressed,1,0)==0)
        {
            Action<int> amount=value=>Volatile.Write(ref requestedUnits,value);
            askQuantity!.Invoke(pane,[a.View,amount]); 
            trace?.Invoke("QA_NATIVE_REAL_CLICK_RECEIVED native quantity picker opened");
        }
        __result=true;return false; // no lift of a synthetic item
    }
    static void NativeWindow(object __instance,List<UiControl> __0)
    {
        try
        {
            if(Volatile.Read(ref armed) is {} awaiting && shownTrader?.GetValue(__instance) is CharacterId actual && actual==awaiting.Trader)
            {
                var cell=__0.FirstOrDefault(x=>x.Enabled&&x.Properties.TryGetValue("TradeItem",out var index)&&
                   int.TryParse(index,out int row)&&row==awaiting.Row);
                var frameButton=__0.FirstOrDefault(x=>x.Name=="ArrangeButton");
                var obj=playerField?.GetValue(__instance);
                var session=obj is null?null:nativeSession?.GetValue(obj);
                var view=session is null?null:nativeSnapshot?.GetValue(session) as WorldSnapshot;
                if(view?.Trade is {} tv) {
                   var history=Volatile.Read(ref availability);
                   var latest=history.LastOrDefault();
                   var exact=history.LastOrDefault(x=>x.InventoryRevision==view.Tick);
                   var rows=tv.Stock.Select(x=>new NativeAvailabilityFrame.Row(x.Index,x.Record,x.Material,x.Quantity,x.UnitPrice,x.Token)).ToArray();
                   bool stillCurrent=exact is not null&&latest is not null&&latest.InventoryRevision-exact.InventoryRevision is >=0 and <=6&&
                      latest.Buyer==exact.Buyer&&latest.Seller==exact.Seller&&latest.Observed.SequenceEqual(exact.Observed)&&latest.Captions.SequenceEqual(exact.Captions);
                   int count=stillCurrent?NativeAvailabilityFrame.Paint(__0,exact,1,view.Tick,tv.Customer,tv.Trader,rows):0;
                   if(count>0)Interlocked.Increment(ref badgeFrames);
                   else if(Interlocked.Increment(ref availabilityDiagnostic)<=7)
                       trace?.Invoke($"QA_NATIVE_AUTHORITY_HIDDEN uiTick={view.Tick} latest={latest?.InventoryRevision} exact={exact?.InventoryRevision} latestCaptions={latest?.Captions.Count} latestStock={latest?.Observed.Count} uiStock={rows.Length} stillCurrent={stillCurrent} cells={string.Join(",",__0.Where(x=>x.Properties.ContainsKey("TradeItem")).Take(3).Select(x=>x.Name))}");
                }
                if(cell is not null && frameButton is not null && Interlocked.Exchange(ref location,1)==0)
                   trace?.Invoke($"QA_NATIVE_REAL_CLICK_TARGET cx={(int)Math.Round(cell.Bounds.X+cell.Bounds.Width/2)} cy={(int)Math.Round(cell.Bounds.Y+cell.Bounds.Height/2)} anchorX={(int)Math.Round(frameButton.Bounds.X+frameButton.Bounds.Width/2)} anchorY={(int)Math.Round(frameButton.Bounds.Y+frameButton.Bounds.Height/2)}");
            }
            if(Volatile.Read(ref ticket) is not {} t || shownTrader?.GetValue(__instance) is not CharacterId who || who!=t.Trader ||
               playerField?.GetValue(__instance) is not {} player)return;
            int state=Volatile.Read(ref uiStage);
            if(state==0&&Interlocked.CompareExchange(ref uiStage,1,0)==0)
            {
                Action yes=()=>Interlocked.CompareExchange(ref answer,1,0);
                confirm!.Invoke(player,["Warehouse order",$"Order the remaining {t.Prompt.Units} units from the warehouse?",yes,"Yes",null,"No",false]);
                menuPause?.Invoke(player,null);
                trace?.Invoke("QA_NATIVE_REMAINDER_MODAL shown nativeMessage=true deferred=2");
                return;
            }
            if(state==1)
            {
                var front=frontendProp?.GetValue(player)??frontendField?.GetValue(player);
                if(front is not null&&(pendingProp?.GetValue(front)??pendingField?.GetValue(front)) is null)
                    Interlocked.CompareExchange(ref answer,2,0);
            }
        }
        catch(Exception ex) when(ex is TargetInvocationException or ArgumentException or InvalidOperationException)
        {if(Interlocked.Exchange(ref uiStage,99)!=99)trace?.Invoke("QA_NATIVE_REMAINDER_END pass=False modal "+ex.GetBaseException().Message);}
    }
    bool QualifyAlternate(World w,Shop shop,int sellerSlot)
    {
        if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ProductionSystem>() is not {} machines)return false;
        if(altStorage is not null)
        {
            if(w.Buildings.Find(ControlWarehouse) is not {} legal)return false;
            var sites=w.Buildings.All.Where(s=>s.Record==altStorage&&s.Owner==legal.Owner&&s.TownSiteIndex==legal.TownSiteIndex&&s.Complete&&!s.Destroyed&&
                  System.Numerics.Vector3.Distance(s.Position,altPosition)<5).Take(2).ToArray();
            if(sites.Length!=1||w.Machines.Find(sites[0].Id) is not {Data.IsStorage:true,Storage:{Items.Count:0},ShopStock:false})return false;
            Warehouse=sites[0].Id;altReady=true;log("QA_NATIVE_ALTERNATE_READY actual empty compatible QA storage + verified physical SKU");
            return true;
        }
        var physical=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).ToArray();
        if(physical.Length==0||physical.Any(g=>g is null)||physical.Distinct(ReferenceEqualityComparer.Instance).Count()!=physical.Length)return false;
        var choices=physical.Where(g=>g is not null).SelectMany(g=>g!.Items)
            .Where(x=>x.Record!=ControlSku)
            .GroupBy(x=>x.Record).Select(g=>(Id:g.Key, Rows:g.ToArray()))
            .Where(x=>x.Rows.Sum(x=>x.Quantity)>=5&&x.Rows.All(a=>PlainGoodsIdentity.CanCompare(a,x.Rows[0])&&a.Mark==StolenMark.None))
            .OrderBy(x=>x.Rows[0].IsFood)
            .ThenBy(x=>x.Rows.Length).ThenBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        var definitions=p.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
             .Select(r=>machines.Data(r.StringId)).Where(m=>m is {IsStorage:true}).ToArray();
        var viable=choices.Select(x=>(x.Id,x.Rows,M:definitions.FirstOrDefault(m=>m!.TakesByHand(x.Id,x.Rows[0].Type))))
             .FirstOrDefault(x=>x.M is not null);
        if(viable.Id is null||viable.M is null){Fail("no interchangeable alternate stock and compatible runtime storage");return false;}
        var pos=w.Characters.Next[sellerSlot].Position;
        var here=new System.Numerics.Vector2(pos.X,pos.Z);
        foreach(float radius in new[]{125f,160f,195f,230f})
        foreach(var axis in new[]{System.Numerics.Vector2.UnitX,-System.Numerics.Vector2.UnitX,System.Numerics.Vector2.UnitY,-System.Numerics.Vector2.UnitY})
        {
            if(!WalkableSpots.Nearest(w.Walkability,here+radius*axis,out var near,14)||
               WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
               w.Buildings.All.Any(x=>System.Numerics.Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<37*37))continue;
            if(w.Buildings.Find(ControlWarehouse) is not {TownBuilt:true,Complete:true} legal||
               w.Characters.Cold(sellerSlot)?.Faction!=legal.Owner||machines.Data(viable.M.Id) is null||
               w.SystemOf<ConstructionSystem>()?.Data(viable.M.Id) is not {} build)return false;
            Item=viable.Id;altStorage=viable.M.Id;
            altPosition=new(near.X,y,near.Y);
            var z=WorldLayout.ZoneOf(near.X,near.Y);
            var site=new BuildSite{Id=w.Buildings.NewId(z,p.LevelBuildingIds),Record=build.Id,Name=build.Name,
              Position=altPosition,Rotation=System.Numerics.Quaternion.Identity,Owner=legal.Owner,Complete=true,Destroyed=false,
              TownBuilt=true,TownSiteIndex=legal.TownSiteIndex,Town=legal.Town,InNoTown=legal.InNoTown,ForeignTown=legal.ForeignTown,
              LevelTown=legal.LevelTown,Target=build.Target,Rate=build.Rate,Progress=build.Target,
              Materials=build.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
            w.Buildings.Add(site);
            if(machines.Ensure(w,site) is not {Data.IsStorage:true,Storage:{Items.Count:0},ShopStock:false})
            {Fail("native authorised test storage did not register empty");return false;}
            log($"QA_NATIVE_ALTERNATE_CANDIDATE id={Item} nativeUnits={viable.Rows.Sum(a=>a.Quantity)} category={viable.Rows[0].Type} function={viable.Rows[0].ItemFunction} QAauthorizedCityStorage={altStorage}");
            return false;
        }
        Fail("no clear native footprint for QA storage");
        return false;
    }
    void Delivery(World w)
    {
       if(shipment is not {} work)return;
       if(!added)
       {
           if(w.Tick<2700||w.Tick<nextCrew)return;
           nextCrew=w.Tick+90;
           if(w.Buildings.Find(work.Vault) is not {} location||
              w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data is not {} data)return;
           var seller=w.LastingIds.Find(new(shipmentSeller));var buyer=w.LastingIds.Find(new(work.Buyer));
           var crew=w.Squads.All.Where(s=>s.Shop is null&&data.FactionId(s.Faction)==work.Owner)
                    .SelectMany(s=>s.Members).Distinct().Where(x=>x!=seller&&x!=buyer).Select(x=>(Id:x,Slot:w.Characters.TryResolveNext(x,out var slot)?slot:-1))
                    .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Inventory:{},Medical:{Dead:false,Incapacitated:false}} d&&
                       data.FactionId(d.Faction)==work.Owner&&d.OrderQueue.Count==0&&
                       d.Running?.Row.ToString() is ("RelaxInTownPackage" or "Shopping" or "StayInHome")&&
                       !global::Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,x.Slot)&&
                       System.Numerics.Vector3.Distance(w.Characters.Next[x.Slot].Position,location.Position)<=780)
                    .OrderBy(x=>System.Numerics.Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,location.Position)).Take(2).ToArray();
           if(crew.Length!=2)
           {if(w.Tick>6200){stage=99;log("INTEGRATED_SHIPMENT_END pass=False no free pair from real town");}return;}
           ulong k=w.LastingIds.GetOrGive(crew[0].Id).Value;ulong p=w.LastingIds.GetOrGive(crew[1].Id).Value;
           if(!delivery.Add(new LocalPhysicalDelivery.Job(work,shipmentSeller,k,p,LocalPhysicalDelivery.Stage.Reserved)))
           {stage=99;log("INTEGRATED_SHIPMENT_END pass=False unique crew and lease admission failed");return;}
           added=true;
           log($"INTEGRATED_SHIPMENT_READY order={work.Order} physicalVault={work.Vault} keeper={k} porter={p} noPlayerOrders=True");
       }
       var signal=delivery.Step(w,work.Order,isolation);
       if(signal.Status!=lastSignal||w.Tick>=nextRoute)
       {lastSignal=signal.Status;nextRoute=w.Tick+360;log($"INTEGRATED_SHIPMENT_PHASE tick={w.Tick} order={work.Order} step={signal.Status} note={signal.Why} buyerCats={w.Player.Money}");}
       if(signal.Status==LocalPhysicalDelivery.Stage.Paid&&delivery.Jobs.SingleOrDefault(x=>x.Lease.Order==work.Order)?.Receipt is {} receipt)
       {
          bool check=delivery.Step(w,work.Order,isolation).Status==LocalPhysicalDelivery.Stage.Paid&&
                     w.Player.Money==receipt.BuyerAfter&&receipt.BuyerBefore-receipt.BuyerAfter==work.Units*work.UnitPrice;
          if(check&&held is {} old&&delivery.Jobs.SingleOrDefault(x=>x.Lease.Order==work.Order)is {} completed)
              held=old with {ClosedJob=completed};
          log($"INTEGRATED_SHIPMENT_END pass={check} order={work.Order} amount={work.Units} exactUnit={work.UnitPrice} buyer={receipt.BuyerBefore}->{receipt.BuyerAfter} seller={receipt.SellerBefore}->{receipt.SellerAfter} noForceBuyer=True");
          stage=99;
       }
    }
    void VerifyClosed(World w)
    {
       if(w.Tick<1100)return;
       if(broken||held is not {ClosedJob:{Receipt:{}}} old||old.ClosedJob is not {} closed||closed.Receipt is not {} bill||
          w.SystemOf<PopulationSystem>()?.Data is not {} population)
       {stage=99;log("INTEGRATED_COLD_END pass=False no durable exact closed receipt");return;}
       var l=closed.Lease;
       var buyer=w.LastingIds.Find(new(l.Buyer));var seller=w.LastingIds.Find(new(closed.Employer));
       long? Count(ulong id)
       {
           var actor=w.LastingIds.Find(new(id));
           return !actor.IsNone&&w.Characters.TryResolveNext(actor,out var i)&&w.Characters.Cold(i)?.Inventory is {} inv
              ?inv.All().Where(x=>x.Record==l.Record).Sum(x=>(long)x.Quantity):null;
       }
       var merchant=w.Squads.All.SingleOrDefault(s=>s.Leader==seller&&s.Shop?.Building==l.Counter);
       if(merchant is null||buyer.IsNone||Count(l.Buyer) is not {} received||
          Count(closed.Keeper) is not {} keeper||Count(closed.Porter) is not {} porter)
       {if(w.Tick>3500){stage=99;log("INTEGRATED_COLD_END pass=False actors not attested");}return;}
       if(w.Buildings.Find(l.Vault)is not {Complete:true,Destroyed:false} site||population.FactionId(site.Owner)!=l.Owner)
       {stage=99;log("INTEGRATED_COLD_END pass=False physical vault authority missing");return;}
       var disk=SaveGame.Load(save);
       if(!disk.Zones.TryGetValue(site.Zone,out var z)||
          z.BuildingList?.Instances.Where(b=>b.Target==site.Record&&b.Id==l.Vault).Take(2).ToArray() is not {Length:1} located)
       {stage=99;log("INTEGRATED_COLD_END pass=False native vault checkpoint missing");return;}
       var fields=z.File.Records.Where(x=>located[0].States.Contains(x.StringId)).ToArray();
       string owner=publicationOwner();
       string publicationOwner()=>population.FactionId(site.Owner)??"";
       bool owns=fields.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
                 x.Strings.TryGetValue("owner faction ID",out var storedOwner)&&storedOwner==owner)==1;
       long savedRemaining=fields.Where(x=>x.RecordType==FcsRecordType.InventoryState)
                 .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(i=>i.BaseId==l.Record).Sum(i=>(long)i.Quantity);
       bool sealedAlready=delivery.Step(w,l.Order,isolation).Status==LocalPhysicalDelivery.Stage.Paid&&
                           !delivery.RegisterClosedOnLoad(closed);
       bool pass=owns&&savedRemaining==0&&sealedAlready&&received==old.BuyerGoods+old.Units&&keeper==0&&porter==0&&
                 w.Player.Money==bill.BuyerAfter&&merchant.Money==bill.SellerAfter;
       stage=99;
       log($"INTEGRATED_COLD_END pass={pass} provedOwner={owns} physicalBuyer={received} keeper={keeper} porter={porter} savedVault={savedRemaining} buyerCats={w.Player.Money} sellerCats={merchant.Money} alreadyPaid={sealedAlready} canonical={old.Order==l.Order.ToString("D")} noHydrationOrReplay=True");
    }
    void Fail(string reason){stage=99;log("QA_NATIVE_REMAINDER_END pass=False "+reason);}
    public void SlowWorld(World w)
    {
        if(stage>=99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(ColdSettled){VerifyClosed(w);return;}
        if(stage==90){Delivery(w);return;}
        if(w.SystemOf<TradeSystem>() is not {} trade)return;
        var native=w.Squads.All.Where(x=>x.Faction==23&&x.Shop?.Building=="18.35:17-rebirth-INGAME"&&w.Characters.IsAlive(x.Leader)).Take(2).ToArray(); if(native.Length!=1)return; var seller=native[0].Leader; var currentSeller=w.LastingIds.GetOrGive(seller).Value; if(traderStable!=0&&traderStable!=currentSeller)return;
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true,Inventory:{} bag} ||
           !w.Characters.TryResolveNext(seller,out var m)||!w.Characters.IsAlive(seller) ||
           w.Squads.All.SingleOrDefault(x=>x.Leader==seller && x.Faction==23 && x.Shop is not null) is not {} squad ||
           squad.Shop is not {Building:{Length:>0} shopBuilding} shop)return;
        if(Alternate&&!altReady&&!QualifyAlternate(w,shop,m))return;
        if(w.Machines.Find(Warehouse) is not {Storage:{} depot})return;
        long Count(Inventory g)=>NativeFreightRoute.Units(g,Item);
        long owned=Count(bag);
        if(broken){stage=99;log("B2_LEASE_COLD pass=False invalid envelope");return;}
        if(held is {} old)
        {
            bool coldPass=old.Seller==currentSeller&&w.LastingIds.Find(new LastingId(old.Buyer))==buyer&&
              old.BuyerCats==w.Player.Money&&old.SellerCats==squad.Money&&old.BuyerGoods==owned&&Count(depot)==2&&!FreeExact(Count(depot),2);
            stage=99;
            log($"B2_LEASE_COLD pass={coldPass} order={old.Order} buyerGoods={owned} buyerCats={w.Player.Money} sellerCats={squad.Money} stock={Count(depot)} secondHold={FreeExact(Count(depot),2)}");
            return;
        }
        if(stage==0)
        {
            if(w.Machines.Find(Backup) is not {Storage:{} buffer})return;
            int have=(int)Count(depot);
            if(have is <0 or >2||(!Alternate&&have!=1))return;
            // QA fixture setup only: the building may be shown, but the verified
            // native trade view must be fully closed and have no projection.
            // Production stock enumeration retains the conservative interior gate.
            var offers=PhysicalLots036.Of(w,trade,shop,false,Item,1);
            capacitySample=offers.FirstOrDefault().Lot?.Copy();
            long stock=offers.Sum(x=>(long)x.Lot.Quantity);
            if(ReferenceEquals(depot,buffer)){Fail("depot aliases quarantine buffer");return;}
            if(stock<3+2-have)
            {
                if(closedWait++%40==0)log($"QA_NATIVE_CLOSED_WAIT tick={w.Tick} stock={stock} rawFixture={shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).Where(g=>g is not null).SelectMany(g=>g!.Items).Where(i=>i.Record==Item).Sum(i=>i.Quantity)} open={trade.PublishTrade() is not null} projected={shop.Stock.Items.Count} interior={squad.HomeInteriorShown} held={w.Players.Seats[0].Held is not null}");
                if(closedWait>=220){Fail("authoritative closed native stock not confirmed");}
                return;
            }
            int toDepot=2-have;
            foreach(var row0 in offers)
            {
                int n=Math.Min(toDepot,row0.Lot.Quantity);
                if(n>0&&InventoryTransfer.TryMove(row0.Grid,row0.Lot,depot,n))toDepot-=n;
                if(toDepot==0)break;
            }
            if(Count(depot)!=2||toDepot!=0){Fail("fixture could not preserve two actual units in authorised depot");return;}
            long excess=stock-(2-have)-3;
            foreach(var item in PhysicalLots036.Of(w,trade,shop,false,Item,1))
            {
                int qty=(int)Math.Min(excess,item.Lot.Quantity);
                if(qty==0)break;
                if(!InventoryTransfer.TryMove(item.Grid,item.Lot,buffer,qty)){Fail("fixture buffer did not fit excess");return;}
                excess-=qty;
            }
            stock=PhysicalLots036.Of(w,trade,shop,false,Item,1).Sum(x=>(long)x.Lot.Quantity);
            if(excess!=0||stock!=3||Count(depot)!=2){Fail($"fixture stock={stock} warehouse={Count(depot)}");return;}
            // The first real control correctly issued only one when the buyer lacked space. This separate QA fixture
            // physically parks their existing pack items in the independent buffer, never deletes or changes real gear.
            foreach(var item in bag.Items.Where(x=>x.Section=="main"&&x.Contents is null&&x.Quantity>0).ToArray())
                if(!InventoryTransfer.TryMove(bag,item,buffer,item.Quantity)){Fail("QA spare storage cannot hold buyer's previous possessions");return;}
            stage=1;log("QA_NATIVE_REMAINDER_SEEDED physicalShop=3 warehouse=2 excessPreserved=True buyerMainClearedIntoBuffer=True");return;
        }
        if(stage==1)
        {
            if(System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85)return;
            trade.Inputs(w,[new OpenTrade(buyer,seller){Tick=w.Tick}]);stage=2;return;
        }
        if(stage==2)
        {
            if(trade.PublishTrade() is not {} view || view.Trader!=seller||view.Customer!=buyer)return;
            var row=view.Stock.SingleOrDefault(i=>i.Record==Item&&i.Quantity==3);
            if(row is null){Fail("native shop did not produce the real 3-unit stack");return;}
            if(Volatile.Read(ref pressed)==0)
            {
                var preview=new HeldItemView(row.Record,row.Name,row.Material,default,"",row.Quantity+(int)Count(depot),
                    row.Width,row.Height,row.Charge,ItemOwner.Stock,-1){Rotated=row.Rotated};
                var viewAuthority=w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data.FactionId(squad.Faction) is {} licensedOwner?
                   new ManagedBusinessStock.Authority("registered-shop",shopBuilding,licensedOwner,[Warehouse],[]):null;
                var captured=viewAuthority is {} scope ? NativeAvailabilityFrame.Capture(w,scope,1,w.Tick+1) : null;
                if(captured is null)Volatile.Write(ref availability,[]);
                else Volatile.Write(ref availability,Volatile.Read(ref availability).Where(x=>x.InventoryRevision>=w.Tick+1-6&&x.InventoryRevision<w.Tick+1).Append(captured).ToArray());
                Volatile.Write(ref armed,new(seller,row.Index,preview));return;
            }
            int requested=Volatile.Read(ref requestedUnits);
            if(requested<=0)return; // actual native picker action not a virtual stack transfer
            if(Volatile.Read(ref badgeFrames)==0){Fail("no authoritative availability frame reached native window");return;}
            if(requested!=5){Fail($"test expects 5 from quantity picker, got {requested}");return;}
            log($"QA_NATIVE_PICKER selected={requested} shelf={row.Quantity} warehouse={Count(depot)} nativeBadgeBuiltFrames={Volatile.Read(ref badgeFrames)}");
            if(Volatile.Read(ref armed) is not {} clickIdentity||clickIdentity.Trader!=seller||clickIdentity.Row!=row.Index)
            {Fail("native stock identity changed between click and purchase");return;}
            Volatile.Write(ref availability,[]);
            Volatile.Write(ref armed,null);
            var payer=w.LastingIds.GetOrGive(buyer).Value;
            var q=new NativeTradeQuote(Guid.NewGuid(),currentSeller,payer,shopBuilding,Item+":verified-fixture",row.UnitPrice,1);
            if(!NativeSplitAttempt.TryPlan(Guid.NewGuid(),q,new(3,2),requested,out attempt)||attempt is null)
            {Fail("quote refused");return;}
            ItemInstance[] preItems=capacitySample is {} raw?[raw]:Array.Empty<ItemInstance>();
            if(preItems.Length==0){Fail("physical checkout has no raw item");return;}
            int WouldFit(Inventory grid)
            {
                var copy=grid.Copy(); long before=Count(copy);
                for(int n=0;n<5;n++){
                    var test=preItems[0].Copy();test.Quantity=1;test.Section="main";
                    long old=Count(copy);copy.Add(test);
                    if(Count(copy)!=old+1)break;
                }
                return (int)(Count(copy)-before);
            }
            int fit=WouldFit(bag);
            if(fit<5 && bag.Backpack is null)
            {
                var factory=w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data;
                foreach(var candidate in factory?.Db.Records.Where(r=>r.Value.Type==global::Meitou.Data.Fcs.FcsRecordType.Container &&
                             r.Value.Name.Contains("Backpack",StringComparison.OrdinalIgnoreCase)).OrderBy(r=>r.Key,StringComparer.Ordinal).ToArray()??[]){
                    var pack=factory!.Items.Create(candidate.Key,1);
                    if(pack?.Contents is not {Width:>0,Height:>0})continue;
                    pack.Section="backpack_attach";
                    var comparison=bag.Copy();comparison.Items.Add(pack.Copy());
                    if(WouldFit(comparison)<5)continue;
                    bag.Items.Add(pack);
                    log($"QA_NATIVE_CAPACITY fixture five verified native bag={pack.Record} fitAfter={WouldFit(bag)}");
                    break;
                }
            }
            if(WouldFit(bag)<5){Fail("fixture cannot fit 5 measured physical copies without changing the order");return;}
            if(Alternate&&row.UnitPrice>0&&row.UnitPrice<=1000000)
            {
                long minimum=row.UnitPrice*5L;
                long topup=Math.Max(0,minimum-w.Player.Money);
                if(topup>0)
                {
                    if(squad.Money<topup){Fail("fixture does not have enough existing combined cash for five; no cash created");return;}
                    long pb=w.Player.Money,sb=squad.Money;
                    w.Player.Money+=topup;squad.Money-=topup;
                    log($"QA_NATIVE_EQUAL_FUNDS noncommercial physical fixture existing cash buyer={pb}->{w.Player.Money} seller={sb}->{squad.Money} unchangedTogether={pb+sb==w.Player.Money+squad.Money}");
                }
            }
            startingMoney=w.Player.Money;startingOwned=owned;shopMoney=squad.Money;
            var pd=w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data;
            if(pd?.FactionId(squad.Faction)is not {} owner){Fail("no authoritative seller owner");return;}
            if(capacitySample is not {} specimen||!ReadyVault(w,owner,specimen)||vault is not {} reservedSite){Fail("no safe exact empty dedicated QA vault");return;}
            policy=new ManagedBusinessStock.Authority("registered-shop",shopBuilding,owner,[Warehouse],[reservedSite]);
            var counted=ManagedBusinessStock.Read(w,policy);
            if(!counted.Attested||counted.Stock?.Rows.Where(x=>x.Variant.Record==Item&&x.Shelf==3&&x.Depot==2).Take(2).ToArray() is not {Length:1} rows)
            {Fail("production physical offer cannot be attested "+counted.Reason);return;}
            var armedCommercial=controller.Arm(w,policy,rows[0],buyer,seller,row.Index,requested,1,w.Tick+2100);
            if(armedCommercial is null){Fail("new binder could not arm actual current native row");return;}
            int immediate=controller.SubmitNative(w,armedCommercial.Id,1,out var actualToken);
            if(immediate!=3||actualToken is null){Fail("new binder did not send immediate-only native token");return;}
            expectedNative=armedCommercial.Id;received=null;
            trade.Inputs(w,[new BuyItem(actualToken,immediate){Tick=w.Tick,Into=buyer}]);
            expectedNative=Guid.Empty;
            long paid=startingMoney-w.Player.Money;
            int moved=(int)(Count(bag)-owned);
            var revised=q with{Revision=2};
            if(paid<=0||squad.Money-shopMoney!=paid||
               !attempt.TryCompleteImmediate(new(attempt.Plan.Attempt,q,moved,true,revised),out var ask))
            {Fail($"native receipt missing moved={moved} paid={paid}");return;}
            var fresh=received;
            var compare=capacitySample!;
            long currentMatching=bag.All().Where(x=>PlainGoodsIdentity.CanCompare(x,compare)).Sum(x=>(long)x.Quantity);
            if(fresh is not {} receipt||controller.ReceiveExactNative(w,armedCommercial.Id,1,in receipt,moved==3&&currentMatching>=3,
                      w.Player.Money-startingMoney,squad.Money-shopMoney) is not {} certified)
            {Fail("new binding did not see matching real trade receipt and balances");return;}
            nativePrompt=certified;
            log($"QA_NATIVE_BOUND_RECEIPT kind={receipt.Kind} units={receipt.Units} exactPrice={receipt.Price} isolatedSellerMatch=True");
            dialog=ask;
            Volatile.Write(ref ticket,new(seller,ask));
            stage=3;log($"QA_NATIVE_REMAINDER_IMMEDIATE pass=True moved={moved} paid={paid} warehouse={Count(depot)}");return;
        }
        int choice=Volatile.Read(ref answer);
        if(stage==3&&choice>0&&dialog is {} pending&&attempt is not null)
        {
            bool yes=choice==1;
            bool accepted=attempt.TryResolve(pending,yes,pending.Quote,(int)Count(depot),out var intent);
            bool replay=attempt.TryResolve(pending,true,pending.Quote,(int)Count(depot),out _);
            if(policy is not {} current||nativePrompt is not {} proof){Fail("no validated bound modal");return;}
            var confirmation=controller.Accept(w,proof.PromptId,1,yes,current);
            bool secondBind=controller.Accept(w,proof.PromptId,1,true,current) is not null;
            bool boundCorrect=(yes?confirmation?.Deferred==2:confirmation is null)&&!secondBind;
            log($"QA_NATIVE_BOUND_ACCEPT choice={yes} exactDeferred={confirmation?.Deferred} repeated={secondBind}");
            bool pass=boundCorrect&&accepted==yes && (!yes||intent.Units==2) && !replay && owned==startingOwned+3 &&
                      w.Player.Money<startingMoney && startingMoney-w.Player.Money==squad.Money-shopMoney && Count(depot)==2;
            if(pass&&yes&&FreeExact(Count(depot),2)&&confirmation is {} authority&&vault is {} destination)
            {
                var physical=reservation.Reserve(w,authority,current,isolation,Warehouse,destination);
                var repeatedPhysical=reservation.Reserve(w,authority,current,isolation,Warehouse,destination);
                var savedGrid=w.Machines.Find(destination)?.Storage;
                bool success=physical is {} lease&&Count(depot)==0&&savedGrid is not null&&
                    savedGrid.Items.Where(i=>i.TagOf(PhysicalReservation.Marker)==lease.Tag).Sum(i=>i.Quantity)==2&&repeatedPhysical is null&&
                    w.Player.Money==startingMoney-authority.Immediate*authority.UnitPrice&&squad.Money==shopMoney+authority.Immediate*authority.UnitPrice;
                log($"QA_NATIVE_BOUND_PHYSICAL_RESERVE pass={success} warehouse={Count(depot)} vault={savedGrid?.Items.Sum(x=>x.Quantity)} repeated={repeatedPhysical is not null} noDeferredCharge=True");
                if(!success){Fail("fresh physical reservation did not match manifest");return;}
                shipment=physical;shipmentSeller=currentSeller;
                held=new SavedLease(3,authority.Id.ToString("D"),currentSeller,w.LastingIds.GetOrGive(buyer).Value,
                    2,w.Player.Money,squad.Money,owned,pending.Quote.UnitPrice,pending.Quote.Counter,Item);
                log($"B2_LEASE_HELD order={held.Order} physicalVault={savedGrid?.Items.Sum(x=>x.Quantity)} remainingWarehouse={Count(depot)} unitPrice={held.UnitPrice} shop={held.Shop} item={held.Item} buyerCats={held.BuyerCats} sellerCats={held.SellerCats}");
            }
            stage=pass&&yes&&shipment is not null?90:99;Volatile.Write(ref ticket,null);
            log($"QA_NATIVE_REMAINDER_END pass={pass} decision={(yes?"yes":"no")} immediate=3 warehouse={Count(depot)} intent={(accepted?intent.Units:0)} replay={replay} noDeferredCharge=True");
        }
    }
}

