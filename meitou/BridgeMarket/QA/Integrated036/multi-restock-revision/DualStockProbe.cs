using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
namespace LivingEconomyBridge.Market;
internal sealed class DualStockProbe(Action<string> log) : ITickSystem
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
        if(Read(w,a) is not {} x || Read(w,b) is not {} y) {
            if(first is not null && w.Tick>armed+120){
                log($"QA_MULTI_STOCK_END pass=False physical boxes unavailable after deadline tick={w.Tick} hits={ScopedNativeRestock.Skipped} a={a?.Shop?.Containers.Count}/{a?.Shop?.Stock.Items.Count}/{a?.HomeInteriorShown} b={b?.Shop?.Containers.Count}/{b?.Shop?.Stock.Items.Count}/{b?.HomeInteriorShown}");
                done=true;
            }
            return;
        }
        if(first is not {} oldA || second is not {} oldB){
            var path=NativeShopScope.Normalize(w.Start.SaveFolder);
            var expected=NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_EXACT_SAVE"));
            if(path is null || expected is null || path!=expected || a!.HomeBuilding?.Key!=Key ||
                w.Settings.Server is not null || w.Players.Seats.Count != 1) {
                log($"QA_PAIR_BAD_SCOPE path={path} expected={expected} home={a?.HomeBuilding?.Key}");
                done=true;
                return;
            }
            bool protect=Environment.GetEnvironmentVariable("BRIDGE_QA_DUAL_PROTECTED")=="1";
            if(b!.HomeBuilding?.Key!=Neighbor || a.TemplateId!="51483-rebirth.mod" || b.TemplateId!="1174-gamedata.base" || a.Faction!=23 || b.Faction!=23){done=true;log("QA_PAIR_BAD shop metadata");return;}
            first=x;second=y;armed=w.Tick;
            log($"QA_PAIR_BASE tick={w.Tick} path={path} target={Key}/{a.TemplateId}/{a.Faction} {Stat(x)} neighbor={Neighbor}/{b!.TemplateId}/{b.Faction} {Stat(y)}");
            a.Shop!.NextRestockTick=w.Tick;
            b.Shop!.NextRestockTick=w.Tick;
            return;
        }
        bool guard=Environment.GetEnvironmentVariable("BRIDGE_QA_DUAL_PROTECTED")=="1";
        if(w.Tick<=armed+40 && (guard ? ScopedNativeRestock.Skipped<2 : x.Fills==oldA.Fills || y.Fills==oldB.Fills))return;
        bool Same((Dictionary<string,long> Items,int Fills,long Cats) a,(Dictionary<string,long> Items,int Fills,long Cats) b) =>
          a.Fills==b.Fills && a.Cats==b.Cats && a.Items.OrderBy(p=>p.Key).SequenceEqual(b.Items.OrderBy(p=>p.Key));
        bool More((Dictionary<string,long> Items,int Fills,long Cats) a,(Dictionary<string,long> Items,int Fills,long Cats) b)=>
          a.Fills>b.Fills && a.Items.Any(e=>e.Value>b.Items.GetValueOrDefault(e.Key));
        bool pass=guard ? Same(x,oldA)&&Same(y,oldB)&&ScopedNativeRestock.Skipped>=2 :
          More(x,oldA)&&More(y,oldB)&&ScopedNativeRestock.Skipped==0;
        log($"QA_MULTI_STOCK_END pass={pass} guard={guard} hits={ScopedNativeRestock.Skipped} first {Stat(x)} second {Stat(y)}");
        done=true;
    }
}
