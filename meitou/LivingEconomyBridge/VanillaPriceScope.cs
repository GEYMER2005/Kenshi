using System;
using System.Collections.Generic;
using System.IO;

namespace LivingEconomyBridge.Meitou;

internal static class VanillaPriceScope
{
    private static readonly HashSet<string> ItemIds = Load();

    internal static bool Contains(string id) => ItemIds.Contains(id);

    private static HashSet<string> Load()
    {
        using var stream = typeof(VanillaPriceScope).Assembly.GetManifestResourceStream("Bridge.VanillaItemIds");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        if (stream is null)
            return ids;
        using var reader = new StreamReader(stream);
        while (reader.ReadLine() is { Length: > 0 } id)
            ids.Add(id);
        return ids;
    }
}
