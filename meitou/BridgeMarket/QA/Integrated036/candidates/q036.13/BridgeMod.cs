using Meitou.Modding;
using LivingEconomyBridge.Market;

namespace LivingEconomyBridge.Meitou;

// One opt-in bridge for the 0.36 singleplayer pipeline. No test fixture or stock seeding.
public sealed class BridgeMod : IMod
{
    public void Initialize(ModContext context)
    {
        if(CatalogFreightGate.Check(context.Folder,out var pair) is {} rejected)
        {context.LogError("Catalog freight configuration refused: "+rejected);return;}
        if(ManagedJobClaims.Check(context.Folder) is {} conflict){context.LogError("Managed job configuration refused: "+conflict);return;}
        ScopedNativeRestock.TryRegister(context,context.Folder);
        DepotScope.TryRegister(context);
        if(pair is {} joint)
        {
            ScopedProcurementOrder.RegisterApproved(context,joint.Order);
            ScopedCatalogShopPorter.RegisterApproved(context,joint.Catalog);
        }
        else
        {
            ScopedProcurementOrder.Register(context);
            if(System.IO.File.Exists(System.IO.Path.Combine(context.Folder,"qa-shop-catalog.json")))ScopedCatalogShopPorter.Register(context);
            else ScopedShopPorter.Register(context);
        }
        AutoHaulRule.Register(context);
        context.Log("LivingEconomyBridge .36 candidate: one opt-in manifest; no configured feature starts by default.");
    }
}




