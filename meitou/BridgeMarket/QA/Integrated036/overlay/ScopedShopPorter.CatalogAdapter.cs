using System.Linq;
using Meitou.Simulation;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

internal sealed partial class ScopedShopPorter
{
    internal bool CatalogIsCorrupt => corrupt;
    internal void CatalogFlagCorrupt()
    {
        corrupt=true;status.Offer=null;
        attachedWarehouse?.Attach(ledger,canVerify:false);
    }

    internal void RefreshCatalog(World world)
    {
        status.Offer = enabled && !corrupt && Orders && LocalOnly(world) &&
            Seller(world) is {} seller && Stock(world,seller.Id,out var cs,out var ws)
              ? new PorterOffer(ledger.View(cs,ws),revision,orderNote) : null;
    }

    internal bool CatalogHasCustomer(ulong id) => ledger.Save().Active.Any(o=>o.Customer==id);
    internal CatalogTransportKey? CatalogPending(World w,bool permitRefill)
    {
        if(!enabled || corrupt || status.Offer is null)return null;
        var state=ledger.Save();
        if(state.RefillInTransit>0)return new(settings.Item,CatalogTransportKind.Refill,0);
        var order=state.Active.FirstOrDefault(o=>o.InTransit>0);
        if(order.Id!=0)return new(settings.Item,CatalogTransportKind.Order,order.Id);
        order=state.Active.FirstOrDefault(o=>o.AtWarehouse>0);
        if(order.Id!=0)return new(settings.Item,CatalogTransportKind.Order,order.Id);
        if(permitRefill && Seller(w) is {} seller && Stock(w,seller.Id,out var shelf,out var warehouse) && ledger.DesiredRefill(shelf,warehouse)>0)
            return new(settings.Item,CatalogTransportKind.Refill,0);
        return null;
    }

    internal int CatalogInTransit()
    {
        var state=ledger.Save();
        return state.RefillInTransit+state.Active.Sum(row=>row.InTransit);
    }

    internal bool CatalogOwns(CatalogTransportKey key, bool canBeIdleRefill) =>
        key.Item==settings.Item && (key.Kind==CatalogTransportKind.Order
          ? ledger.Order(key.OrderId) is {} row && (row.AtWarehouse>0 || row.InTransit>0)
          : key.Kind==CatalogTransportKind.Refill && key.OrderId==0 && (ledger.RefillInTransit>0 || canBeIdleRefill));
}


