using System;
using System.Collections.Generic;
using System.IO;

namespace LivingEconomyBridge.Meitou;

internal readonly record struct RouteIdentity(string SaveFolder, ulong StableCarrier, string DestinationSite);

internal static class MultiRouteGuard
{
    internal static string? Validate(IReadOnlyList<RouteIdentity>? routes)
    {
        if (routes is null || routes.Count is < 2 or > 4)
            return "Expected two to four procurement routes.";
        string? commonSave = null;
        var carriers = new HashSet<ulong>();
        var depots = new HashSet<string>(StringComparer.Ordinal);
        var pathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        foreach (var route in routes)
        {
            if (NormalizeSaveFolder(route.SaveFolder) is not {} normalized ||
                !string.Equals(route.SaveFolder, normalized, pathComparison))
                return "Each route must use an exact normalized absolute save folder.";
            if (commonSave is not null && !string.Equals(commonSave, normalized, pathComparison))
                return "All routes must use the same save folder.";
            commonSave = normalized;
            if (route.StableCarrier == 0 || !carriers.Add(route.StableCarrier))
                return "Each route must name a distinct positive stable carrier.";
            if (string.IsNullOrWhiteSpace(route.DestinationSite) ||
                route.DestinationSite.Trim() != route.DestinationSite ||
                ContainsControl(route.DestinationSite) || !depots.Add(route.DestinationSite))
                return "Each route must name a distinct physical destination.";
        }
        return null;
    }

    internal static string? NormalizeSaveFolder(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Trim() != path || ContainsControl(path)) return null;
        try
        {
            if (!Path.IsPathFullyQualified(path)) return null;
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException)
        {
            return null;
        }
    }

    private static bool ContainsControl(string text)
    {
        foreach (char ch in text) if (char.IsControl(ch)) return true;
        return false;
    }
}
