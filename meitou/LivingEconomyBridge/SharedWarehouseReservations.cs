using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.Meitou;

// One physical warehouse/SKU, several sellers. Each order stays in its own existing save record;
// the sum is rebuilt from those records, never from fake stock or a second saved inventory.
public sealed class SharedWarehouseReservations(int floor)
{
    private readonly Dictionary<ShopPorterLedger, bool> shops = new();
    public int Floor { get; } = floor >= 0 ? floor : throw new ArgumentOutOfRangeException(nameof(floor));

    public void Attach(ShopPorterLedger shop, bool canVerify)
    {
        ArgumentNullException.ThrowIfNull(shop);
        if (shop.WarehouseReserve != Floor ||
            shops.Keys.Any(other => !string.Equals(other.Item, shop.Item, StringComparison.Ordinal)))
            throw new InvalidOperationException("A warehouse pool requires a consistent reserve and item.");
        shop.BindWarehouse(this);
        shops[shop] = canVerify;
    }

    internal long KeepForOtherShops(ShopPorterLedger shop) => shops.Values.Any(valid => !valid)
        ? int.MaxValue : shops.Keys.Where(other => !ReferenceEquals(other, shop)).Sum(other => other.WarehouseReservations());
}
