using System;
using System.Reflection;
using System.Linq;
using System.Threading;
using HarmonyLib;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only for a dedicated inventory carrying a live, exactly attested lease.
/// Bridge custody moves use their own verified pathway, not these UI commands.
internal static class NativePrivateVaultAccess
{
    static Func<World,string,bool>? protectedSite;
    static MethodInfo? returnHeld;
    static Action<string>? trace;
    internal static bool Install(ModContext c,Func<World,string,bool> isCurrentlyProtected)
    {
        const BindingFlags Instance=BindingFlags.Instance|BindingFlags.NonPublic;
        var prod=typeof(ProductionSystem);
        var held=prod.Assembly.GetType("Meitou.Simulation.Player.HeldItems",false);
        var take=prod.GetMethod("Take",Instance,null,[typeof(World),typeof(TakeFromMachine)],null);
        var put=prod.GetMethod("Put",Instance,null,[typeof(World),typeof(PutInMachine)],null);
        var lift=held?.GetMethod("LiftFromSite",Instance,null,[typeof(World),typeof(PlayerSeat),typeof(LiftItem)],null);
        var place=held?.GetMethod("Place",Instance,null,[typeof(World),typeof(PlayerSeat),typeof(PlaceHeld)],null);
        var back=held?.GetMethod("ReturnHeldItem",Instance,null,[typeof(World),typeof(PlayerSeat)],null);
        if(new[]{take,put,lift,place,back}.Any(x=>x?.ReturnType!=typeof(void)))return false;
        var helper=typeof(NativePrivateVaultAccess);
        void Patch(MethodInfo m,string prefix)=>c.Harmony.Patch(m,prefix:new HarmonyMethod(helper.GetMethod(prefix,BindingFlags.Static|BindingFlags.NonPublic)!));
        returnHeld=back;trace=c.Log;
        Patch(take!,nameof(BeforeTake));
        Patch(put!,nameof(BeforePut));
        Patch(lift!,nameof(BeforeLift));
        Patch(place!,nameof(BeforePlace));
        Volatile.Write(ref protectedSite,isCurrentlyProtected);return true;
    }
    static bool Deny(World w,string site,string way)
    {
        if(Volatile.Read(ref protectedSite)?.Invoke(w,site)!=true)return false;
        trace?.Invoke($"ESCROW_NATIVE_MANUAL_DENIED tick={w.Tick} action={way} site={site}");
        return true;
    }
    static bool BeforeTake(World __0,TakeFromMachine __1)=>!Deny(__0,__1.Site,"click-take");
    static bool BeforePut(World __0,PutInMachine __1)=>!Deny(__0,__1.Site,"click-put");
    static bool BeforeLift(World __0,LiftItem __2)=>__2.From.Holder!=ItemHolder.Site||!Deny(__0,__2.From.Site,"lift");
    static bool BeforePlace(object __instance,World __0,PlayerSeat __1,PlaceHeld __2)
    {
        if(__2.Into.Holder!=ItemHolder.Site||!Deny(__0,__2.Into.Site,"put-or-swap"))return true;
        // Never eat the item from the cursor. Return it through the ordinary
        // engine path unmodified; no special route into the escrow.
        returnHeld!.Invoke(__instance,[__0,__1]);
        return false;
    }
}