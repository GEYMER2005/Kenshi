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
using Meitou.Simulation.Saving;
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
    static bool Alternate => Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT") is ("other" or "reserve");
    sealed record Ticket(CharacterId Trader,NativeRemainderPrompt Prompt);
    sealed record ClickArm(CharacterId Trader,int Row,HeldItemView View);
    static ClickArm? armed;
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
    sealed record SavedLease(int Version,string Order,ulong Seller,ulong Buyer,int Units,long BuyerCats,long SellerCats,long BuyerGoods,long UnitPrice,string Shop,string Item,LocalPhysicalDelivery.Job? ClosedJob=null,LocalPhysicalDelivery.Job? OpenJob=null,string? VariantWitness=null,CarriedCheckoutEnvelope.Snapshot? PreparedFinal=null);
    SavedLease? held;
    bool broken;
    static bool ColdSettled=>Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT")=="settled";
    static bool CarriedCheckpoint=>Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIED_ORDER")=="1";
    static bool ReserveOnly=>Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT")=="reserve";
    static bool ResumePending=>Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT")=="pending";
    static string Witness(ItemInstance v)=>System.Text.Json.JsonSerializer.Serialize(new{v.Record,v.Type,v.MaterialId,v.CompanyId,v.ColourId,
       v.Tags,v.Mark,v.Level,v.Quality,v.Crafter,v.CrafterClan,v.CrafterPlayers,v.Uniform,v.ItemFunction,v.Charges,v.MaxCharges,
       v.LimbDamage,v.LimbWear,v.LimbStun,v.Rotated,v.Width,v.Height,v.StackLimit});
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
            broken=held is not null&&(held.Version is not (2 or 3 or 4)||held.UnitPrice<=0||held.Units!=2||held.Seller==0||held.Buyer==0||
                 !Guid.TryParse(held.Order,out _)||held.BuyerCats<0||held.SellerCats<0||held.BuyerGoods<0||held.ClosedJob is null&&held.Version!=4&&held.BuyerGoods<3);
            if(held is {Version:4} saved&&(saved.OpenJob is not {Receipt:null} awaiting||
               awaiting.Status!=(CarriedCheckpoint?LocalPhysicalDelivery.Stage.Porter:LocalPhysicalDelivery.Stage.Reserved)||
               saved.ClosedJob is not null||saved.VariantWitness is not {Length:>0 and <=4096}||
               saved.Order!=awaiting.Lease.Order.ToString("D")||saved.Buyer!=awaiting.Lease.Buyer||saved.Seller!=awaiting.Employer||
               saved.Item!=awaiting.Lease.Record||saved.Shop!=awaiting.Lease.Counter||saved.Units!=awaiting.Lease.Units||saved.UnitPrice!=awaiting.Lease.UnitPrice))broken=true;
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
        if(shownTrader?.FieldType!=typeof(CharacterId)||target?.ReturnType!=typeof(void)||confirm?.ReturnType!=typeof(void)||
           playerField is null||inventoryPlayerField is null||askQuantity?.ReturnType!=typeof(void)||lift?.ReturnType!=typeof(bool)||(pendingProp is null&&pendingField is null))
        {c.LogError($"QA_NATIVE_REMAINDER unsupported native modal signature: player={player!=null} confirm={confirm!=null} pending={pendingProp!=null||pendingField!=null}");return;}
        trace=c.Log;
        c.Harmony.Patch(target,postfix:new HarmonyMethod(typeof(NativeRemainderQa).GetMethod(nameof(NativeWindow),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.Harmony.Patch(lift!,prefix:new HarmonyMethod(typeof(NativeRemainderQa).GetMethod(nameof(InputRequest),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.AddSystem("native-remainder-qa",_=>new NativeRemainderQa(c.Log,p,seller),SystemAnchor.End);
    }
    sealed record WarehouseButton(CharacterId Trader,string Title);
    static WarehouseButton? warehouseButton;
    static WarehouseOnlyCheckout.Prompt? warehouseModal;
    static int warehouseClick, warehouseUiStage, warehouseAnswer, warehousePosition;
    readonly WarehouseOnlyCheckout warehouseCheckout=new();
    ManagedBusinessStock.Authority? warehouseRights;
    string? warehouseVault;
    long warehouseCash,warehouseSellerCash,warehouseBuyerGoods,warehouseStock;
    bool answerNo=>Environment.GetEnvironmentVariable("BRIDGE_NATIVE_REMAINDER_VARIANT")=="no";
    static bool InputRequest(object __instance,string __0,UiControl __1,ref bool __result)
    {
        if(__0!="trader"||!__1.Properties.TryGetValue("LebWarehousePreview",out var token))return true;
        if(token=="qa-warehouse-order-1"&&Volatile.Read(ref warehouseButton) is not null&&warehouseModal is null)
           if(Interlocked.CompareExchange(ref warehouseClick,1,0)==0)trace?.Invoke("QA_WAREHOUSE_CLICK_RECEIVED detached control, no native stock lift");
        __result=true;return false;
    }
    static void NativeWindow(object __instance,List<UiControl> __0)
    {
        try {
            if(Volatile.Read(ref warehouseButton) is not {} button||shownTrader?.GetValue(__instance) is not CharacterId actual||
              actual!=button.Trader||playerField?.GetValue(__instance) is not {} player)return;
            if(Volatile.Read(ref warehouseModal) is {} md) {
                if(Interlocked.CompareExchange(ref warehouseUiStage,1,0)==0) {
                   Action yes=()=>Interlocked.CompareExchange(ref warehouseAnswer,1,0);
                   confirm!.Invoke(player,["Warehouse order",$"Order {md.Quote.Units} units from warehouse for {md.Quote.Total} cats? Pay on delivery.",yes,"Yes",null,"No",false]);
                   menuPause?.Invoke(player,null);
                   trace?.Invoke("QA_WAREHOUSE_MODAL nativeMessage=True actualQuotedTotal="+md.Quote.Total);
                }
                else if(Volatile.Read(ref warehouseUiStage)==1) {
                   var front=frontendProp?.GetValue(player)??frontendField?.GetValue(player);
                   if(front is not null&&(pendingProp?.GetValue(front)??pendingField?.GetValue(front)) is null)
                      Interlocked.CompareExchange(ref warehouseAnswer,2,0);
                }
                return;
            }
            if(Volatile.Read(ref warehouseClick)!=0)return;
            var grid=__0.FirstOrDefault(c=>c.Name=="backpack_content")??__0.FirstOrDefault(c=>c.Name=="main")??
                __0.Where(c=>c.Skin.Contains("InventorySlot",StringComparison.Ordinal)).OrderByDescending(c=>c.Bounds.Width*c.Bounds.Height).FirstOrDefault();
            var anchor=__0.FirstOrDefault(x=>x.Name=="ArrangeButton");
            if(grid is null||anchor is null)return;
            var items=__0.Where(x=>x.Enabled&&x.Properties.ContainsKey("TradeItem")).ToArray();
            var g=grid.Bounds;
            float width=MathF.Min(104,g.Width/2),height=MathF.Min(30,g.Height/3);
            if(width<32||height<13)return;
            for(float y=g.Y+1;y+height<=g.Y+g.Height;y+=height)for(float x=g.X+1;x+width<=g.X+g.Width;x+=width) {
                if(items.Any(q=>q.Bounds.X+q.Bounds.Width>x&&q.Bounds.X<x+width&&q.Bounds.Y+q.Bounds.Height>y&&q.Bounds.Y<y+height))continue;
                var props=new Dictionary<string,string>{{"LebWarehousePreview","qa-warehouse-order-1"},{"TextAlign","Center"},
                        {"NeedMouse","true"},{"FontName","Kenshi_StandardFont_Medium"}};
                __0.Add(new UiControl("bridge-warehouse-order-1","TextBox",new(x,y,width,height),button.Title,"","",true,props,
                     new System.Numerics.Vector4(0.10f,0.17f,0.20f,0.85f),TextColour:new(0.72f,1f,0.9f,1f),Pickable:true,Clip:grid.Clip));
                if(Interlocked.Exchange(ref warehousePosition,1)==0)
                    trace?.Invoke($"QA_WAREHOUSE_CLICK_TARGET cx={(int)Math.Round(x+width/2)} cy={(int)Math.Round(y+height/2)} anchorX={(int)Math.Round(anchor.Bounds.X+anchor.Bounds.Width/2)} anchorY={(int)Math.Round(anchor.Bounds.Y+anchor.Bounds.Height/2)}");
                return;
            }
        }
        catch(Exception ex) when(ex is TargetInvocationException or ArgumentException or InvalidOperationException)
        {if(Interlocked.Exchange(ref warehouseUiStage,99)!=99)trace?.Invoke("QA_NATIVE_REMAINDER_END pass=False warehouse modal "+ex.GetBaseException().Message);}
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
           if(ReserveOnly&&!CarriedCheckpoint) {
               var job=delivery.Jobs.Single(x=>x.Lease.Order==work.Order);
               var contents=w.Machines.Find(work.Vault)?.Storage;
               var variant=contents?.Items.FirstOrDefault(x=>x.TagOf(PhysicalReservation.Marker)==work.Tag);
               if(held is not {} stub||variant is null||contents?.Items.Sum(x=>x.Quantity)!=work.Units){Fail("no exact cold checkpoint custody");return;}
               held=stub with {Version=4,OpenJob=job,VariantWitness=Witness(variant)};
               stage=88;
               log($"WAREHOUSE_PENDING_CHECKPOINT pass=True order={work.Order} physicalVault={work.Units} escrow={work.Vault} buyerCats={stub.BuyerCats} sellerCats={stub.SellerCats} noWorkerTransferYet=True");
               return;
           }
           log($"INTEGRATED_SHIPMENT_READY order={work.Order} physicalVault={work.Vault} keeper={k} porter={p} noPlayerOrders=True");
       }
       var signal=delivery.Step(w,work.Order,isolation);
       if(CarriedCheckpoint&&ReserveOnly&&signal.Status==LocalPhysicalDelivery.Stage.Porter&&held is {} witness&&
           delivery.Jobs.Single(x=>x.Lease.Order==work.Order) is {} open)
       {
           var actor=w.LastingIds.Find(new(open.Porter));
           if(!w.Characters.TryResolveNext(actor,out var ix)||w.Characters.Cold(ix)?.Inventory is not {} bag){Fail("exact carrier bag absent");return;}
           var cargo=bag.All().Where(x=>x.TagOf(PhysicalReservation.Marker)==work.Tag).ToArray();
           if(cargo.Length==0||cargo.Sum(x=>x.Quantity)!=work.Units||w.Machines.Find(work.Vault)?.Storage?.Items.Count!=0||
              w.Player.Money!=witness.BuyerCats){Fail("unpaid in-hand native checkpoint failed");return;}
           held=witness with {Version=4,OpenJob=open,VariantWitness=Witness(cargo[0])};stage=88;
           log($"WAREHOUSE_PENDING_CHECKPOINT pass=True order={work.Order} physicalCarrier={work.Units} stable={open.Porter} emptyVault=True noDebit=True");
           return;
       }
       if(signal.Status!=lastSignal||w.Tick>=nextRoute)
       {lastSignal=signal.Status;nextRoute=w.Tick+360;log($"INTEGRATED_SHIPMENT_PHASE tick={w.Tick} order={work.Order} step={signal.Status} note={signal.Why} buyerCats={w.Player.Money}");}
       if(signal.Status==LocalPhysicalDelivery.Stage.Paid&&delivery.Jobs.SingleOrDefault(x=>x.Lease.Order==work.Order)?.Receipt is {} receipt)
       {
          bool check=delivery.Step(w,work.Order,isolation).Status==LocalPhysicalDelivery.Stage.Paid&&
                     w.Player.Money==receipt.BuyerAfter&&receipt.BuyerBefore-receipt.BuyerAfter==work.Units*work.UnitPrice;
          if(check&&held is {} old&&delivery.Jobs.SingleOrDefault(x=>x.Lease.Order==work.Order)is {} completed)
              held=old with {Version=3,ClosedJob=completed,OpenJob=null,VariantWitness=null,PreparedFinal=delivery.FinalPrepared};
          if(delivery.FinalPrepared is {} finalPrepared)
            log($"PREPARED_NATIVE_CHECKOUT exactCanonical={finalPrepared.Original.Order==work.Order} logicalTick={finalPrepared.Tick} paid={finalPrepared.Paid is not null} noNewStock=True");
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
    void VerifyPending(World w)
    {
       if(w.Tick<1100)return;
       if(broken||held is not {Version:4,OpenJob:{},VariantWitness:{}} old||old.OpenJob is not {} job)
          {stage=99;log("WAREHOUSE_PENDING_RESUME pass=False no durable exact pending order");return;}
       if(CarriedCheckpoint)
       {
           VerifyCarried(w,old,job);return;
       }
       var l=job.Lease;
       var buyer=w.LastingIds.Find(new(l.Buyer));var seller=w.LastingIds.Find(new(job.Employer));
       if(!w.Characters.TryResolveNext(buyer,out int bi)||w.Characters.Cold(bi) is not {Inventory:{} carried}||
          w.Squads.All.SingleOrDefault(x=>x.Leader==seller&&x.Shop?.Building==l.Counter) is not {} shop||
          w.Buildings.Find(l.Vault) is not {} site||w.ActiveZones?.Contains(site.Zone)!=true||
          w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data is not {} pd)
          {
             if(w.Tick%300<3)log($"WAREHOUSE_PENDING_WAIT tick={w.Tick} buyer={w.Characters.TryResolveNext(buyer,out _)} seller={w.Characters.TryResolveNext(seller,out _)} shop={w.Squads.All.Any(x=>x.Leader==seller&&x.Shop?.Building==l.Counter)} site={w.Buildings.Find(l.Vault)is not null} machine={w.Machines.Find(l.Vault)is not null} active={w.Buildings.Find(l.Vault) is {} loc&&w.ActiveZones?.Contains(loc.Zone)==true}");
             if(w.Tick>6200)Fail("pending native anchors not active");
             return;
          }
       var raw=SaveGame.Load(save);
       if(!raw.Zones.TryGetValue(site.Zone,out var z)||
          z.BuildingList?.Instances.Where(x=>x.Id==site.Id&&x.Target==site.Record).Take(2).ToArray() is not {Length:1} entry)
          {Fail("pending raw native building lookup failed");return;}
       var records=z.File.Records.Where(x=>entry[0].States.Contains(x.StringId)).ToArray();
       string owner=pd.FactionId(site.Owner)??"";
       bool owns=records.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
                   x.Strings.TryGetValue("owner faction ID",out var saved)&&saved==owner&&owner==l.Owner)==1;
       long savedQty=records.Where(x=>x.RecordType==FcsRecordType.InventoryState)
                     .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(x=>x.BaseId==l.Record).Sum(x=>x.Quantity);
       var nativeMachine=w.Machines.Find(l.Vault);
       log($"WAREHOUSE_PENDING_RAW owner={owner} exactOwner={owns} physicalQty={savedQty} expected={l.Units} site={site.Id} complete={site.Complete} destroyed={site.Destroyed} townBuilt={site.TownBuilt} record={site.Record} nativeMachine={nativeMachine is not null} states={string.Join("|",records.Select(x=>x.RecordType))}");
       if(!owns||savedQty!=l.Units||!site.Complete||site.Destroyed)
          {Fail("pending raw physical custody or completed native site absent");return;}
       if(nativeMachine is null && w.SystemOf<ProductionSystem>() is {} prod)
       {
           nativeMachine=prod.Ensure(w,site);
           log($"WAREHOUSE_PENDING_NATIVE_ENSURE machine={nativeMachine is not null} qty={nativeMachine?.Storage?.Items.Sum(x=>x.Quantity)} noManualHydration=True");
       }
       if(nativeMachine is not {Data.IsStorage:true,ShopStock:false,Storage:{} vault})
          {Fail("pending native vault registration still absent or wrong category");return;}
       // Isolated recovery experiment only. Never recover solely from the order count;
       // the actual native saved inventory is the only item source.
       bool attachedFromNative=false;
       if(vault.Items.Count==0&&nativeMachine is not null&&job.Status==LocalPhysicalDelivery.Stage.Reserved&&
          CountRawLayout(rows:records)==1&&pinnedToObservedSave())
       {
           var alias=new TownBuilding(site.Id,site.Record,site.Name,site.Position,0,false,false,[]){Zone=site.Zone};
           var scratch=new Machine{Site=site.Id,Data=nativeMachine.Data,Position=site.Position,Storage=vault.Copy()};
           TownMachineSave.Restorer(raw,pd.Items)(alias,scratch);
           var recovered=scratch.Storage?.Items.ToArray()??[];
           bool known=recovered.Length>0&&recovered.All(x=>x.Record==l.Record&&x.TagOf(PhysicalReservation.Marker)==l.Tag&&
                      Witness(x)==old.VariantWitness)&&recovered.Sum(x=>x.Quantity)==l.Units;
           log($"WAREHOUSE_PENDING_EXACT_NATIVE_RESTORER alias={alias.Key} recovered={recovered.Sum(x=>x.Quantity)} exact={known} fromPhysicalSaveOnly=True");
           if(known&&scratch.Storage is {} prior&&
              ExactCargoTransfer.Try(prior,vault,PhysicalReservation.Marker,l.Tag,l.Units)==ExactCargoTransfer.Result.Moved)
           {attachedFromNative=true;w.Machines.Touch();}
       }
       bool pinnedToObservedSave()=>raw.Zones.ContainsKey(site.Zone)&&old.BuyerGoods==NativeFreightRoute.Units(carried,l.Record)&&
             old.BuyerCats==w.Player.Money&&old.SellerCats==shop.Money;
       static int CountRawLayout(System.Collections.Generic.IEnumerable<global::Meitou.Data.Fcs.FcsRecord> rows)=>
             rows.Count(x=>x.RecordType==FcsRecordType.InventoryState);
       var part=vault.Items.FirstOrDefault(x=>x.TagOf(PhysicalReservation.Marker)==l.Tag);
       log($"WAREHOUSE_PENDING_VARIANT nativeQuantity={vault.Items.Sum(x=>x.Quantity)} tagPresent={part is not null} exactWitness={part is not null&&Witness(part)==old.VariantWitness}");
       if(!owns||savedQty!=l.Units||part is null||Witness(part)!=old.VariantWitness||
           old.BuyerGoods!=NativeFreightRoute.Units(carried,l.Record)||old.BuyerCats!=w.Player.Money||old.SellerCats!=shop.Money)
            {Fail("pending cold custody, exact variant or unpaid wallets did not match");return;}
       var scope=new ManagedEscrow.AllowedScope(l.Vault,l.Owner,save);
       if(!delivery.TryRestorePending(w,job,isolation,scope,part)||delivery.TryRestorePending(w,job,isolation,scope,part))
            {if(attachedFromNative) {vault.Items.Clear();w.Machines.Touch();}
             Fail("exact pending restore or duplicate rejection failed; experimental native attachment rolled back");return;}
       shipment=l;shipmentSeller=job.Employer;added=true;stage=90;
       log($"WAREHOUSE_PENDING_RESUME pass=True order={l.Order} nativeVault={vault.Items.Sum(i=>i.Quantity)} savedVault={savedQty} buyer={w.Player.Money} seller={shop.Money} duplicateRejected=True nativeSavedInventoryAttachment={attachedFromNative} noDebit=True");
    }
    void VerifyCarried(World w,SavedLease old,LocalPhysicalDelivery.Job job)
    {
       if(w.Tick<nextRoute)return;
       nextRoute=w.Tick+120;
       var l=job.Lease;
       if(job.Status!=LocalPhysicalDelivery.Stage.Porter){Fail("not a native carried pending checkpoint");return;}
       var buyer=w.LastingIds.Find(new(l.Buyer));var seller=w.LastingIds.Find(new(job.Employer));
       var porter=w.LastingIds.Find(new(job.Porter));
       if(!w.Characters.TryResolveNext(buyer,out int bi)||w.Characters.Cold(bi) is not {Inventory:{} bag}||
          !w.Characters.TryResolveNext(porter,out int pi)||w.Characters.Cold(pi) is not {Inventory:{} worker}||
          w.Squads.All.SingleOrDefault(x=>x.Leader==seller&&x.Shop?.Building==l.Counter) is not {} shop||
          w.Buildings.Find(l.Vault) is not {} site||w.ActiveZones?.Contains(site.Zone)!=true)
       {if(w.Tick>6200)Fail("native carried actors or order site never active");return;}
       var raw=SaveGame.Load(save);
       if(!raw.Zones.TryGetValue(site.Zone,out var z)||
          z.BuildingList?.Instances.Where(x=>x.Id==site.Id&&x.Target==site.Record).Take(2).ToArray() is not {Length:1} entry)
       {Fail("native saved original escrow anchor missing");return;}
       var records=z.File.Records.Where(x=>entry[0].States.Contains(x.StringId)).ToArray();
       bool diskOwner=records.Count(x=>x.RecordType==FcsRecordType.GamestateBuilding&&
                   x.Strings.TryGetValue("owner faction ID",out var saved)&&saved==l.Owner)==1;
       long rawUnits=records.Where(x=>x.RecordType==FcsRecordType.InventoryState)
                     .SelectMany(x=>SaveInventory.Read(z.File,x)).Sum(x=>(long)x.Quantity);
       var lots=worker.All().Where(x=>x.TagOf(PhysicalReservation.Marker)==l.Tag).ToArray();
       if(!diskOwner||rawUnits!=0||lots.Sum(x=>x.Quantity)!=l.Units||lots.Any(x=>Witness(x)!=old.VariantWitness)||
          old.BuyerGoods!=NativeFreightRoute.Units(bag,l.Record)||old.BuyerCats!=w.Player.Money||old.SellerCats!=shop.Money)
       {Fail($"carried checkpoint is not exact diskOwner={diskOwner} rawVault={rawUnits} nativeLots={lots.Sum(x=>x.Quantity)}");return;}
       if(!delivery.TryRestoreCarried(w,job,lots[0],true))
       {if(w.Tick>6200)Fail("exact native carried claim failed after anchors loaded");return;}
       if(delivery.TryRestoreCarried(w,job,lots[0],true)){Fail("duplicate carried claim unexpectedly accepted");return;}
       if(Environment.GetEnvironmentVariable("BRIDGE_QA_PREPARED_NATIVE")=="1"&&
          !delivery.BindPrepared(w,job,old.VariantWitness!,"registered-shop")){Fail("independent QA prepared-market agreement mismatch");return;}
       shipment=l;shipmentSeller=job.Employer;added=true;stage=90;
       log($"WAREHOUSE_PENDING_RESUME pass=True order={l.Order} nativeCarrier={job.Porter} physicalItems={l.Units} savedVaultEmpty=True priorBalance={w.Player.Money} duplicateRejected=True noHydrationNoDebit=True");
    }
    void Fail(string reason){stage=99;log("QA_NATIVE_REMAINDER_END pass=False "+reason);}
    public void SlowWorld(World w)
    {
        if(stage>=99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(ColdSettled){VerifyClosed(w);return;}
        if(stage==90){Delivery(w);return;}
        if(stage==88)return;
        if(ResumePending){VerifyPending(w);return;}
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
            if(stock<2-have)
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
            long excess=stock-(2-have);
            foreach(var item in PhysicalLots036.Of(w,trade,shop,false,Item,1))
            {
                int qty=(int)Math.Min(excess,item.Lot.Quantity);
                if(qty==0)break;
                if(!InventoryTransfer.TryMove(item.Grid,item.Lot,buffer,qty)){Fail("fixture buffer did not fit excess");return;}
                excess-=qty;
            }
            stock=PhysicalLots036.Of(w,trade,shop,false,Item,1).Sum(x=>(long)x.Lot.Quantity);
            if(excess!=0||stock!=0||Count(depot)!=2){Fail($"fixture stock={stock} warehouse={Count(depot)}");return;}
            // The first real control correctly issued only one when the buyer lacked space. This separate QA fixture
            // physically parks their existing pack items in the independent buffer, never deletes or changes real gear.
            foreach(var item in bag.Items.Where(x=>x.Section=="main"&&x.Contents is null&&x.Quantity>0).ToArray())
                if(!InventoryTransfer.TryMove(bag,item,buffer,item.Quantity)){Fail("QA spare storage cannot hold buyer's previous possessions");return;}
            stage=1;log("QA_NATIVE_REMAINDER_SEEDED physicalShop=0 warehouse=2 excessPreserved=True buyerMainClearedIntoBuffer=True");return;
        }
        if(stage==1)
        {
            if(System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85)return;
            trade.Inputs(w,[new OpenTrade(buyer,seller){Tick=w.Tick}]);stage=2;return;
        }
        if(stage==2)
        {
            if(trade.PublishTrade() is not {} view || view.Trader!=seller||view.Customer!=buyer)return;
            if(view.Stock.Any(i=>i.Record==Item)||capacitySample is not {} variant||
              w.SystemOf<global::Meitou.Simulation.Population.PopulationSystem>()?.Data.FactionId(squad.Faction) is not {} owner)
            {Fail("warehouse-only live scope or actual lot missing");return;}
            _=w.LastingIds.GetOrGive(buyer).Value;
            var licensed=new ManagedBusinessStock.Authority("registered-shop",shopBuilding,owner,[Warehouse],[]);
            if(WarehouseOnlyQuote.Read(w,licensed,variant,2,1,w.Tick+300,true) is not {} initial||
                 !ReadyVault(w,owner,variant)||vault is not {} dedicated){Fail("no authoritative zero-shelf quote or dedicated vault");return;}
            var authorised=licensed with {EscrowSites=[dedicated]};
            // Test setup only: redistribute the same existing combined two-account funds before measurement.
            long shortfall=Math.Max(0,initial.Total-w.Player.Money);
            if(shortfall>0) {
               if(squad.Money<shortfall){Fail("not enough combined existing funds for isolated fixture");return;}
               w.Player.Money+=shortfall;squad.Money-=shortfall;
            }
            long cash=w.Player.Money,sellerCash=squad.Money,buyerGoods=Count(bag),stock=Count(depot);
            warehouseRights=authorised;warehouseVault=dedicated;warehouseCash=w.Player.Money;warehouseSellerCash=squad.Money;
            warehouseBuyerGoods=Count(bag);warehouseStock=Count(depot);
            Volatile.Write(ref warehouseButton,new WarehouseButton(seller,$"Warehouse: 2 / {initial.Total}"));
            stage=23;return;
        }
        if(stage==23)
        {
            if(Volatile.Read(ref warehouseClick)==0)return;
            if(warehouseRights is not {} rights||warehouseVault is not {} dedicated||capacitySample is not {} material||
               WarehouseOnlyQuote.Read(w,rights,material,2,1,w.Tick+300,true) is not {} quote||
               warehouseCheckout.Present(w,quote,1,rights,Warehouse,dedicated,isolation,true) is not {} livePrompt)
               {Fail("real warehouse row click did not resolve authoritative quote");return;}
            Volatile.Write(ref warehouseModal,livePrompt);
            stage=24;return;
        }
        if(stage==24)
        {
            int reply=Volatile.Read(ref warehouseAnswer);
            if(reply==0)return;
            if(warehouseRights is not {} rights||warehouseVault is not {} dedicated||Volatile.Read(ref warehouseModal) is not {} modal)
                {Fail("missing real warehouse consent generation");return;}
            bool yes=reply==1;
            var physical=warehouseCheckout.Answer(w,modal.PromptId,1,yes,rights,isolation,reservation,true);
            var repeat=warehouseCheckout.Answer(w,modal.PromptId,1,true,rights,isolation,reservation,true);
            var protectedGrid=w.Machines.Find(dedicated)?.Storage;
            Volatile.Write(ref warehouseModal,null);Volatile.Write(ref warehouseButton,null);
            bool beforePay=w.Player.Money==warehouseCash&&squad.Money==warehouseSellerCash&&Count(bag)==warehouseBuyerGoods;
            if(!yes) {
                bool pass=answerNo&&beforePay&&Count(depot)==warehouseStock&&physical is null&&repeat is null&&protectedGrid?.Items.Count==0;
                stage=99;log($"WAREHOUSE_ONLY_HELD pass={pass} realUiYes=False noReservation=True moneyUnchanged={beforePay}");return;
            }
            if(answerNo||physical is not {} lease||repeat is not null||protectedGrid is null||
               protectedGrid.Items.Where(i=>i.TagOf(PhysicalReservation.Marker)==lease.Tag).Sum(i=>i.Quantity)!=2||
               Count(depot)!=0||!beforePay||trade.PublishTrade()?.Stock.Any(x=>x.Record==Item)!=false)
            {Fail("real warehouse confirmation before-pay or immutable custody failure");return;}
            shipment=lease;shipmentSeller=currentSeller;
            held=new SavedLease(3,lease.Order.ToString("D"),currentSeller,lease.Buyer,2,warehouseCash,warehouseSellerCash,warehouseBuyerGoods,lease.UnitPrice,lease.Counter,Item);
            log($"WAREHOUSE_ONLY_HELD pass=True realDepot={warehouseStock}->0 vault=2 buyer={warehouseCash} seller={warehouseSellerCash} duplicateNoMutation=True noUpfrontDebit=True noNativeStockRow=True realUiYes=True");
            stage=90;return;
        }
    }
}
