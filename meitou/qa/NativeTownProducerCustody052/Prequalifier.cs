using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.Qa.TownCustody;

internal static class Prequalifier
{
    internal record Candidate(string Actor,string Target,string Donor,string Sku,
        bool Authority,bool Civilian,bool LiveDemand,bool Geometry,int Stock);
    private static bool Key(string? value)=>value is {Length:>0 and <=200}&&!string.IsNullOrWhiteSpace(value)&&!value.Any(char.IsControl);
    private static IEnumerable<IGrouping<(string Target,string Sku),Candidate>> Groups(IEnumerable<Candidate> rows)=>rows
        .Where(x=>x is not null&&Key(x.Actor)&&Key(x.Target)&&Key(x.Donor)&&Key(x.Sku)&&x.Authority&&x.Civilian&&x.LiveDemand&&x.Geometry&&x.Stock>0&&x.Donor!=x.Target)
        .Distinct()
        .GroupBy(x=>(x.Target,x.Sku));
    internal static int Ambiguous(IEnumerable<Candidate> rows)=>Groups(rows).Count(g=>g.Count()>1);
    internal static Candidate[] Select(IEnumerable<Candidate> rows)=>Groups(rows)
        .Where(g=>g.Count()==1)
        .Select(g=>g.Single()).OrderBy(x=>x.Target,System.StringComparer.Ordinal).ThenBy(x=>x.Sku,System.StringComparer.Ordinal).ToArray();
}
