using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

internal static class DOrderPrequalScope
{
    internal const string Root=@"D:\Kenshi-LEB-Test";
    static bool Equal(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    internal static string? Check(string? opt,string profile,string? game,Func<string,bool> plainDirectory)
    {
        if(!Equal(opt,Root)||game is null||!Path.IsPathFullyQualified(game)||
           !Path.IsPathFullyQualified(profile)||Path.GetFileName(profile)!="profile")return null;
        var run=Path.GetDirectoryName(profile);
        if(run is null||!Equal(Path.GetDirectoryName(run),Root)||
           !Regex.IsMatch(Path.GetFileName(run),@"\AKenshi-OrderCold052-Run-[0-9]{8}-[0-9]{9}\z",
             RegexOptions.CultureInvariant))return null;
        var sibling=Path.Combine(run,"game");
        if(!Equal(game,sibling)||!new[]{Root,run,profile,sibling}.All(plainDirectory))return null;
        return run;
    }
}
