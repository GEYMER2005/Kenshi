using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Resolves all role claims as a single transaction on the world thread.
/// Edges must be evaluated against the current native NPC, scope, and walkability.
/// Matching a worker does not claim that a native job or move was accepted.
internal static class NativeRelayCrew
{
    internal enum Role { Keeper, Porter }
    internal readonly record struct Need(Guid Order, Role Duty);
    internal readonly record struct Edge(Need Need, ulong NativeWorker, float Distance);
    internal static IReadOnlyDictionary<Need,ulong>? Assign(IReadOnlyCollection<Need> requested,
        IReadOnlyCollection<Edge> observed, IReadOnlySet<ulong> alreadyClaimed,bool directPorters=false)
    {
        if(requested.Count==0||requested.Count>64||requested.Any(n=>n.Order==Guid.Empty)||
           requested.Distinct().Count()!=requested.Count)return null;
        if(requested.GroupBy(n=>n.Order).Any(g=>directPorters ? g.Count()!=1||!g.Any(n=>n.Duty==Role.Porter) : g.Count()!=2||!g.Any(n=>n.Duty==Role.Keeper)||!g.Any(n=>n.Duty==Role.Porter)))return null;
        var needs=requested.ToHashSet();
        var pool=observed.Where(e=>needs.Contains(e.Need)&&e.NativeWorker!=0&&!alreadyClaimed.Contains(e.NativeWorker)&&
                    float.IsFinite(e.Distance)&&e.Distance>=0)
             .GroupBy(e=>e.Need).ToDictionary(g=>g.Key,g=>g.GroupBy(e=>e.NativeWorker)
               .Select(worker=>worker.OrderBy(e=>e.Distance).First()).OrderBy(e=>e.Distance)
               .ThenBy(e=>e.NativeWorker).Select(e=>e.NativeWorker).ToArray());
        if(needs.Any(n=>!pool.ContainsKey(n)))return null;
        var owners=new Dictionary<ulong,Need>();
        bool Place(Need need,HashSet<ulong> explored)
        {
            foreach(ulong worker in pool[need]){
                if(!explored.Add(worker))continue;
                if(!owners.TryGetValue(worker,out var other)||Place(other,explored)){
                    owners[worker]=need;return true;
                }
            }
            return false;
        }
        foreach(var need in needs.OrderBy(n=>pool[n].Length).ThenBy(n=>n.Order).ThenBy(n=>n.Duty))
           if(!Place(need,new()))return null;
        return new System.Collections.ObjectModel.ReadOnlyDictionary<Need,ulong>(owners.ToDictionary(x=>x.Value,x=>x.Key));
    }
}
