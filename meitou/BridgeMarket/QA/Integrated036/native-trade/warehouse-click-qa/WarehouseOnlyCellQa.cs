using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;
// A single, display-only warehouse cell in the real trade grid, never in Shop.Window.
internal sealed class WarehouseOnlyCellQa(Action<string> log,string save,ulong traderStable):ITickSystem
{
    const string Item="1914-gamedata.base", Backup="1-zone18.35-INGAME", Warehouse="2-zone18.35-INGAME";
    const BindingFlags Internal = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
    sealed record VirtualCell(CharacterId Trader,TradeView Native,int Width,int Height,string Record,string Material,string Colour,float? Charge,bool Rotated);
    static VirtualCell? published;
    static FieldInfo? shownTrader,playerField;
    static PropertyInfo? nativeCells;
    static MethodInfo? addNativeCell;
    enum Phase { Waiting, Armed, Pressed, Offered, Shown, Yes, No, Invalid, Accepted }
    static readonly object gate=new();
    static int openSerial;
    static Phase phase;
    static object? shownModal;
    static PropertyInfo? popup,frontendProp;
    static FieldInfo? popupField,frontendField;
    static object? Front(object player)=>frontendProp?.GetValue(player)??frontendField?.GetValue(player);
    static object? Popup(object front)=>popup?.GetValue(front)??popupField?.GetValue(front);
    static FieldInfo? closeSent;
    static MethodInfo? confirm,menuPause;
    static int visible,diagnosed;

    static Phase State(){lock(gate)return openSerial==1?phase:Phase.Invalid;}
    static bool Move(Phase from,Phase to){lock(gate){if(openSerial!=1||phase!=from)return false;phase=to;return true;}}
    static void Invalidate(){lock(gate){if(phase is not (Phase.Accepted or Phase.No))phase=Phase.Invalid;}}
    static void Opened(){lock(gate){if(++openSerial!=1)phase=Phase.Invalid;}}
    static void Synced(object __instance)
    {
        if(Volatile.Read(ref openSerial)==1 && (closeSent?.GetValue(__instance) is true ||
            shownTrader?.GetValue(__instance) is CharacterId id&&id==CharacterId.None))Invalidate();
    }
    static bool Press(string __0, UiControl __1, ref bool __result)
    {
        if(__0!="trader" || __1.Name!="leb-warehouse-preview" ||
           !__1.Properties.TryGetValue("LebWarehousePreview",out var token))return true;
        __result=true; // Never dispatch a preview to the native item lift or purse.
        if(token=="1" && Volatile.Read(ref published) is not null) Move(Phase.Armed,Phase.Pressed);
        return false;
    }
    static Action<string>? trace;
    int stage,diagSim;
    long nextDiag=180;
    long buyerCash,sellerCash;
    long playerUnits;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_WAREHOUSE_CELL_QA_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) )return;
        if(!ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_WAREHOUSE_CELL_QA_SELLER"),out var seller) &&
           Environment.GetEnvironmentVariable("BRIDGE_WAREHOUSE_CELL_QA_EXACT_RIBS")!="1")return;
        var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows",false);
        var target=ui?.GetMethod("AddTraderContent",Internal,null,[typeof(List<UiControl>)],null);
        shownTrader=ui?.GetField("ShownTrader",Internal);
        playerField=ui?.GetFields(Internal).SingleOrDefault(f=>f.FieldType.Name=="PlayerInterface");
        nativeCells=playerField?.FieldType.GetProperty("ItemCells",Internal);
        var cellType=nativeCells?.PropertyType;
        var signatures=new[]{"List`1","String","UiRect","String","String","String","Int32","ItemTip","String","Int32","Nullable`1","Boolean","Nullable`1","String","Boolean","Boolean","String","Boolean"};
        addNativeCell=cellType?.GetMethods(Internal).SingleOrDefault(m=>m.Name=="AddItemCell"&&
            m.GetParameters().Select(p=>p.ParameterType.Name).SequenceEqual(signatures));
        var inv=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.InventoryWindows",false);
        var lift=inv?.GetMethod("LiftAt",Internal,null,[typeof(string),typeof(UiControl),typeof(Vector2)],null);
        var opens=ui?.GetMethod("OpenTradeWindows",Internal,null,[typeof(CharacterId)],null);
        var sync=ui?.GetMethod("SyncTradeScreens",Internal,null,Type.EmptyTypes,null);
        closeSent=ui?.GetField("_tradeCloseSent",Internal);
        var pType=playerField?.FieldType;
        frontendProp=pType?.GetProperty("Frontend",Internal);
        frontendField=pType?.GetField("Frontend",Internal);
        var frontType=frontendProp?.PropertyType??frontendField?.FieldType;
        popup=frontType?.GetProperty("PendingConfirmation",Internal);
        popupField=frontType?.GetField("PendingConfirmation",Internal);
        confirm=pType?.GetMethod("Confirm",Internal,null,[typeof(string),typeof(string),typeof(Action),typeof(string),typeof(ValueTuple<string,Action>?),typeof(string),typeof(bool)],null);
        menuPause=pType?.GetMethod("UpdateMenuPause",Internal,null,Type.EmptyTypes,null);
        if(lift?.ReturnType!=typeof(bool)||opens?.ReturnType!=typeof(void)||sync?.ReturnType!=typeof(void)||
           closeSent?.FieldType!=typeof(bool)||(popup is null&&popupField is null)||confirm?.ReturnType!=typeof(void)||menuPause?.ReturnType!=typeof(void)||
           shownTrader?.FieldType!=typeof(CharacterId)||target?.ReturnType!=typeof(void)||addNativeCell?.ReturnType!=typeof(void))
        {c.LogError("QA_WAREHOUSE_CELL unsupported HUD signature; left vanilla intact");return;}
        trace=c.Log;
        HarmonyMethod Hook(string n)=>new(typeof(WarehouseOnlyCellQa).GetMethod(n,BindingFlags.Static|BindingFlags.NonPublic)!);
        c.Harmony.Patch(lift,prefix:Hook(nameof(Press)));
        c.Harmony.Patch(opens,postfix:Hook(nameof(Opened)));
        c.Harmony.Patch(sync,postfix:Hook(nameof(Synced)));
        c.Harmony.Patch(target,postfix:new HarmonyMethod(typeof(WarehouseOnlyCellQa).GetMethod(nameof(AfterNativeStock),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.AddSystem("native-warehouse-only-cell-qa",_=>new WarehouseOnlyCellQa(c.Log,p,seller),SystemAnchor.End);
    }

    static void AfterNativeStock(object __instance,List<UiControl> __0)
    {
        try
        {
            if(Volatile.Read(ref published) is not {} v || shownTrader?.GetValue(__instance) is not CharacterId who || who!=v.Trader ||
               playerField?.GetValue(__instance) is not {} player || nativeCells?.GetValue(player) is not {} cells || Front(player) is not {} front)return;
            if(State()==Phase.Shown && !ReferenceEquals(Popup(front),shownModal))
                Move(Phase.Shown,Phase.No);
            if(State()==Phase.Offered && Popup(front) is null && Move(Phase.Offered,Phase.Shown))
            {
                confirm!.Invoke(player,["Warehouse order","Order 1 from warehouse?",
                    (Action)(()=>Move(Phase.Shown,Phase.Yes)),"Yes",null,"No",false]);
                shownModal=Popup(front);
                if(shownModal is null)Invalidate();
                else { menuPause!.Invoke(player,null); trace?.Invoke("QA_WAREHOUSE_CLICK confirmationShown=True"); }
            }
            Move(Phase.Waiting,Phase.Armed);
            var grid=__0.FirstOrDefault(c=>c.Name=="backpack_content")??__0.FirstOrDefault(c=>c.Name=="main")??
                __0.Where(c=>c.Skin.Contains("InventorySlot",StringComparison.Ordinal)).OrderByDescending(c=>c.Bounds.Width*c.Bounds.Height).FirstOrDefault();
            if(grid is null){if(Interlocked.Exchange(ref diagnosed,1)==0)trace?.Invoke("QA_WAREHOUSE_GRID_MISSING "+string.Join(",",__0.Select(c=>c.Name).Take(45)));return;}
            int width=v.Native.StockWidth,height=v.Native.StockHeight;
            if(width<=0||height<=0||width>64||height>512||v.Width<=0||v.Height<=0)return;
            float dx=grid.Bounds.Width/width,dy=grid.Bounds.Height/height;
            if(Interlocked.Exchange(ref diagnosed,1)==0)
                trace?.Invoke($"QA_WAREHOUSE_GRID grid={grid.Name} native={width}x{height} item={v.Width}x{v.Height} visibleStock={v.Native.Stock.Count}");
            for(int y=0;y<=Math.Min(63,height-v.Height);y++)
            for(int x=0;x<=width-v.Width;x++)
            {
                if(v.Native.Stock.Any(a=>a.X<x+v.Width&&a.X+a.Width>x&&a.Y<y+v.Height&&a.Y+a.Height>y))continue;
                var area=new UiRect(grid.Bounds.X+x*dx,grid.Bounds.Y+y*dy,v.Width*dx,v.Height*dy);
                var ink=__0.FirstOrDefault(c=>c.Name=="datapanel-label-0");
                addNativeCell!.Invoke(cells,[__0,"leb-warehouse-preview",area,v.Record,v.Material,"Water (warehouse)",1,
                    null,"LebWarehousePreview",1,grid.Clip,State()==Phase.Armed,v.Charge,v.Colour,v.Rotated,false,"",false]);
                if(ink is not null)
                    __0.Add(ink with{Name="leb-warehouse-preview-label",Bounds=new(area.X,area.Y+area.Height-13,area.Width,13),
                        Caption="WAREHOUSE 1",Action="",Pickable=false,Clip=grid.Clip});
                if(Interlocked.Exchange(ref visible,1)==0)trace?.Invoke(FormattableString.Invariant($"QA_WAREHOUSE_CLICK_POINT x={area.X+area.Width/2} y={area.Y+area.Height/2}"));
                return;
            }
        }
        catch(Exception ex) when(ex is TargetInvocationException or ArgumentException or InvalidOperationException)
        {if(Interlocked.Exchange(ref visible,99)!=99)trace?.Invoke("QA_WAREHOUSE_CELL_END pass=False "+ex.GetBaseException().Message);}
    }
    void Fail(string reason){stage=99;log("QA_WAREHOUSE_CELL_END pass=False "+reason);}
    public void SlowWorld(World w)
    {
        if(stage>=99 || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase))return;
        if(w.SystemOf<TradeSystem>() is not {} trade)return;
        if(diagSim++==0)log("QA_WAREHOUSE_CLICK anchored save; checking exact fixture actor and warehouse");
        var seller=traderStable!=0?w.LastingIds.Find(new LastingId(traderStable)):
            new CharacterId(14,0); // Fixed actor slot only in this exact disposable Squin fixture.
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        bool diagnostic=w.Tick>=nextDiag;
        if(diagnostic)nextDiag=w.Tick+600;
        void Note(string reason){if(diagnostic)log("QA_WAREHOUSE_CLICK_WAIT "+reason);}
        if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true})
        {Note("selected buyer unresolved");if(stage>=3)Invalidate();return;}
        if(!w.Characters.TryResolveNext(seller,out var m)||!w.Characters.IsAlive(seller))
        {Note($"seller missing {seller}");if(stage>=3)Invalidate();return;}
        if(w.Squads.All.SingleOrDefault(x=>x.Leader==seller) is not {} squad || squad.Shop is not {} shop)
        {Note($"engine shop unavailable for looked-up leader {seller}");if(stage>=3)Invalidate();return;}
        if(squad.Faction!=23 || squad.TemplateId!="51483-rebirth.mod")
        {Note($"different shop scope faction={squad.Faction} template={squad.TemplateId} home={squad.HomeBuilding?.Key} shop={shop.Building}");if(stage>=3)Invalidate();return;}
        if(w.Machines.Find(Warehouse) is not {Storage:{} depot})
        {Note("warehouse machine unresolved");if(stage>=3)Invalidate();return;}
        long Count(Inventory g)=>NativeFreightRoute.Units(g,Item);
        if(stage==0)
        {
            if(w.Machines.Find(Backup) is not {Storage:{} buffer} || Count(depot)!=1){Note($"backup missing or unready warehouse units={Count(depot)}");return;}
            var grids=shop.Containers.Select(i=>w.Fixtures.Find(i)?.Contents).ToArray();
            if(grids.Length==0 || grids.Any(g=>g is null || ReferenceEquals(g,shop.Stock)) ||
               grids.Distinct(ReferenceEqualityComparer.Instance).Count()!=grids.Length ||
               trade.PublishTrade() is not null || w.Players.Seats[0].Held is not null)
            {Note($"native physical containers not ready: {grids.Count(g=>g is not null)}/{grids.Length}");return;}
            long counter=grids.Sum(g=>Count(g!));
            if(counter>0)
            {
                var offers=PhysicalLots036.Of(w,trade,shop,squad.HomeInteriorShown,Item,1);
                if(offers.Sum(x=>(long)x.Lot.Quantity)!=counter){Note($"native water physical={counter}, transition is not safe");return;}
                foreach(var item in offers)
                    if(!InventoryTransfer.TryMove(item.Grid,item.Lot,buffer,item.Lot.Quantity))
                    {Fail("test buffer could not hold native water");return;}
            }
            if(grids.Sum(g=>Count(g!))!=0){Fail("test shop is not empty of water");return;}
            log($"QA_WAREHOUSE_CELL_SEED shelf=0 warehouse=1 initialShelf={counter} containers={grids.Length} noSyntheticItem=True");
            stage=1;return;
        }
        if(stage==1)
        {
            if(System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85){Note("buyer outside fixture reach");return;}
            trade.Inputs(w,[new OpenTrade(buyer,seller){Tick=w.Tick}]);stage=2;return;
        }
        if(trade.PublishTrade() is not {} view || view.Trader!=seller||view.Customer!=buyer)
        {if(stage>=3)Invalidate(); return;}
        if(view.Stock.Any(a=>a.Record==Item) || Count(depot)!=1){Fail("native stock changed or virtual lot leaked into checkout");return;}
        var actual=depot.Items.Single(a=>a.Record==Item&&a.Quantity==1);
        if(w.Characters.Cold(b)?.Inventory is not {} buyerInventory){Invalidate();return;}
        if(Volatile.Read(ref published) is not {} original)
        {
            buyerCash=w.Player.Money; sellerCash=squad.Money; playerUnits=Count(buyerInventory);
            Volatile.Write(ref published,new(seller,view,actual.Width,actual.Height,actual.Record,actual.MaterialId,actual.ColourId,actual.ChargeFraction,actual.Rotated));
        }
        else if(original.Native.Customer!=view.Customer || original.Record!=actual.Record || original.Material!=actual.MaterialId ||
                original.Colour!=actual.ColourId || original.Charge!=actual.ChargeFraction || original.Rotated!=actual.Rotated)
        {Invalidate();return;}
        if(State() is Phase.Pressed or Phase.Yes or Phase.No)
        {
            if(w.Players.Seats[0].Held is not null || buyerCash!=w.Player.Money ||
               sellerCash!=squad.Money || playerUnits!=Count(buyerInventory) ||
               System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85)
            {Invalidate();return;}
            if(Move(Phase.Pressed,Phase.Offered))return;
            if(Move(Phase.Yes,Phase.Accepted))
            {stage=99;log("QA_WAREHOUSE_CLICK_END yes=True intents=1 paid=0 moved=0 nativeRows=0 warehouse=1");return;}
            if(State()==Phase.No)
            {stage=99;log("QA_WAREHOUSE_CLICK_END yes=False intents=0 paid=0 moved=0 nativeRows=0 warehouse=1");return;}
        }
        if(stage==2&&Volatile.Read(ref visible)==1)
        {stage=3;log("QA_WAREHOUSE_CELL_END render=True shelf=0 warehouse=1 separateUiCell=True nativeCheckoutHasNoWater=True");}
    }
}
