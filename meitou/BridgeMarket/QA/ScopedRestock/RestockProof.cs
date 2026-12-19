using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Market;

internal sealed class RestockProof(HarmonyLib.Harmony harmony, Action<string> log) : ITickSystem
{
    const string Key="18.35:17-rebirth-INGAME", Neighbor="18.35:15-rebirth-INGAME";
    (Dictionary<string,long> Items,int Fills,long Cats)? first, second;
    long armed;
    bool done;

    static (Dictionary<string,long> Items,int Fills,long Cats)? Read(World w,global::Meitou.Simulation.Factions.Squad? s)
    {
        if(s?.Shop is not { } sh || sh.Containers.Count==0 || s.HomeInteriorShown || sh.Stock.Items.Any()) return null;
        var boxes=sh.Containers.Select(i=>w.Fixtures.Find(i)?.Contents).ToArray();
        if(boxes.Any(b=>b is null || ReferenceEquals(b,sh.Stock)) || boxes.Distinct().Count()!=boxes.Length) return null;
        var current=boxes.SelectMany(b=>b!.Items).GroupBy(x=>x.Record).ToDictionary(g=>g.Key,g=>g.Sum(i=>(long)i.Quantity));
        return (current,sh.Fills,s.Money);
    }
    static string Stat((Dictionary<string,long> Items,int Fills,long Cats) x) =>
        $"units={x.Items.Values.Sum()} fills={x.Fills} cats={x.Cats} water={x.Items.GetValueOrDefault("1914-gamedata.base")}";

    public void SlowWorld(World w)
    {
        if (done) return;
        var a=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Key);
        var b=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Neighbor);
        if(Read(w,a) is not {} x || Read(w,b) is not {} y) return;
        if(first is not {} oldA || second is not {} oldB){
            var path=NativeShopScope.Normalize(w.Start.SaveFolder);
            var expected=NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_EXACT_SAVE"));
            if(path is null || expected is null || path!=expected || a!.HomeBuilding?.Key!=Key ||
                w.Settings.Server is not null || w.Players.Seats.Count != 1) {
                log($"QA_PAIR_BAD_SCOPE path={path} expected={expected} home={a?.HomeBuilding?.Key}");
                done=true;
                return;
            }
            ScopedNativeRestock.Install(harmony,new(path,Key,a.TemplateId,a.Faction));
            first=x;second=y;armed=w.Tick;
            log($"QA_PAIR_BASE tick={w.Tick} path={path} target={Key}/{a.TemplateId}/{a.Faction} {Stat(x)} neighbor={Neighbor}/{b!.TemplateId}/{b.Faction} {Stat(y)}");
            a.Shop!.NextRestockTick=w.Tick;
            b.Shop!.NextRestockTick=w.Tick;
            return;
        }
        if(w.Tick<=armed+40 && (y.Fills==oldB.Fills || ScopedNativeRestock.Skipped==0)) return;
        var added=y.Items.Where(e=>e.Value>oldB.Items.GetValueOrDefault(e.Key)).ToArray();
        bool unchanged=x.Fills==oldA.Fills && x.Cats==oldA.Cats &&
          x.Items.OrderBy(p=>p.Key).SequenceEqual(oldA.Items.OrderBy(p=>p.Key));
        log($"QA_PAIR_RESULT tick={w.Tick} pass={unchanged && y.Fills>oldB.Fills && added.Length>0 && ScopedNativeRestock.Skipped>0} targetSame={unchanged} hits={ScopedNativeRestock.Skipped} target {Stat(x)} neighbor {Stat(y)} increased={added.Length} sample={string.Join(",",added.Take(5).Select(p=>$"{p.Key}:{oldB.Items.GetValueOrDefault(p.Key)}->{p.Value}"))}");
        done=true;
    }
}
