using System;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Market;

internal sealed class RestockProof(Action<string> log) : ITickSystem
{
    const string Key="18.35:17-rebirth-INGAME";
    string? first;
    long armed;
    int hits;
    bool done;
    public void SlowWorld(World w)
    {
        if(done) return;
        var s=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Key);
        if(s?.Shop is not { } sh || sh.Containers.Count==0 || s.HomeInteriorShown || sh.Stock.Items.Any())return;
        var boxes=sh.Containers.Select(i=>w.Fixtures.Find(i)?.Contents).ToArray();
        if(boxes.Any(b=>b is null || ReferenceEquals(b,sh.Stock)) || boxes.Distinct().Count()!=boxes.Length) return;
        var a=boxes.SelectMany(b=>b!.Items).GroupBy(x=>x.Record).Select(g=>(Id:g.Key,N:g.Sum(x=>(long)x.Quantity))).OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray();
        var ds=string.Join("|",a.Select(x=>$"{x.Id}:{x.N}"));
        var hash=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(ds)));
        string measures=$"fills={sh.Fills} cats={s.Money} units={a.Sum(x=>x.N)} digest={hash}";
        if(first is null){
            first=measures; armed=w.Tick; hits=ScopedNativeRestock.Skipped;
            log($"QA_RELOAD_BASE tick={w.Tick} {measures}");
            sh.NextRestockTick=w.Tick;
        }else if(ScopedNativeRestock.Skipped>hits || w.Tick>armed+80){
            log($"QA_RELOAD_RESULT pass={first==measures && ScopedNativeRestock.Skipped>hits} hits={ScopedNativeRestock.Skipped-hits} {measures}");
            done=true;
        }
    }
}
