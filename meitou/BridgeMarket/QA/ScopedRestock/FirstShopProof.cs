using System;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Market;

internal sealed class FirstShopProof : ITickSystem
{
    const string Key="18.35:17-rebirth-INGAME", Template="51483-rebirth.mod";
    static Action<string> write=null!;
    static int target=-1, skippedBefore;
    static long catsBefore;
    static bool guarded, complete;

    internal static void Register(ModContext c)
    {
        var mode=Environment.GetEnvironmentVariable("BRIDGE_QA_FIRST_SHOP");
        if(mode!="guard" && mode!="native")return;
        guarded=mode=="guard"; write=c.Log;
        var make=typeof(TradeSystem).GetMethod("MakeShop",BindingFlags.Instance|BindingFlags.NonPublic,null,
             [typeof(World),typeof(Squad),typeof(SquadTemplate)],null);
        if(make?.ReturnType!=typeof(void))throw new NotSupportedException("MakeShop signature changed.");
        var cb=typeof(FirstShopProof).GetMethod(nameof(ObserveCreated),BindingFlags.Static|BindingFlags.NonPublic)!;
        c.Harmony.Patch(make,postfix:new HarmonyMethod(cb));
        c.AddSystem("first-shop-proof",_=>new FirstShopProof(),SystemAnchor.End);
    }

    public void SlowWorld(World w)
    {
        if(target>=0 || complete)return;
        var s=w.Squads.All.SingleOrDefault(x=>x.Shop?.Building==Key);
        if(s?.Shop is not {} sh || s.HomeInteriorShown || s.HomeBuilding?.Key!=Key ||
           s.TemplateId!=Template || s.Faction!=23 || sh.Containers.Count==0 || sh.Stock.Items.Any())return;
        if(!string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),
            NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_FIRST_SAVE")),StringComparison.OrdinalIgnoreCase))return;
        var boxes=sh.Containers.Select(i=>w.Fixtures.Find(i)?.Contents).ToArray();
        if(boxes.Any(b=>b is null || ReferenceEquals(b,sh.Stock)) || boxes.Distinct().Count()!=boxes.Length)return;
        var before=boxes.Sum(b=>b!.Items.Sum(i=>(long)i.Quantity));
        foreach(var b in boxes)b!.Items.Clear();
        if(boxes.Any(b=>b!.Items.Any()))throw new InvalidOperationException("QA stock not empty.");
        target=s.Id; catsBefore=s.Money; skippedBefore=ScopedNativeRestock.Skipped;
        s.Shop=null;
        write($"QA_FIRST_READY tick={w.Tick} removed={before} boxes={boxes.Length} stock=0 missingShop={s.Shop is null} cats={catsBefore} guard={guarded}");
    }

    static void ObserveCreated(World __0,Squad __1)
    {
        if(complete || __1.Id!=target || __1.HomeBuilding?.Key!=Key)return;
        complete=true;
        var sh=__1.Shop;
        var boxes=sh?.Containers.Select(i=>__0.Fixtures.Find(i)?.Contents).ToArray()??[];
        long units=boxes.Sum(b=>b?.Items.Sum(i=>(long)i.Quantity)??0);
        int hit=ScopedNativeRestock.Skipped-skippedBefore;
        bool resolved=boxes.Length>0 && boxes.All(b=>b is not null) && boxes.Distinct().Count()==boxes.Length;
        bool pass=resolved && (guarded?
            hit==1 && sh?.Fills==0 && units==0 && __1.Money==catsBefore :
            hit==0 && sh?.Fills==1 && units>0);
        write($"QA_FIRST_MADE pass={pass} guard={guarded} tick={__0.Tick} boxes={boxes.Length} fills={sh?.Fills} units={units} cats={__1.Money} hits={hit}");
    }
}
