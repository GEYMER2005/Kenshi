using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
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

    internal bool MatchesKey(string? save, string? building, string? home, string? template, int faction) =>
        string.Equals(Normalize(save), SaveFolder,
          OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
        building == Building && home == Building && template == Template && faction == Faction;

    internal bool Matches(World world, Squad squad, EngineShop shop) =>
        world.Settings.Server is null && world.Players.Seats.Count == 1 &&
        MatchesKey(world.Start.SaveFolder,shop.Building,squad.HomeBuilding?.Key,squad.TemplateId,squad.Faction);
}

internal static class ScopedNativeRestock
{
    static NativeShopScope[]? active;
    const int MaxScopes=16;
    internal static int Skipped {get; private set;}

    internal static void TryRegister(ModContext context, string inputFolder)
    {
        string config=Path.Combine(inputFolder,"native-restock-scope.txt");
        if (!File.Exists(config)) return;
        try
        {
            if (new FileInfo(config).Length>32768) throw new InvalidDataException("Scope file too large.");
            var scopes=Parse(File.ReadAllLines(config));
            Install(context.Harmony,scopes);
            context.Log($"NATIVE_RESTOCK_SCOPE registered; {scopes.Length} exact solo shop scope(s).");
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or NotSupportedException or HarmonyException)
        {
            context.LogError("NATIVE_RESTOCK_SCOPE not installed; no managed supply enabled: "+e.Message);
        }
    }


    internal static NativeShopScope[] Parse(string[] lines)
    {
        if(lines.Length==0 || lines.Length%4!=0 || lines.Length/4>MaxScopes ||
           Array.Exists(lines,l=>string.IsNullOrEmpty(l) || l!=l.Trim() || l.Any(char.IsControl)))
            throw new InvalidDataException("Each scope has four lines: full path, shop building, template, positive faction.");
        var list=new List<NativeShopScope>();
        for(int i=0;i<lines.Length;i+=4)
        {
            if(NativeShopScope.Normalize(lines[i]) is not {} full ||
               !int.TryParse(lines[i+3],System.Globalization.NumberStyles.None,
                   System.Globalization.CultureInfo.InvariantCulture,out int faction) || faction<=0)
                throw new InvalidDataException("Each scope needs a full save path and positive runtime faction.");
            list.Add(new(full,lines[i+1],lines[i+2],faction));
        }
        Validate(list);
        return list.ToArray();
    }

    static void Validate(IReadOnlyList<NativeShopScope> scopes)
    {
        if(scopes.Count is <1 or >MaxScopes)
            throw new InvalidDataException("Expected 1 to 16 explicitly scoped native shops.");
        var paths=OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var seen=new Dictionary<string,HashSet<string>>(paths);
        foreach(var scope in scopes)
        {
            if(string.IsNullOrEmpty(scope.SaveFolder) || scope.SaveFolder!=NativeShopScope.Normalize(scope.SaveFolder) ||
               string.IsNullOrWhiteSpace(scope.Building) || string.IsNullOrWhiteSpace(scope.Template) || scope.Faction<=0)
                throw new InvalidDataException("A normalized absolute path and exact shop identifiers are required.");
            if(!seen.TryGetValue(scope.SaveFolder,out var shops))
                seen.Add(scope.SaveFolder,shops=new(StringComparer.Ordinal));
            if(!shops.Add(scope.Building))
                throw new InvalidDataException("A building can only appear once per save scope.");
        }
    }

    internal static void Install(Harmony harmony, NativeShopScope scope) => Install(harmony,new[]{scope});

    internal static void Install(Harmony harmony,IReadOnlyList<NativeShopScope> scopes)
    {
        if(active is not null)throw new InvalidOperationException("Native refill scope already installed.");
        Validate(scopes);
        var selected=scopes.ToArray();
        var method = typeof(TradeSystem).GetMethod("Refill", BindingFlags.Instance | BindingFlags.NonPublic,
            binder: null, types: [typeof(World),typeof(Squad),typeof(EngineShop),typeof(SquadTemplate)], modifiers: null);
        if (method?.ReturnType != typeof(void)) throw new NotSupportedException("Expected 0.36.0 native refill signature.");
        var prefix = typeof(ScopedNativeRestock).GetMethod(nameof(BeforeRefill), BindingFlags.Static | BindingFlags.NonPublic)!;
        harmony.Patch(method, prefix: new HarmonyMethod(prefix));
        active = selected;
    }

    static bool BeforeRefill(World __0, Squad __1, EngineShop __2)
    {
        if (active is null || !Array.Exists(active,scope=>scope.Matches(__0,__1,__2))) return true;
        if (Skipped < int.MaxValue) Skipped++;
        return false;
    }
}
