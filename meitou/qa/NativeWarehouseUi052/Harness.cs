using System;
using System.Collections.Generic;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;
using LivingEconomyBridge.Meitou;

static class Harness
{
    static int checks;
    static void Check(bool yes, string label)
    {
        if (!yes) throw new Exception(label);
        checks++;
        Console.WriteLine("PASS " + label);
    }

    static UiControl Cell(string name, UiRect bounds, bool click = false, string caption = "",
        UiRect? clip = null, bool item = false) => new(name, "TextBox", bounds, caption, "", "", true,
        item ? new Dictionary<string, string>{["TradeItem"]="9"} : new Dictionary<string, string>(),
        new Vector4(0,0,0,1), Pickable:click, Clip:clip);

    static int Main()
    {
        var native = new List<UiControl>
        {
            Cell("datapanel",new(5,20,45,20)),
            Cell("ArrangeButton",new(220,20,75,20),true,clip:new(0,0,300,120)),
            Cell("native-stock",new(0,45,260,50),true,item:true)
        };
        var baseline=native.ToArray();
        Check(NativeWarehouseUi052.Available(native) is { } area && area.Y==20 && area.X>50,
            "reserved trader header; existing grid not used");
        Check(native.ToArray().AsSpan().SequenceEqual(baseline),"geometry leaves native controls untouched");
        native.Add(Cell("foreign-addon",new(80,21,30,18),true));
        Check(NativeWarehouseUi052.Available(native) is null,"foreign hit target wins");
        native.RemoveAt(3); native.Add(Cell("foreign-label",new(78,20,40,20),caption:"Other mod"));
        Check(NativeWarehouseUi052.Available(native) is null,"foreign visible caption wins");
        native.RemoveAt(3); native.Add(Cell("restock-box",new(60,20,105,20)));
        Check(NativeWarehouseUi052.Available(native) is null,"native restock padding wins");
        native.RemoveAt(3); native[1]=Cell("ArrangeButton",new(120,20,65,20),true);
        Check(NativeWarehouseUi052.Available(native) is null,"narrow trader window omitted");
        native[1]=Cell("ArrangeButton",new(220,20,75,20),true,clip:new(90,0,220,110));
        Check(NativeWarehouseUi052.Available(native) is null,"clipped header omitted");
        native[1]=Cell("ArrangeButton",new(float.NaN,20,75,20),true);
        Check(NativeWarehouseUi052.Available(native) is null,"invalid geometry omitted");
        Check(NativeWarehouseUi052.Available(new List<UiControl>()) is null,"absent trader anchors omitted");
        var assembly=typeof(ModContext).Assembly;
        const BindingFlags any = BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        var ui=assembly.GetType("Meitou.Game.Ui.TradeWindows", true)!;
        var bridgeField=Array.Find(ui.GetFields(any),x=>x.FieldType.Name=="PlayerInterface")!;
        var uiSession=bridgeField.FieldType.GetProperty("Session",any)!;
        var snapshot=uiSession.PropertyType.GetProperty("CurrentSnapshot",any)!;
        Check(snapshot.PropertyType.GetProperty("Trade",any)?.PropertyType==typeof(TradeView),"native snapshot trade getter exact");
        var inventory=assembly.GetType("Meitou.Game.Ui.InventoryWindows",true)!;
        Check(inventory.GetMethod("LiftAt",any,null,[typeof(string),typeof(UiControl),typeof(Vector2)],null)?.ReturnType==typeof(bool),"native LiftAt signature exact");
        var sw=typeof(TradeSystem).Assembly.GetType("Meitou.Simulation.Trading.TradeWindow",true)!;
        Check(typeof(TradeSystem).GetMethod("Open",any,null,[typeof(World),sw,typeof(int)],null)?.ReturnType==typeof(void)
            && sw.GetMethod("Close",any,null,Type.EmptyTypes,null)?.ReturnType==typeof(void),"native open/close signatures exact");
        Check(ui.GetField("ShownTrader",any)?.FieldType==typeof(CharacterId) && ui.GetMethod("AddTraderContent",any,null,[typeof(List<UiControl>)],null)?.ReturnType==typeof(void),"trader owner and renderer exact");
        var bridge = typeof(NativeWarehouseUi052);
        static void Set(Type type, string key, object? value) =>
            type.GetField(key, BindingFlags.NonPublic|BindingFlags.Static)!.SetValue(null,value);
        static bool Click(Type type, string screen, UiControl picked) =>
            !(bool)type.GetMethod("Lift",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,[screen,picked,false])!;
        Set(bridge,"installed",true);
        var a = new NativeWarehouseUi052.Offer(new CharacterId(101,1),new CharacterId(102,1),
            NativeWarehouseUi052.Epoch,1,Guid.NewGuid(),"Bandage",2);
        NativeWarehouseUi052.Publish(a);
        Set(bridge,"drawn",a);
        var hit = Cell("leb052-warehouse-offer",new(55,20,155,20),true);
        var props = (Dictionary<string,string>)hit.Properties;
        props["Leb052WarehouseOffer"] = FormattableString.Invariant($"{a.Epoch}|{a.Revision}|{a.Token:N}");
        Check(!Click(bridge,"trade-other",hit),"unrelated screen input untouched");
        props["TradeItem"]="2";
        Check(!Click(bridge,"trader",hit),"native item input untouched even if marked");
        props.Remove("TradeItem");
        Check(Click(bridge,"trader",hit),"own offer consumed without a native lift");
        Check(NativeWarehouseUi052.TakePick(a)?.Displayed==a,"same authoritative offer accepts one intent");
        Check(Click(bridge,"trader",hit) && NativeWarehouseUi052.TakePick(a) is null,"duplicate same offer ignored");
        var revised=a with{ Revision=2, Token=Guid.NewGuid() };
        NativeWarehouseUi052.Publish(revised);
        Check(Click(bridge,"trader",hit) && NativeWarehouseUi052.TakePick(revised) is null,"stale revision ignored");
        Set(bridge,"drawn",revised);
        props["Leb052WarehouseOffer"] = FormattableString.Invariant($"{revised.Epoch}|{revised.Revision}|{revised.Token:N}");
        Check(Click(bridge,"trader",hit),"revised offer captures a click");
        bridge.GetMethod("ClearWindow",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,null);
        Check(NativeWarehouseUi052.Epoch!=revised.Epoch && NativeWarehouseUi052.TakePick(revised) is null,
            "closing window discards pending intent");
        Console.WriteLine($"{checks} checks");
        return 0;
    }
}
