using System;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Kidnap;

namespace LivingEconomyBridge.ConnectedOrder;

/// v0.36.0 arrival recheck. The finder obeys IStorageFilter, while a cached
/// Food / LootFood target on arrival does not ask again. No global hunger,
/// food rules, money, or inventory mutation by this guard.
internal static class NativeFoodArrivalGuard
{
    static Func<World,CharacterId,string,bool>? blocks;
    static MethodInfo? nativeLost,targetKey;
    static Action<string>? trace;
    static int failOnce;
    internal static bool Install(ModContext c,Func<World,CharacterId,string,bool> blocksExactVault)
    {
        const BindingFlags PrivateInstance=BindingFlags.NonPublic|BindingFlags.Instance;
        const BindingFlags PrivateStatic=BindingFlags.NonPublic|BindingFlags.Static;
        var t=typeof(TownDutySystem);
        var step=t.GetMethod("StepFood",PrivateInstance,null,[typeof(World),typeof(TownDuty),typeof(int),typeof(CharacterCold)],null);
        var key=t.GetMethod("TargetKey",PrivateStatic,null,[typeof(TownDuty)],null);
        var lost=key is null?null:t.GetMethod("Lost",PrivateInstance,null,[typeof(World),typeof(TownDuty),typeof(int),key.ReturnType],null);
        var prefix=typeof(NativeFoodArrivalGuard).GetMethod(nameof(BeforeStep),PrivateStatic);
        if(step?.ReturnType!=typeof(bool)||lost?.ReturnType!=typeof(bool)||key is null||prefix is null)return false;
        nativeLost=lost;targetKey=key;trace=c.Log;
        Volatile.Write(ref blocks,blocksExactVault);
        c.Harmony.Patch(step,prefix:new HarmonyMethod(prefix));
        return true;
    }
    static bool BeforeStep(TownDutySystem __instance,World __0,TownDuty __1,int __2,ref bool __result)
    {
        if(__1.Kind is not (TownDutyKind.Food or TownDutyKind.LootFood)||__1.Target is not {} site||
           Volatile.Read(ref blocks)?.Invoke(__0,__1.Member,site)!=true)return true;
        try
        {
            // Use the ordinary abandoned-target path, not per-tick pausing and
            // not writing a substitute target. Unrelated food errands are native.
            __result=(bool)nativeLost!.Invoke(__instance,[__0,__1,__2,targetKey!.Invoke(null,[__1])])!;
            trace?.Invoke($"ESCROW_NATIVE_FOOD_DENIED tick={__0.Tick} site={site} member={__1.Member} kind={__1.Kind}");
        }
        catch(Exception e) when(e is TargetInvocationException or ArgumentException or InvalidOperationException)
        {
            // Do not allow this already-attested vault to be drained if a
            // future build disagrees with teardown; fail this checkout closed.
            if(Interlocked.Exchange(ref failOnce,1)==0)trace?.Invoke("ESCROW_NATIVE_FOOD_TEARDOWN_FAILED "+e.GetBaseException().GetType().Name);
            __result=false;
        }
        return false;
    }
}