using System;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only disables the native free-irrigation shortcut for exactly managed farms.
/// The game still owns rainfall, inputs, formula, drought and existing progress.
/// Not an offscreen worker simulator and never generates produce.
internal static class ScopedFarmIrrigation
{
    static Func<World,string,bool>? scope;
    internal static bool Install(ModContext c,Func<World,string,bool> ownsExactFarm)
    {
        const BindingFlags Internal=BindingFlags.Instance|BindingFlags.NonPublic;
        var signature=new[]{typeof(World),typeof(Machine),typeof(float),typeof(bool)};
        var tick=typeof(ProductionSystem).GetMethod("FarmTick",Internal,null,signature,null);
        var catchup=typeof(ProductionSystem).GetMethod("TimeSkip",Internal,null,signature,null);
        var before=typeof(ScopedFarmIrrigation).GetMethod(nameof(Before),BindingFlags.Static|BindingFlags.NonPublic);
        if(tick?.ReturnType!=typeof(void)||catchup?.ReturnType!=typeof(void)||before is null)return false;
        c.Harmony.Patch(tick,prefix:new HarmonyMethod(before));
        c.Harmony.Patch(catchup,prefix:new HarmonyMethod(before));
        Volatile.Write(ref scope,ownsExactFarm);
        return true;
    }
    static void Before(World __0,Machine __1,ref bool __3)
    {
        if(__3&&__1.Farm is not null&&__1.Inputs.Length>0&&
           ReferenceEquals(__0.Machines.Find(__1.Site),__1)&&Volatile.Read(ref scope)?.Invoke(__0,__1.Site)==true)
           __3=false;
    }
}