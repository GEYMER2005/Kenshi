using Meitou.Modding;
using LivingEconomyBridge.Market;

namespace LivingEconomyBridge.Meitou;

// One opt-in bridge for the 0.36 singleplayer pipeline. No test fixture or stock seeding.
public sealed class BridgeMod : IMod
{
    public void Initialize(ModContext context)
    {
        ScopedNativeRestock.TryRegister(context,context.Folder);
        DepotScope.TryRegister(context);
        ScopedProcurementOrder.Register(context);
        ScopedShopPorter.Register(context);
        AutoHaulRule.Register(context);
        context.Log("LivingEconomyBridge .36 candidate: one opt-in manifest; no configured feature starts by default.");
    }
}
