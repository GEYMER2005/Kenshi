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
    // Pure eligibility only: no inferred native haul, stock reservation, or goods mutation.
    internal static bool DryEligible(bool distinctPhysical,bool dryMachinePair,bool exactInput,
        float level,int fillRoom,int stock,int stockCapacity)=>
        distinctPhysical&&dryMachinePair&&exactInput&&level==0f&&fillRoom>0&&stock>0&&stock<=stockCapacity;
    internal sealed class DryHistory
    {
        private HashSet<(string Actor,string Target,string Donor,string Sku)> previous=[];
        private long? tick;
        internal Candidate[] Observe(long now,Candidate[] eligible)
        {
            static (string,string,string,string) Identity(Candidate x)=>(x.Actor,x.Target,x.Donor,x.Sku);
            // Reject stale samples after a missing/capped census rather than matching across the gap.
            var result=tick is {} t&&now-t is >=1500 and <=1800
                ?eligible.Where(x=>previous.Contains(Identity(x))).ToArray():[];
            tick=now;
            previous=eligible.Select(Identity).ToHashSet();
            return result;
        }
    }
    internal static string DryActorGate(bool live,bool freeAdult,bool civilian,bool canonicalSquad,
        bool hasExactPost,bool operating,bool uniqueLoadedPost,bool exteriorContact)=>
        !live?"not-live":!freeAdult?"not-free-fit-adult":!civilian?"not-native-civilian":
        !canonicalSquad?"not-canonical-local-squad":!hasExactPost?"no-exact-native-post":
        !operating?"not-operating-cleanly":!uniqueLoadedPost?"post-not-unique-owned-loaded-machine":
        !exteriorContact?"no-exterior-worker-contact":"worker-contact-qualified";
}
