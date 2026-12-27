using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation.Trading;

namespace LebQa.NativeWarehouseRuntime052;

// The adapter source is compiled unchanged into this QA-only package.
// This driver uses snapshots and console commands only. No simulation commands or effects.
public sealed class RuntimeProbe : IMod
{
    const string Badge = "leb052-warehouse-offer";
    const string Tag = "Leb052WarehouseOffer";
    const string Qa = "LEB-052-NATIVE-TRADE-UI-QA";
    static NativeWarehouseUi052.Offer? offer;
    static long revision;
    static long observedClicks;
    static long observedPaints;
    static string? startStock, render;
    static int accepted;

    public void Initialize(ModContext ctx)
    {
        if (Environment.GetEnvironmentVariable("LEB052_ENABLE_UI_QA") != Qa) return;
        var asm = typeof(ModContext).Assembly;
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        var tradeWindows = asm.GetType("Meitou.Game.Ui.TradeWindows");
        var inventory = asm.GetType("Meitou.Game.Ui.InventoryWindows");
        var paint = tradeWindows?.GetMethod("AddTraderContent", flags, null, [typeof(List<UiControl>)], null);
        var lift = inventory?.GetMethod("LiftAt", flags, null, [typeof(string), typeof(UiControl), typeof(Vector2)], null);
        if (paint?.ReturnType != typeof(void) || lift?.ReturnType != typeof(bool) || !NativeWarehouseUi052.Install(ctx))
        {
            ctx.LogError("LEB UI QA: exact engine signatures unavailable.");
            return;
        }
        var harmony = new Harmony("leb.052.qa.native-warehouse-runtime");
        void Add(MethodInfo original, string method)
        {
            var hook = new HarmonyMethod(typeof(RuntimeProbe).GetMethod(method, BindingFlags.NonPublic | BindingFlags.Static)!)
            { priority = Priority.Last, after = ["leb.052.native-warehouse-ui"] };
            harmony.Patch(original, postfix: hook);
        }
        try
        {
            Add(paint, nameof(OnPaint));
            Add(lift, nameof(OnLift));
        }
        catch (Exception ex)
        {
            harmony.Unpatch(paint, HarmonyPatchType.All, harmony.Id);
            harmony.Unpatch(lift, HarmonyPatchType.All, harmony.Id);
            ctx.LogError("LEB UI QA: observation hooks failed: " + ex.GetType().Name);
            return; // Adapter installed, but no offer or console commands were published.
        }
        ctx.AddConsoleCommand("lebuiqa-arm", "lebuiqa-arm", "Arm test-only badge for the current real trader.", cmd =>
        {
            if (cmd.Arguments.Count != 0 || cmd.Snapshot.Trade is not { } trade || !trade.Stock.Any())
                return "Open a native trade window with a stocked NPC seller first.";
            var a = new NativeWarehouseUi052.Offer(trade.Customer, trade.Trader, NativeWarehouseUi052.Epoch,
                Interlocked.Increment(ref revision), Guid.NewGuid(), "QA ONLY", 2);
            startStock = Stock(trade);
            accepted = 0;
            Interlocked.Exchange(ref observedClicks, 0);
            Interlocked.Exchange(ref observedPaints, 0);
            Volatile.Write(ref render, null);
            Volatile.Write(ref offer, a);
            NativeWarehouseUi052.Publish(a);
            var msg = $"ARM seller={trade.TraderName} [{trade.Trader}]; buyer={trade.Customer}; rows={trade.Stock.Count()}; rev={a.Revision}; epoch={a.Epoch}";
            ctx.Log(msg);
            return msg;
        });
        ctx.AddConsoleCommand("lebuiqa-check", "lebuiqa-check", "Read/reset one pending QA intent; does not execute any deal.", cmd =>
        {
            if (cmd.Arguments.Count != 0 || Volatile.Read(ref offer) is not { } a) return "Arm the probe first.";
            var trade = cmd.Snapshot.Trade;
            bool same = trade is not null && trade.Customer == a.Buyer && trade.Trader == a.Seller &&
                NativeWarehouseUi052.Epoch == a.Epoch;
            bool received = same && NativeWarehouseUi052.TakePick(a)?.Displayed == a;
            if (received) accepted++;
            var msg = $"CHECK same={same}; received={received}; accepted={accepted}; raw={Interlocked.Read(ref observedClicks)}; "
                + $"builds={Interlocked.Read(ref observedPaints)}; native-stock-and-money-same={trade is not null && Stock(trade) == startStock}; "
                + $"last-frame={Volatile.Read(ref render) ?? "none"}";
            ctx.Log(msg);
            return msg;
        });
        ctx.AddConsoleCommand("lebuiqa-stop", "lebuiqa-stop", "Withdraw test badge.", _ =>
        {
            Volatile.Write(ref offer, null);
            NativeWarehouseUi052.Publish(null);
            return "QA offer withdrawn.";
        });
        ctx.Log("LEB UI QA: enabled read-only test for exact trader window.");
    }

    static string Stock(TradeView t) => System.Text.Json.JsonSerializer.Serialize(new
    {
        t.ShopMoney, t.PlayerMoney, Rows = t.Stock.Select(s => new
        {
            s.Index, s.Record, s.Material, s.Quantity, s.X, s.Y, s.Rotated, s.UnitPrice, s.Charge
        }).ToArray()
    });

    static string Stamp(NativeWarehouseUi052.Offer a) => FormattableString.Invariant($"{a.Epoch}|{a.Revision}|{a.Token:N}");
    static bool IsOwn(UiControl c, string stamp) => c.Name == Badge &&
        c.Properties.TryGetValue(Tag, out var raw) && raw == stamp && !c.Properties.ContainsKey("TradeItem");

    static void OnPaint(List<UiControl> __0)
    {
        if (Volatile.Read(ref offer) is not { } a || a.Epoch != NativeWarehouseUi052.Epoch) return;
        string stamp = Stamp(a);
        var control = __0.FirstOrDefault(c => IsOwn(c, stamp));
        if (control is not null)
        {
            Interlocked.Increment(ref observedPaints);
            Volatile.Write(ref render, $"badge {control.Bounds}, enabled={control.Enabled}, pickable={control.Pickable}");
        }
        else
        {
            var money = __0.FirstOrDefault(c => c.Name == "datapanel");
            var arrange = __0.FirstOrDefault(c => c.Name == "ArrangeButton");
            Volatile.Write(ref render, $"no badge; money={money?.Bounds}; arrange={arrange?.Bounds}; safe={NativeWarehouseUi052.Available(__0)}");
        }
    }

    static void OnLift(string __0, UiControl __1, bool __result)
    {
        if (__0 == "trader" && __result && Volatile.Read(ref offer) is { } a && a.Epoch == NativeWarehouseUi052.Epoch
            && IsOwn(__1, Stamp(a))) Interlocked.Increment(ref observedClicks);
    }
}
