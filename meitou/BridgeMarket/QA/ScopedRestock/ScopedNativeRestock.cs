using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Trading;
using EngineShop = global::Meitou.Simulation.Trading.Shop;

namespace LivingEconomyBridge.Market;

internal sealed record NativeShopScope(string SaveFolder, string Building, string Template, int Faction)
{
    internal static string? Normalize(string? path) =>
        path is not null && Path.IsPathFullyQualified(path) ? Path.TrimEndingDirectorySeparator(Path.GetFullPath(path!)) : null;

    internal bool Matches(World world, Squad squad, EngineShop shop) =>
        world.Settings.Server is null && world.Players.Seats.Count == 1 &&
        string.Equals(Normalize(world.Start.SaveFolder), SaveFolder,
          OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
        shop.Building == Building && squad.HomeBuilding?.Key == Building &&
        squad.TemplateId == Template && squad.Faction == Faction;
}

internal static class ScopedNativeRestock
{
    static NativeShopScope? active;
    internal static int Skipped {get; private set;}

    internal static void Install(Harmony harmony, NativeShopScope scope)
    {
        if (active is not null) throw new InvalidOperationException("Native refill scope already installed.");
        if (string.IsNullOrEmpty(scope.SaveFolder) || scope.SaveFolder != NativeShopScope.Normalize(scope.SaveFolder)
            || string.IsNullOrWhiteSpace(scope.Building) || string.IsNullOrWhiteSpace(scope.Template))
            throw new InvalidDataException("A normalized absolute save path and exact shop identifiers are required.");
        var method = typeof(TradeSystem).GetMethod("Refill", BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, types: [typeof(World),typeof(Squad),typeof(EngineShop),typeof(SquadTemplate)], modifiers: null);
        if (method?.ReturnType != typeof(void)) throw new NotSupportedException("Expected 0.36.0 native refill signature.");
        var prefix = typeof(ScopedNativeRestock).GetMethod(nameof(BeforeRefill), BindingFlags.Static | BindingFlags.NonPublic)!;
        harmony.Patch(method, prefix: new HarmonyMethod(prefix));
        active = scope;
    }

    static bool BeforeRefill(World __0, Squad __1, EngineShop __2)
    {
        if (active?.Matches(__0,__1,__2) != true) return true;
        if (Skipped < int.MaxValue) Skipped++;
        return false;
    }
}
