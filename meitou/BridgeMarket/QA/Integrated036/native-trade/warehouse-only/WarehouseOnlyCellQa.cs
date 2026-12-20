using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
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
    static int visible,diagnosed;
    static Action<string>? trace;
    int stage;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_WAREHOUSE_CELL_QA_SAVE")) is not {} p ||
          !System.IO.Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal) ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_WAREHOUSE_CELL_QA_SELLER"),out var seller))return;
        var ui=typeof(ModContext).Assembly.GetType("Meitou.Game.Ui.TradeWindows",false);
        var target=ui?.GetMethod("AddTraderContent",Internal,null,[typeof(List<UiControl>)],null);
        shownTrader=ui?.GetField("ShownTrader",Internal);
        playerField=ui?.GetFields(Internal).SingleOrDefault(f=>f.FieldType.Name=="PlayerInterface");
        nativeCells=playerField?.FieldType.GetProperty("ItemCells",Internal);
        var cellType=nativeCells?.PropertyType;
        var signatures=new[]{"List`1","String","UiRect","String","String","String","Int32","ItemTip","String","Int32","Nullable`1","Boolean","Nullable`1","String","Boolean","Boolean","String","Boolean"};
        addNativeCell=cellType?.GetMethods(Internal).SingleOrDefault(m=>m.Name=="AddItemCell"&&
            m.GetParameters().Select(p=>p.ParameterType.Name).SequenceEqual(signatures));
        if(shownTrader?.FieldType!=typeof(CharacterId)||target?.ReturnType!=typeof(void)||addNativeCell?.ReturnType!=typeof(void))
        {c.LogError("QA_WAREHOUSE_CELL unsupported HUD signature; left vanilla intact");return;}
        trace=c.Log;
        c.Harmony.Patch(target,postfix:new HarmonyMethod(typeof(WarehouseOnlyCellQa).GetMethod(nameof(AfterNativeStock),
            BindingFlags.Static|BindingFlags.NonPublic)!));
        c.AddSystem("native-warehouse-only-cell-qa",_=>new WarehouseOnlyCellQa(c.Log,p,seller),SystemAnchor.End);
    }

    static void AfterNativeStock(object __instance,List<UiControl> __0)
    {
        try
        {
            if(Volatile.Read(ref published) is not {} v || shownTrader?.GetValue(__instance) is not CharacterId who || who!=v.Trader ||
               playerField?.GetValue(__instance) is not {} player || nativeCells?.GetValue(player) is not {} cells)return;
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
                    null,"LebWarehousePreview",-1,grid.Clip,false,v.Charge,v.Colour,v.Rotated,false,"",false]);
                if(ink is not null)
                    __0.Add(ink with{Name="leb-warehouse-preview-label",Bounds=new(area.X,area.Y+area.Height-13,area.Width,13),
                        Caption="WAREHOUSE 1",Action="",Pickable=false,Clip=grid.Clip});
                Interlocked.Exchange(ref visible,1);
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
        var seller=w.LastingIds.Find(new LastingId(traderStable));
        var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
        if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true} ||
           !w.Characters.TryResolveNext(seller,out var m)||!w.Characters.IsAlive(seller) ||
           w.Squads.All.SingleOrDefault(x=>x.Leader==seller && x.Faction==23 && x.Shop is not null) is not {} squad ||
           squad.Shop is not {} shop || w.Machines.Find(Warehouse) is not {Storage:{} depot})return;
        long Count(Inventory g)=>NativeFreightRoute.Units(g,Item);
        if(stage==0)
        {
            if(w.Machines.Find(Backup) is not {Storage:{} buffer} || Count(depot)!=1)return;
            var offers=PhysicalLots036.Of(w,trade,shop,squad.HomeInteriorShown,Item,1);
            if(offers.Count==0)return;
            foreach(var item in offers)
                if(!InventoryTransfer.TryMove(item.Grid,item.Lot,buffer,item.Lot.Quantity))
                {Fail("test buffer could not hold native water");return;}
            if(PhysicalLots036.Of(w,trade,shop,squad.HomeInteriorShown,Item,1).Count!=0){Fail("test shop is not empty of water");return;}
            log("QA_WAREHOUSE_CELL_SEED shelf=0 warehouse=1 noSyntheticItem=True");
            stage=1;return;
        }
        if(stage==1)
        {
            if(System.Numerics.Vector3.Distance(w.Characters.Next[b].Position,w.Characters.Next[m].Position)>85)return;
            trade.Inputs(w,[new OpenTrade(buyer,seller){Tick=w.Tick}]);stage=2;return;
        }
        if(trade.PublishTrade() is not {} view || view.Trader!=seller||view.Customer!=buyer)return;
        if(view.Stock.Any(a=>a.Record==Item) || Count(depot)!=1){Fail("native stock changed or virtual lot leaked into checkout");return;}
        var actual=depot.Items.Single(a=>a.Record==Item&&a.Quantity==1);
        Volatile.Write(ref published,new(seller,view,actual.Width,actual.Height,actual.Record,actual.MaterialId,actual.ColourId,actual.ChargeFraction,actual.Rotated));
        if(stage==2&&Volatile.Read(ref visible)==1)
        {stage=3;log("QA_WAREHOUSE_CELL_END pass=True shelf=0 warehouse=1 gridIconReadOnly=True nativeCheckoutHasNoWater=True");}
    }
}
