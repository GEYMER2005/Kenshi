using System;
using System.IO;
using System.Linq;

namespace LivingEconomyBridge.Qa;

internal static class Scope
{
    internal const string Slot="Bridge-QA-OffscreenLoom052";
    internal static bool TryOpen(out string phase,out string save)
    {
        phase=Environment.GetEnvironmentVariable("LEB052_LOOM_PHASE")??"";
        save="";
        if(phase is not ("warm" or "cold") ||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw || !Path.IsPathFullyQualified(raw))return false;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        string local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null || !string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase) ||
           !Path.GetFileName(parent).StartsWith("Kenshi-OffscreenLoom052-Run-",StringComparison.Ordinal) ||
           Path.GetFileName(profile)!="profile" || !Plain(parent) || !Plain(profile))return false;
        var dir=Path.Combine(profile,"save");
        save=Path.Combine(dir,Slot);
        return phase=="warm" ? !Directory.Exists(save) : Plain(dir)&&Plain(save)&&OrdinaryFile(Path.Combine(save,"quick.save"));
    }

    private static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;

    private static bool OrdinaryFile(string p)=>File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;

    internal static bool TryId(string key,out string id)
    {
        id=Environment.GetEnvironmentVariable(key)??"";
        return id.Length is >0 and <=180 && id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.' or ':');
    }
}
