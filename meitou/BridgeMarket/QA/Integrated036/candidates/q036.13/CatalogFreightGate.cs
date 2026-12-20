using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using LivingEconomyBridge.Market;

namespace LivingEconomyBridge.Meitou;

internal sealed record ApprovedCatalogFreight(ShopCatalogSettings Catalog, ScopedProcurementOrder Order);

internal static class CatalogFreightGate
{
    internal static string? Check(string folder,out ApprovedCatalogFreight? approved)
    {
        approved=null;
        bool Exists(string name)=>File.Exists(Path.Combine(folder,name));
        const string marker="qa-catalog-freight.json";
        bool catalog=Exists("qa-shop-catalog.json"), order=Exists("procurement-order.json");
        bool other=new[]{"procurement-orders.json","qa-shop-porter.json","qa-shop-porters.json","auto-haul.json"}.Any(Exists);
        if(!Exists(marker))return catalog && (order||other) ? "Catalog freight requires explicit version-1 opt-in and one singular order." : null;
        if(!catalog || !order || other)return "Catalog freight requires a catalog and one singular order, without other worker-role configurations.";
        try
        {
            string markerPath=Path.Combine(folder,marker);
            if(new FileInfo(markerPath).Length>256)throw new InvalidDataException("Catalog freight marker too large.");
            using var json=JsonDocument.Parse(File.ReadAllText(markerPath));
            if(json.RootElement.ValueKind!=JsonValueKind.Object || json.RootElement.EnumerateObject().Count()!=1 ||
                !json.RootElement.TryGetProperty("Version",out var version) || version.ValueKind!=JsonValueKind.Number ||
                !version.TryGetInt32(out int n) || n!=1)throw new InvalidDataException("Expected version-1 catalog freight marker.");
            var c=ScopedCatalogShopPorter.ReadConfig(folder,allowSingularFreight:true);
            var orders=ScopedProcurementOrder.ReadOrders(folder,strictSingle:true);
            if(c is null || orders is not [{ } o])throw new InvalidDataException("Missing exact catalog or singular freight.");
            var compare=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
            if(MultiRouteGuard.NormalizeSaveFolder(c.SaveFolder) is not {} p ||
               !string.Equals(c.SaveFolder,p,compare) || !string.Equals(o.SaveFolder,p,compare))
                throw new InvalidDataException("Catalog and freight must share one exact normalized save folder.");
            if(o.StableCarrier==0 || o.StableCarrier==c.Porter || o.StableCarrier==c.Seller)
                throw new InvalidDataException("Catalog porter, seller and freight carrier must be distinct stable actors.");
            if(o.OffscreenApproach is null || o.ReorderAt is not null || o.DispatchLoadedCargo ||
               o.SupplierRadius is not null || o.OfflineCoverageTicks is not null)
                throw new InvalidDataException("Catalog freight permits only a paid one-shot route.");
            if(!string.Equals(o.DestinationSite,c.WarehouseSite,StringComparison.Ordinal) ||
               !c.Items.Any(i=>i.Item==o.Item) || o.ShopBuilding==c.CounterSite || o.ShopBuilding==c.WarehouseSite)
                throw new InvalidDataException("Freight must supply a catalog SKU to the exact catalog warehouse, not its counter.");
            var scopes=DepotScope.ReadConfigs(folder);
            if(scopes.Count(d=>string.Equals(d.SaveFolder,p,compare) && d.Site==c.WarehouseSite &&
                c.Items.All(i=>d.Accepts(i.Item)))!=1)
                throw new InvalidDataException("Expected one exact restore scope accepting the catalog warehouse's SKUs.");
            approved=new(c,o);
            return null;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or ArgumentException or NotSupportedException)
        {return ex.Message;}
    }
}
