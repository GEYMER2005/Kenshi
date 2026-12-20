using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Eligibility gate only: validates observed custody before another system is
/// allowed to attempt a mutation. It never simulates or reconstructs stock.
internal static class CustodyAudit
{
    internal enum Stage { Reserved, Keeper, Porter, PendingReconciliation, Paid, Returned, ClosedLost }
    internal enum Outcome { Proceed, Wait, Quarantine, Terminal }
    internal sealed record Order(Guid Id,string Lineage,string LotTag,long Units,Stage Phase,
        string Depot,string Keeper,string Porter,string Buyer);
    internal sealed record Sight(string Holder,bool Complete,long Matching);
    internal static Outcome Check(Order order,string lineage,IReadOnlyList<Sight> witnesses)
    {
        if(order.Id==Guid.Empty||order.Units<=0||string.IsNullOrWhiteSpace(order.LotTag)||
           string.IsNullOrWhiteSpace(lineage)||!string.Equals(order.Lineage,lineage,StringComparison.Ordinal))
            return Outcome.Quarantine;
        if(order.Phase is Stage.Paid or Stage.Returned or Stage.ClosedLost)return Outcome.Terminal;
        if(order.Phase==Stage.PendingReconciliation)return Outcome.Wait;
        var keys=new[]{order.Depot,order.Keeper,order.Porter,order.Buyer};
        if(keys.Any(string.IsNullOrWhiteSpace)||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length)
            return Outcome.Quarantine;
        string expected=order.Phase switch {Stage.Reserved=>order.Depot,Stage.Keeper=>order.Keeper,Stage.Porter=>order.Porter,_=>""};
        if(expected.Length==0)return Outcome.Quarantine;
        var known=new Dictionary<string,long>(StringComparer.Ordinal);
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var sight in witnesses)
        {
            if(string.IsNullOrWhiteSpace(sight.Holder)||!seen.Add(sight.Holder)||sight.Matching<0||sight.Matching>order.Units)
                return Outcome.Quarantine;
            if(!sight.Complete){if(sight.Matching!=0)return Outcome.Quarantine;continue;}
            if(sight.Matching!=0&&!string.Equals(sight.Holder,expected,StringComparison.Ordinal))return Outcome.Quarantine;
            known.Add(sight.Holder,sight.Matching);
        }
        if(keys.Any(x=>!known.ContainsKey(x)))return Outcome.Wait;
        return known[expected]==order.Units?Outcome.Proceed:Outcome.Quarantine;
    }
}
