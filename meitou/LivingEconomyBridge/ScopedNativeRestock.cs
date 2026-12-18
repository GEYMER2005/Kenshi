using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Meitou;

// Opt-in for one pinned QA save and one native building shop. Other shops keep their normal lifecycle.
public sealed record NativeShopScope(string SaveFolder, string Building, string Template, int Faction)
{
    public bool Matches(string? save, bool singlePlayer, string? shopBuilding, string? homeBuilding, string template, int faction) =>
        singlePlayer && save is not null &&
        string.Equals(Path.TrimEndingDirectorySeparator(save), Path.TrimEndingDirectorySeparator(SaveFolder), StringComparison.OrdinalIgnoreCase) &&
        shopBuilding == Building && homeBuilding == Building && template == Template && faction == Faction;
}

internal static class ScopedNativeRestock
{
    private static volatile NativeShopScope[] active = [];

    internal static void Register(ModContext context, NativeShopScope[] scopes)
    {
        try
        {
            InstallMany(context.Harmony, scopes);
        }
        catch (HarmonyException ex)
        {
            throw new InvalidDataException("Native refill hook could not be installed; QA shop left disabled.", ex);
        }
        context.Log($"QA native restock guard registered for {scopes.Length} building(s) (Meitou 0.33.0).");
    }

    internal static MethodInfo Target() => typeof(TradeSystem).GetMethod("Refill", BindingFlags.Instance | BindingFlags.NonPublic,
        binder: null, types: [typeof(World), typeof(Squad), typeof(Shop), typeof(SquadTemplate)], modifiers: null)
        is { ReturnType: { } result } method && result == typeof(void)
        ? method : throw new NotSupportedException("Expected Meitou 0.33.0 TradeSystem.Refill signature.");

    internal static void Install(Harmony harmony, NativeShopScope scope) => InstallMany(harmony, [scope]);

    private static void InstallMany(Harmony harmony, NativeShopScope[] scopes)
    {
        var prefix = typeof(ScopedNativeRestock).GetMethod(nameof(BeforeRefill), BindingFlags.Static | BindingFlags.NonPublic)!;
        harmony.Patch(Target(), prefix: new HarmonyMethod(prefix));
        active = scopes;
    }

    // MakeShop calls Refill for the initial fill; StockSquad calls it for later refills.
    // Keep MakeShop and StockSquad running so views, death and ownership cleanup still work.
    // Do not empty, seed or replace the existing stock or purse in this prefix.
    private static bool BeforeRefill(World world, Squad squad, Shop shop)
    {
        foreach (var scope in active)
            if (scope.Matches(world.Start.SaveFolder, world.Settings.Server is null && world.Players.Seats.Count == 1,
                shop.Building, squad.HomeBuilding?.Key, squad.TemplateId, squad.Faction))
                return false;
        return true;
    }
}
