using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Meitou.Data.Ui;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// A detached warehouse control: never a TradeItem, never an inventory/price mutation.
// The caller supplies authoritative, reserved-stock-excluding units for exactly one variant,
// and resolves the captured intent against that same source on the serial world thread.
internal static class NativeWarehouseUi052
{
    internal sealed record Offer(CharacterId Buyer, CharacterId Seller, long Epoch, long Revision,
        Guid Token, string Caption, int WarehouseUnits);
    internal sealed record Pick(Offer Displayed);
    const string Name = "leb052-warehouse-offer";
    const string Key = "Leb052WarehouseOffer";
    const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly object Gate = new();
    static long epoch = 1;
    static Offer? current;
    static Offer? drawn;
    static Pick? pending;
    static Offer? consumed;
    static FieldInfo? owner;
    static FieldInfo? shown;
    static PropertyInfo? session;
    static PropertyInfo? snapshot;
    static PropertyInfo? tradeView;
    static Action<string>? error;
    static bool installed;
    internal static long Epoch => Interlocked.Read(ref epoch);

    static bool IsValid(Offer a) => a.Buyer != CharacterId.None && a.Seller != CharacterId.None &&
        a.Buyer != a.Seller && a.Epoch == Epoch && a.Revision > 0 && a.Token != Guid.Empty &&
        a.WarehouseUnits is > 0 and <= 1_000_000 &&
        a.Caption is { Length: > 0 and <= 80 } && !a.Caption.Any(char.IsControl);

    static bool SameTrade(Offer a, TradeView trade) => a.Buyer == trade.Customer && a.Seller == trade.Trader;
    static string Stamp(Offer a) => FormattableString.Invariant($"{a.Epoch}|{a.Revision}|{a.Token:N}");

    internal static void Publish(Offer? offer)
    {
        lock (Gate)
        {
            if (!installed || offer is null || !IsValid(offer)) offer = null;
            if (current == offer) return;
            drawn = null;
            pending = null;
            current = offer;
        }
    }

    // Calls happen on the serial world thread. Even a fresh pick is not authority to buy.
    internal static Pick? TakePick(Offer freshlyVerified)
    {
        lock (Gate)
        {
            var result = pending;
            pending = null;
            if (!installed || current != freshlyVerified || result?.Displayed != freshlyVerified ||
                !IsValid(freshlyVerified)) return null;
            consumed = freshlyVerified;
            return result;
        }
    }

    static void ClearWindow()
    {
        lock (Gate)
        {
            Interlocked.Increment(ref epoch);
            current = null;
            drawn = null;
            pending = null;
        }
    }

    // Future SDK shapes with zero or multiple possible owners are unsupported,
    // not an excuse to bind an arbitrary field or throw during mod initialization.
    internal static FieldInfo? UniquePlayerInterfaceField(Type? ui)
    {
        if (ui is null) return null;
        var matches = ui.GetFields(Any).Where(x => x.FieldType.Name == "PlayerInterface").Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    internal static bool Install(ModContext c)
    {
        lock (Gate)
        {
            if (installed) return true;
            var game = typeof(ModContext).Assembly;
            var ui = game.GetType("Meitou.Game.Ui.TradeWindows");
            var inventory = game.GetType("Meitou.Game.Ui.InventoryWindows");
            var render = ui?.GetMethod("AddTraderContent", Any, null, [typeof(List<UiControl>)], null);
            var lift = inventory?.GetMethod("LiftAt", Any, null,
                [typeof(string), typeof(UiControl), typeof(Vector2)], null);
            shown = ui?.GetField("ShownTrader", Any);
            owner = UniquePlayerInterfaceField(ui);
            session = owner?.FieldType.GetProperty("Session", Any);
            snapshot = session?.PropertyType.GetProperty("CurrentSnapshot", Any);
            tradeView = snapshot?.PropertyType.GetProperty("Trade", Any);
            var tradeWindow = typeof(TradeSystem).Assembly.GetType("Meitou.Simulation.Trading.TradeWindow");
            var close = tradeWindow?.GetMethod("Close", Any, null, Type.EmptyTypes, null);
            var open = tradeWindow is null ? null :
                typeof(TradeSystem).GetMethod("Open", Any, null, [typeof(World), tradeWindow, typeof(int)], null);
            if (render?.ReturnType != typeof(void) || lift?.ReturnType != typeof(bool) ||
                shown?.FieldType != typeof(CharacterId) || owner is null || tradeView?.PropertyType != typeof(TradeView) ||
                close?.ReturnType != typeof(void) || open?.ReturnType != typeof(void))
            {
                c.LogError("LEB052 native warehouse UI disabled: engine signature mismatch.");
                return false;
            }
            var harmony = new Harmony("leb.052.native-warehouse-ui");
            HarmonyMethod Hook(string method) => new(typeof(NativeWarehouseUi052).GetMethod(method, Static)!);
            try
            {
                harmony.Patch(close, postfix: Hook(nameof(ClearWindow)));
                harmony.Patch(open, postfix: Hook(nameof(ClearWindow)));
                harmony.Patch(render, postfix: Hook(nameof(Paint)));
                harmony.Patch(lift, prefix: Hook(nameof(Lift)));
            }
            catch (Exception exception)
            {
                foreach (var target in new[] { close, open, render, lift })
                {
                    try { harmony.Unpatch(target, HarmonyPatchType.All, harmony.Id); }
                    catch (Exception) { /* Installed remains false: any residual postfix is inert. */ }
                }
                c.LogError($"LEB052 native warehouse UI disabled: {exception.GetType().Name}.");
                return false;
            }
            error = c.LogError;
            installed = true;
            return true;
        }
    }

    static bool AllFinite(UiRect r) =>
        float.IsFinite(r.X) && float.IsFinite(r.Y) && float.IsFinite(r.Width) && float.IsFinite(r.Height) &&
        float.IsFinite(r.X + r.Width) && float.IsFinite(r.Y + r.Height);
    static bool Overlap(UiRect a, UiRect b) => a.Width > 0 && a.Height > 0 && b.Width > 0 && b.Height > 0 &&
        a.X < b.X + b.Width && b.X < a.X + a.Width && a.Y < b.Y + b.Height && b.Y < a.Y + a.Height;
    static UiRect Intersect(UiRect a, UiRect b)
    {
        float x = MathF.Max(a.X, b.X), y = MathF.Max(a.Y, b.Y);
        return new(x, y, MathF.Max(0, MathF.Min(a.X + a.Width, b.X + b.Width)-x),
            MathF.Max(0, MathF.Min(a.Y + a.Height, b.Y + b.Height)-y));
    }

    // Use real live resolved trader header coordinates, never a stock grid cell.
    // Narrow themes, conflicting panels, clipping and unknown layout all fail closed.
    internal static UiRect? Available(IReadOnlyList<UiControl> controls)
    {
        var money = controls.FirstOrDefault(c => c.Name == "datapanel");
        var arrange = controls.FirstOrDefault(c => c.Name == "ArrangeButton");
        if (money is null || arrange is null || !AllFinite(money.Bounds) || !AllFinite(arrange.Bounds)) return null;
        if (controls.Any(c => c.Name == Name)) return null;
        var left = money.Bounds.X + money.Bounds.Width;
        var right = arrange.Bounds.X;
        var minY = MathF.Max(arrange.Bounds.Y, money.Bounds.Y);
        var maxY = MathF.Min(arrange.Bounds.Y + arrange.Bounds.Height, money.Bounds.Y + money.Bounds.Height);
        var area = new UiRect(left + 3, minY, right - left - 6, maxY - minY);
        if (!AllFinite(area) || area.Width < 135 || area.Height < 16) return null;
        if (arrange.Clip is { } clip && (!AllFinite(clip) || Intersect(area, clip) != area)) return null;
        foreach (var control in controls)
        {
            if (control.Pickable != true && string.IsNullOrEmpty(control.Caption) &&
                !control.Properties.ContainsKey("TradeItem") && !control.Skin.Contains("Scroll", StringComparison.OrdinalIgnoreCase) && !control.Name.StartsWith("restock-", StringComparison.Ordinal))
                continue;
            if (!AllFinite(control.Bounds) || control.Clip is { } c && !AllFinite(c)) return null;
            var bounds = control.Clip is { } clipped ? Intersect(control.Bounds, clipped) : control.Bounds;
            if (Overlap(area, bounds)) return null;
        }
        return area;
    }

    static void Paint(object __instance, List<UiControl> __0)
    {
        lock (Gate)
        {
            drawn = null;
            if (!installed || current is not { } a || !IsValid(a)) return;
            try
            {
                if (shown?.GetValue(__instance) is not CharacterId seller || seller != a.Seller ||
                    owner?.GetValue(__instance) is not { } player ||
                    session?.GetValue(player) is not { } activeSession ||
                    snapshot?.GetValue(activeSession) is not { } activeSnapshot ||
                    tradeView?.GetValue(activeSnapshot) is not TradeView trade || !SameTrade(a, trade) ||
                    Available(__0) is not { } bounds) return;

                var props = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    [Key] = Stamp(a), ["NeedMouse"] = "true", ["TextAlign"] = "Center",
                    ["FontName"] = "Kenshi_StandardFont_Medium"
                };
                var control = new UiControl(Name, "TextBox", bounds,
                    string.Create(CultureInfo.InvariantCulture, $"{a.Caption} — склад: {a.WarehouseUnits}"),
                    "", "", true, props, new Vector4(.08f,.15f,.19f,.86f),
                    TextColour: new Vector4(.75f,1f,.91f,1f), Pickable: true, Clip: bounds);
                __0.Add(control); // Append only after constructing one complete valid control.
                drawn = a;
            }
            catch (Exception ex) when (ex is TargetInvocationException or InvalidOperationException or ArgumentException)
            {
                current = null;
                drawn = null;
                pending = null;
                error?.Invoke($"LEB052 warehouse UI frame omitted: {ex.GetType().Name}.");
            }
        }
    }

    static bool Lift(string __0, UiControl __1, ref bool __result)
    {
        if (__0 != "trader" || __1.Name != Name || !__1.Properties.TryGetValue(Key, out var stamp) ||
            __1.Properties.ContainsKey("TradeItem")) return true;
        lock (Gate)
        {
            if (!installed) return true;
            if (__1.Enabled && pending is null && drawn is { } a && current == a && consumed != a && IsValid(a) &&
                stamp == Stamp(a)) pending = new(a);
        }
        __result = true; // Consume own control only. Never lift or place an inventory item.
        return false;
    }
}
