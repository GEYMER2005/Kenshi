using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.Qa.TownCustody;

internal static class Prequalifier
{
    internal record Candidate(string Actor,string Target,string Donor,string Sku,
        bool Authority,bool Civilian,bool LiveDemand,bool Geometry,int Stock);
    internal static Candidate[] Select(IEnumerable<Candidate> rows)=>rows
        .Where(x=>x.Authority&&x.Civilian&&x.LiveDemand&&x.Geometry&&x.Stock>0&&x.Donor!=x.Target)
        .Distinct()
        .GroupBy(x=>(x.Target,x.Sku))
        .Where(g=>g.Count()==1)
        .Select(g=>g.Single()).OrderBy(x=>x.Target,System.StringComparer.Ordinal).ThenBy(x=>x.Sku,System.StringComparer.Ordinal).ToArray();
}
