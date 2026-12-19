using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

public readonly record struct ShelfAvailability(int AtCounter, int AtWarehouse)
{
    public long Total => (long)AtCounter + AtWarehouse;
}

public readonly record struct ShelfOrderView(long Id, ulong Customer, long UnitPrice,
    int AtCounter, int AtWarehouse, int InTransit, int AtPickup = 0, long PickupDeadline = 0, bool Returning = false);
public readonly record struct ShelfPorterState(long LastOrder, ShelfOrderView[] Active, int RefillInTransit);

// One shop, one SKU and one designated porter. Invoke only from a serial simulation phase.
// The adapter must supply the live inventory of each named actor and ensure that the porter is at the
// source/destination. This book never creates items; only successful inventory moves change counters.
public sealed class ShopPorterLedger
{
    private readonly SortedDictionary<long, ShelfOrderView> orders = new();
    private long next;
    private int refill;
    private long? cargoOrder;
    private SharedWarehouseReservations? sharedWarehouse;

    internal void BindWarehouse(SharedWarehouseReservations pool)
    {
        if (sharedWarehouse is not null && !ReferenceEquals(sharedWarehouse, pool))
            throw new InvalidOperationException("A seller cannot use two warehouse pools.");
        sharedWarehouse = pool;
    }

    public ShopPorterLedger(string item, ulong porter, int shelfCapacity, int refillAt)
        : this(item, porter, shelfCapacity, refillAt, 0) { }

    public ShopPorterLedger(string item, ulong porter, int shelfCapacity, int refillAt, int warehouseReserve)
    {
        if (string.IsNullOrWhiteSpace(item))
            throw new ArgumentException("Expected a stable item record ID.", nameof(item));
        if (porter == 0 || shelfCapacity <= 0 || refillAt < 0 || refillAt >= shelfCapacity)
            throw new ArgumentOutOfRangeException(nameof(refillAt), "Expected a porter and a low-water mark below shelf capacity.");
        if (warehouseReserve < 0)
            throw new ArgumentOutOfRangeException(nameof(warehouseReserve));
        WarehouseReserve = warehouseReserve;
        Item = item;
        Porter = porter;
        ShelfCapacity = shelfCapacity;
        RefillAt = refillAt;
    }

    public string Item { get; }
    public ulong Porter { get; }
    public int ShelfCapacity { get; }
    public int RefillAt { get; }
    public int RefillInTransit => refill;
    public int WarehouseReserve { get; }

    public ShelfAvailability View(Inventory shelf, Inventory warehouse)
    {
        if (ReferenceEquals(shelf, warehouse))
            return default;
        return new ShelfAvailability(
            (int)Math.Max(0, Count(shelf) - ReservedCounter()),
            (int)Math.Max(0, FreeWarehouse(warehouse) - WarehouseReservations()));
    }

    public ShelfOrderView? Order(long id) => orders.TryGetValue(id, out var o) ? o : null;

    // Accept a complete order, or none. The stock on the counter is reserved first.
    public long Reserve(ulong customer, int units, long unitPrice, Inventory shelf, Inventory warehouse)
    {
        if (customer == 0 || customer == Porter || units <= 0 || unitPrice <= 0 || orders.Count >= 4096 || next == long.MaxValue)
            return 0;
        var available = View(shelf, warehouse);
        if (units > available.Total)
            return 0;
        int now = Math.Min(available.AtCounter, units);
        long id = ++next;
        orders.Add(id, new ShelfOrderView(id, customer, unitPrice, now, units - now, 0));
        return id;
    }

    // Reserved orders take priority over topping up. One porter carries one active batch at a time.
    // The adapter provides a dedicated cargo grid/bag slot: no unrelated units of this SKU can enter it.
    public int CollectOrder(long id, ulong porter, Inventory warehouse, Inventory cargo, int limit)
    {
        if (porter != Porter || refill != 0 || (cargoOrder.HasValue && cargoOrder != id) ||
            !orders.TryGetValue(id, out var o) || o.Returning || limit <= 0 || Count(cargo) != o.InTransit)
            return 0;
        if (orders.Values.FirstOrDefault(x => x.AtWarehouse > 0).Id != id && cargoOrder != id)
            return 0;

        int moved = Move(warehouse, cargo, Math.Min(Math.Min(o.AtWarehouse, limit), FreeWarehouse(warehouse)));
        if (moved != 0)
        {
            cargoOrder = id;
            orders[id] = o with { AtWarehouse = o.AtWarehouse - moved, InTransit = o.InTransit + moved };
        }
        return moved;
    }

    public int HandOffCounter(long id, ulong customer, Inventory shelf, Inventory destination,
        int limit, ref long buyerMoney, ref long sellerMoney)
    {
        if (!TryCustomer(id, customer, out var o))
            return 0;
        int moved = PaidMove(shelf, destination, Math.Min(o.AtCounter, limit), o.UnitPrice, ref buyerMoney, ref sellerMoney);
        Store(o with { AtCounter = o.AtCounter - moved });
        return moved;
    }

    public int HandOffCargo(long id, ulong customer, ulong porter, Inventory cargo, Inventory destination,
        int limit, ref long buyerMoney, ref long sellerMoney)
    {
        if (porter != Porter || cargoOrder != id || !TryCustomer(id, customer, out var o) || o.Returning || Count(cargo) != o.InTransit)
            return 0;
        int moved = PaidMove(cargo, destination, Math.Min(o.InTransit, limit), o.UnitPrice, ref buyerMoney, ref sellerMoney);
        var remaining = o with { InTransit = o.InTransit - moved };
        if (remaining.InTransit == 0)
            cargoOrder = null;
        Store(remaining);
        return moved;
    }

    // The box is dedicated to these orders. If someone loots or adds this SKU, stop
    // selling from it rather than attributing one customer's stock to another.
    public bool PickupMatches(Inventory pickup) => (long)Count(pickup) == orders.Values.Sum(x => (long)x.AtPickup);

    public int StagePickup(long id, ulong porter, Inventory cargo, Inventory pickup, int limit) =>
        StagePickup(id, porter, cargo, pickup, limit, 0);

    public int StagePickup(long id, ulong porter, Inventory cargo, Inventory pickup, int limit, long pickupDeadline)
    {
        if (porter != Porter || cargoOrder != id || !orders.TryGetValue(id, out var o) || o.Returning || pickupDeadline < 0 ||
            Count(cargo) != o.InTransit || !PickupMatches(pickup))
            return 0;
        int moved = Move(cargo, pickup, Math.Min(o.InTransit, limit));
        var remaining = o with
        {
            InTransit = o.InTransit - moved, AtPickup = o.AtPickup + moved,
            PickupDeadline = moved > 0 && o.PickupDeadline == 0 ? pickupDeadline : o.PickupDeadline
        };
        if (remaining.InTransit == 0)
            cargoOrder = null;
        Store(remaining);
        return moved;
    }

    public int HandOffPickup(long id, ulong customer, Inventory pickup, Inventory destination,
        int limit, ref long buyerMoney, ref long sellerMoney) =>
        HandOffPickup(id, customer, pickup, destination, limit, ref buyerMoney, ref sellerMoney, 0);

    public int HandOffPickup(long id, ulong customer, Inventory pickup, Inventory destination,
        int limit, ref long buyerMoney, ref long sellerMoney, long now)
    {
        if (!TryCustomer(id, customer, out var o) || o.Returning || PickupExpired(o, now) || !PickupMatches(pickup))
            return 0;
        int moved = PaidMove(pickup, destination, Math.Min(o.AtPickup, limit), o.UnitPrice, ref buyerMoney, ref sellerMoney);
        int left = o.AtPickup - moved;
        Store(o with { AtPickup = left, PickupDeadline = left == 0 ? 0 : o.PickupDeadline });
        return moved;
    }

    public static bool PickupExpired(ShelfOrderView order, long now) =>
        order.PickupDeadline > 0 && now >= order.PickupDeadline && order.AtPickup > 0 &&
        order.AtCounter == 0 && order.AtWarehouse == 0 && order.InTransit == 0;

    public int CollectExpiredPickup(long id, ulong porter, Inventory pickup, Inventory cargo, int limit, long now)
    {
        if (porter != Porter || refill != 0 || cargoOrder.HasValue || Count(cargo) != 0 ||
            !orders.TryGetValue(id, out var order) || !PickupExpired(order, now) || !PickupMatches(pickup))
            return 0;
        int moved = Move(pickup, cargo, Math.Min(order.AtPickup, limit));
        if (moved > 0)
        {
            cargoOrder = id;
            orders[id] = order with { AtPickup = order.AtPickup - moved, InTransit = moved, Returning = true };
        }
        return moved;
    }

    public int DeliverExpiredPickup(long id, ulong porter, Inventory cargo, Inventory warehouse)
    {
        if (porter != Porter || cargoOrder != id || !orders.TryGetValue(id, out var order) ||
            !order.Returning || Count(cargo) != order.InTransit)
            return 0;
        int moved = Move(cargo, warehouse, order.InTransit);
        int remaining = order.InTransit - moved;
        if (remaining == 0)
            cargoOrder = null;
        Store(order with { InTransit = remaining, Returning = remaining != 0 });
        return moved;
    }

    public int DesiredRefill(Inventory shelf, Inventory warehouse)
    {
        int count = Count(shelf);
        if (count > RefillAt || refill != 0 || cargoOrder.HasValue || orders.Values.Any(o => o.AtWarehouse > 0))
            return 0;
        return Math.Min(ShelfCapacity - count, View(shelf, warehouse).AtWarehouse);
    }

    public int CollectRefill(ulong porter, Inventory shelf, Inventory warehouse, Inventory cargo, int limit)
    {
        if (porter != Porter || refill != 0 || cargoOrder.HasValue || Count(cargo) != 0)
            return 0;
        refill = Move(warehouse, cargo, Math.Min(DesiredRefill(shelf, warehouse), limit));
        return refill;
    }

    public int DeliverRefill(ulong porter, Inventory cargo, Inventory shelf)
    {
        if (porter != Porter || refill <= 0 || Count(cargo) != refill)
            return 0;
        int moved = Move(cargo, shelf, Math.Min(refill, Math.Max(0, ShelfCapacity - Count(shelf))));
        refill -= moved;
        return moved;
    }

    // No charge for a lost shipment. Only the adapter may report an observed loss, e.g.
    // a dead porter or a destroyed shipment. It must not infer loss just from unloading a map zone.
    public bool ReportCargoLost(ulong porter)
    {
        if (porter != Porter || (refill == 0 && !cargoOrder.HasValue))
            return false;
        if (cargoOrder is long id && orders.TryGetValue(id, out var order))
            Store(order with { InTransit = 0, AtWarehouse = 0, AtCounter = 0, Returning = false });
        cargoOrder = null;
        refill = 0;
        return true;
    }

    public bool Cancel(long id, ulong customer)
    {
        if (!TryCustomer(id, customer, out var o) || o.InTransit != 0 || o.AtPickup != 0)
            return false;
        return orders.Remove(id);
    }

    public int ReturnCargo(long id, ulong customer, ulong porter, Inventory cargo, Inventory warehouse)
    {
        if (porter != Porter || cargoOrder != id || !TryCustomer(id, customer, out var o) || o.Returning || Count(cargo) != o.InTransit)
            return 0;
        int moved = Move(cargo, warehouse, o.InTransit);
        int transit = o.InTransit - moved;
        if (transit == 0)
        {
            cargoOrder = null;
            Store(o with { InTransit = 0, AtWarehouse = 0, AtCounter = 0 });
        }
        else
            orders[id] = o with { InTransit = transit };
        return moved;
    }

    public ShelfPorterState Save() => new(next, orders.Values.ToArray(), refill);

    // Contains reservations only, not stock. The game restores the physical inventories separately.
    // Reject malformed state in full; never clear a pending batch and silently start it again.
    public bool Restore(ShelfPorterState input)
    {
        if (input.LastOrder < 0 || input.RefillInTransit < 0 || input.RefillInTransit > ShelfCapacity ||
            input.Active is null || input.Active.Length > 4096 ||
            input.Active.GroupBy(o => o.Id).Any(group => group.Count() != 1))
            return false;
        long? inFlight = null;
        foreach (var o in input.Active)
        {
            if (o.Id <= 0 || o.Id > input.LastOrder || o.Customer == 0 || o.Customer == Porter ||
                o.UnitPrice <= 0 || o.AtCounter < 0 || o.AtWarehouse < 0 || o.InTransit < 0 || o.AtPickup < 0 || o.PickupDeadline < 0 ||
                (o.Returning && (o.InTransit == 0 || o.AtWarehouse != 0 || o.AtCounter != 0 || o.PickupDeadline == 0)) ||
                (long)o.AtCounter + o.AtWarehouse + o.InTransit + o.AtPickup is <= 0 or > int.MaxValue)
                return false;
            if (o.InTransit > 0)
            {
                if (inFlight.HasValue || input.RefillInTransit != 0)
                    return false;
                inFlight = o.Id;
            }
        }
        orders.Clear();
        foreach (var o in input.Active)
            orders.Add(o.Id, o);
        next = input.LastOrder;
        refill = input.RefillInTransit;
        cargoOrder = inFlight;
        return true;
    }

    private bool TryCustomer(long id, ulong customer, out ShelfOrderView o) =>
        orders.TryGetValue(id, out o) && o.Customer == customer;

    private void Store(ShelfOrderView o)
    {
        if (o.AtCounter == 0 && o.AtWarehouse == 0 && o.InTransit == 0 && o.AtPickup == 0)
            orders.Remove(o.Id);
        else
            orders[o.Id] = o;
    }

    private long ReservedCounter() => orders.Values.Sum(x => (long)x.AtCounter);
    internal long WarehouseReservations() => orders.Values.Sum(x => (long)x.AtWarehouse);
    private int FreeWarehouse(Inventory warehouse) => (int)Math.Max(0,
        (long)Count(warehouse) - WarehouseReserve - (sharedWarehouse?.KeepForOtherShops(this) ?? 0));
    private static System.Collections.Generic.IEnumerable<Inventory> Grids(Inventory root)
    {
        yield return root;
        if(root.Backpack?.Contents is {} worn && !ReferenceEquals(worn,root))yield return worn;
    }

    private int Count(Inventory inventory) =>
        (int)Math.Min(int.MaxValue, Grids(inventory).SelectMany(x=>x.Items)
            .Where(x=>x.Record==Item).Sum(x=>(long)Math.Max(0,x.Quantity)));

    private int Move(Inventory src,Inventory dst,int units)
    {
        if(units<=0)return 0;
        var sources=Grids(src).ToArray();var destinations=Grids(dst).ToArray();
        if(sources.Any(s=>destinations.Any(d=>ReferenceEquals(s,d))))return 0;
        int moved=0;
        foreach(var grid in sources)
            foreach(var lot in grid.Items.Where(x=>x.Record==Item).ToArray())
            {
                moved+=InventoryTransfer.TryMoveUpTo(grid,lot,dst,units-moved);
                if(moved==units)return moved;
            }
        return moved;
    }

    private int PaidMove(Inventory src, Inventory dst, int units, long price, ref long buyerMoney, ref long sellerMoney)
    {
        if (units <= 0 || buyerMoney < 0 || sellerMoney < 0)
            return 0;
        long affordable = Math.Min(buyerMoney / price, (long.MaxValue - sellerMoney) / price);
        int moved = Move(src, dst, (int)Math.Min(units, affordable));
        long cost = moved * price;
        buyerMoney -= cost;
        sellerMoney += cost;
        return moved;
    }
}
