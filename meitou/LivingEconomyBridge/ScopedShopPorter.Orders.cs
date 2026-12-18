using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

internal sealed partial class ScopedShopPorter
{
    private long revision;
    private string orderNote = "Выбери покупателя у торговца.";
    private bool Orders => settings.Seller != 0;
    private bool LocalOnly(World world) => world.Settings.Server is null && world.Players.Seats.Count == 1;

    private (CharacterId Id, Squad Squad)? Seller(World world)
    {
        if (!Orders || !LocalOnly(world))
            return null;
        var id = world.LastingIds.Find(new LastingId(settings.Seller));
        var chars = world.Characters;
        return chars.TryResolveNext(id, out int slot) && chars.IsAlive(id) &&
            chars.Cold(slot) is { IsPlayer: false, InCombat: false } seller &&
            world.Squads.Find(seller.SquadId) is { Shop: { } shop } squad && squad.Leader == id &&
            (settings.NativeShopBuilding is null || (shop.Building == settings.NativeShopBuilding &&
                squad.HomeBuilding?.Key == settings.NativeShopBuilding && squad.TemplateId == settings.NativeShopTemplate &&
                squad.Faction == settings.NativeShopFaction)) &&
            world.Buildings.Find(settings.CounterSite)?.Owner == seller.Faction
                ? (id, squad) : null;
    }

    private Inventory? Buyer(World world, CharacterId id, CharacterId seller)
    {
        var chars = world.Characters;
        if (!chars.TryResolveNext(id, out int slot) || !chars.IsAlive(id) ||
            chars.Cold(slot) is not { IsPlayer: true, InCombat: false, Inventory: { } bag } ||
            !chars.TryResolveNext(seller, out int shopSlot) || world.RegardsEnemy(id, seller) ||
            world.RegardsEnemy(seller, id) ||
            Vector3.Distance(chars.Next[slot].Position, chars.Next[shopSlot].Position) > settings.AccessRange ||
            world.Machines.Find(settings.CounterSite) is not { } counter ||
            Vector3.Distance(chars.Next[slot].Position, counter.Position) > settings.AccessRange)
            return null;
        return bag;
    }

    private bool Stock(World world, CharacterId seller, out Inventory shelf, out Inventory warehouse)
    {
        shelf = warehouse = null!;
        if (!world.Characters.TryResolveNext(seller, out int slot) || world.Characters.Cold(slot) is not { } c ||
            OwnedStorage(world, settings.CounterSite, c.Faction, settings.Item) is not { Storage: { } counter } ||
            OwnedStorage(world, settings.WarehouseSite, c.Faction, settings.Item) is not { Storage: { } store } ||
            ReferenceEquals(counter, store))
            return false;
        (shelf, warehouse) = (counter, store);
        return true;
    }

    private Machine? Pickup(World world, int owner)
    {
        if (settings.PickupSite is not { } site ||
            OwnedStorage(world, site, owner, settings.Item) is not { Storage: { } box } pickup ||
            world.Machines.Find(settings.CounterSite) is not { Storage: { } shelf } counter ||
            world.Machines.Find(settings.WarehouseSite) is not { Storage: { } stock } ||
            ReferenceEquals(box, shelf) || ReferenceEquals(box, stock) ||
            !Near(pickup.Position, counter.Position))
            return null;
        return pickup;
    }

    private IReadOnlyDictionary<CharacterId, ShelfOrderView>? PickupOffers(World world)
    {
        if (settings.PickupSite is null)
            return null;
        var ready = new Dictionary<CharacterId, ShelfOrderView>();
        foreach (var order in ledger.Save().Active.Where(o => o.AtPickup > 0 && !o.Returning && !ShopPorterLedger.PickupExpired(o, GameMinute(world))))
        {
            var id = world.LastingIds.Find(new LastingId(order.Customer));
            if (!id.IsNone) ready.TryAdd(id, order);
        }
        return ready;
    }

    // GameHours is saved, unlike the load-local tick counter. One in-game day for collection.
    private static long GameMinute(World world) => (long)Math.Floor(world.GameHours * 60);

    private bool Near(Vector3 from, Vector3 to) =>
        Vector3.DistanceSquared(from, to) <= settings.AccessRange * settings.AccessRange;

    private void Claim(World world, PorterClaimCommand command)
    {
        if (command.Seat != 0 || command.Counter != settings.CounterSite || ledger.Order(command.OrderId) is not { AtPickup: > 0 } order ||
            world.LastingIds.Find(new LastingId(order.Customer)) != command.Buyer)
            return;
        var chars = world.Characters;
        if (Seller(world) is not { } merchant || Buyer(world, command.Buyer, merchant.Id) is not { } bag ||
            Pickup(world, merchant.Squad.Faction) is not { Storage: { } box } pickup ||
            !chars.TryResolveNext(command.Buyer, out int slot) || !Near(chars.Next[slot].Position, pickup.Position))
        {
            Note("Подойди назначенным бойцом к ящику.", "pickup claimant out of reach or box unavailable");
            return;
        }
        if (order.Returning || ShopPorterLedger.PickupExpired(order, GameMinute(world)))
        {
            Note("Срок выдачи истёк, товар возвращается.", "expired pickup claim refused");
            return;
        }
        if (!ledger.PickupMatches(box))
        {
            Note("Запас в ящике не совпадает. Выдача закрыта.", "pickup inventory no longer matches reservations");
            return;
        }
        long buyerFunds = world.Player.Money, sellerFunds = merchant.Squad.Money;
        int sent = ledger.HandOffPickup(order.Id, order.Customer, box, bag, order.AtPickup, ref buyerFunds, ref sellerFunds, GameMinute(world));
        world.Player.Money = buyerFunds;
        merchant.Squad.Money = sellerFunds;
        if (sent > 0)
            Note($"Выдано из ящика: {sent}.", $"order {order.Id}: handed off {sent} from pickup; paid {sent * order.UnitPrice}");
        else
            Note("Нет места или не хватает катов.", "pickup handoff moved no stock");
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        if (!enabled || corrupt || !Orders || !LocalOnly(world))
            return;
        foreach (var claim in commands.OfType<PorterClaimCommand>())
            Claim(world, claim);
        foreach (var command in commands.OfType<PorterOrderCommand>())
        {
            if (command.Seat != 0 || command.Counter != settings.CounterSite || command.Quote != revision || command.Quantity is <= 0 or > 1000)
                continue;
            if (Seller(world) is not { } merchant || Buyer(world, command.Buyer, merchant.Id) is not { } bag ||
                !Stock(world, merchant.Id, out var shelf, out var warehouse))
            {
                Note("Подойди выбранным бойцом к торговцу.", "buyer out of reach");
                continue;
            }
            var available = ledger.View(shelf, warehouse);
            if (available.AtCounter != command.AtCounter || available.AtWarehouse != command.AtWarehouse)
            {
                Note("Запас изменился. Проверь заказ.", "stock changed");
                continue;
            }
            var carrier = world.LastingIds.Find(new LastingId(settings.Porter));
            int wantedFromStore = Math.Max(0, command.Quantity - available.AtCounter);
            if (wantedFromStore != 0 && settings.PickupSite is not null &&
                (Pickup(world, merchant.Squad.Faction) is not { Storage: { } pickup } || !ledger.PickupMatches(pickup)))
            {
                Note("Ящик выдачи пока недоступен.", "pickup unavailable before new reservation");
                continue;
            }
            if (world.Player.Money / settings.UnitPrice < command.Quantity ||
                (wantedFromStore != 0 && (carrier.IsNone || !world.Characters.IsAlive(carrier))))
            {
                Note("Не хватает катов или грузчик недоступен.", "funds or porter unavailable");
                continue;
            }
            ulong customer = world.LastingIds.GetOrGive(command.Buyer).Value;
            if (ledger.Save().Active.Any(o => o.Customer == customer))
            {
                Note("У бойца уже есть заказ.", "customer already has an order");
                continue;
            }
            long id = ledger.Reserve(customer, command.Quantity, settings.UnitPrice, shelf, warehouse);
            if (id == 0)
                continue;
            revision++;
            long buyerFunds = world.Player.Money, sellerFunds = merchant.Squad.Money;
            int sent = ledger.HandOffCounter(id, customer, shelf, bag, command.Quantity, ref buyerFunds, ref sellerFunds);
            world.Player.Money = buyerFunds;
            merchant.Squad.Money = sellerFunds;
            // Do not block stock indefinitely if the selected character couldn't fit the full counter portion.
            if (sent < command.Quantity - wantedFromStore)
            {
                ledger.Cancel(id, customer);
                Note($"Выдано {sent}. Остальное не влезло.", $"order {id}: counter {sent}, remaining reservation released");
            }
            else
                Note($"Выдано {sent}. Со склада: {wantedFromStore}.", $"order {id}: counter {sent}, warehouse {wantedFromStore}");
        }
    }

    private bool ProcessOrder(World world, int slot, Inventory cargo, Machine warehouse)
    {
        var pending = ledger.Save().Active;
        if (pending.Length == 0)
            return false;
        if (Seller(world) is not { } merchant)
            return pending.Any(o => o.AtWarehouse > 0 || o.InTransit > 0);
        var pickup = Pickup(world, merchant.Squad.Faction);
        var order = pending.FirstOrDefault(o => o.InTransit > 0);
        bool inTransit = order.Id != 0;
        if (!inTransit && pickup?.Storage is { } storage && ledger.PickupMatches(storage))
            order = pending.FirstOrDefault(o => ShopPorterLedger.PickupExpired(o, GameMinute(world)));
        bool expired = !inTransit && order.Id != 0;
        if (!inTransit && !expired)
            order = pending.FirstOrDefault(o => o.AtWarehouse > 0);
        // Parked orders do not keep the porter busy or prevent the next order/refill.
        if (order.Id == 0)
            return false;
        var customer = world.LastingIds.Find(new LastingId(order.Customer));
        var characters = world.Characters;
        var bag = Buyer(world, customer, merchant.Id);
        var position = characters.Next[slot].Position;
        if (order.Returning)
        {
            if (!Near(position, warehouse.Position)) Walk(world, slot, warehouse.Position);
            else
            {
                int put = ledger.DeliverExpiredPickup(order.Id, settings.Porter, cargo, warehouse.Storage!);
                if (put > 0)
                    Note($"На склад возвращено: {put}.", $"order {order.Id}: returned {put} unpaid to warehouse");
            }
            return true;
        }
        if (expired)
        {
            if (pickup is not { Storage: { } expiredBox } || !ledger.PickupMatches(expiredBox))
                return false; // Missing/stolen pickup cannot create stock or block unrelated refill.
            if (!Near(position, pickup.Position)) Walk(world, slot, pickup.Position);
            else
            {
                int took = ledger.CollectExpiredPickup(order.Id, settings.Porter, expiredBox, cargo, settings.Batch, GameMinute(world));
                if (took > 0)
                    Note($"Грузчик возвращает {took} на склад.", $"order {order.Id}: collected {took} expired units for return");
                else return false;
            }
            return true;
        }
        if (!inTransit)
        {
            if (bag is null && (pickup?.Storage is not { } drop || !ledger.PickupMatches(drop)))
                return true;
            if (!Near(position, warehouse.Position))
            {
                Walk(world, slot, warehouse.Position);
                return true;
            }
            int took = ledger.CollectOrder(order.Id, settings.Porter, warehouse.Storage!, cargo, settings.Batch);
            if (took > 0)
                Note($"Грузчик несёт {took}.", $"order {order.Id}: collected {took} into porter inventory");
            return true;
        }

        // Preserve the usual direct handoff when the customer stayed. If the bag or purse blocks
        // the transfer, keep the residual physically in the box rather than stalling behind it.
        if (bag is not null && characters.TryResolveNext(customer, out int buyerSlot))
        {
            var target = characters.Next[buyerSlot].Position;
            if (!Near(position, target))
            {
                Walk(world, slot, target);
                return true;
            }
            long buyerFunds = world.Player.Money, sellerFunds = merchant.Squad.Money;
            int sent = ledger.HandOffCargo(order.Id, order.Customer, settings.Porter, cargo, bag, settings.Batch,
                ref buyerFunds, ref sellerFunds);
            world.Player.Money = buyerFunds;
            merchant.Squad.Money = sellerFunds;
            if (sent > 0)
            {
                Note(ledger.Order(order.Id) is null ? "Заказ выдан полностью." : $"Грузчик выдал ещё {sent}.",
                    $"order {order.Id}: handed off {sent} from porter inventory; paid {sent * order.UnitPrice}");
                return true;
            }
        }

        if (pickup is not { Storage: { } box } || ReferenceEquals(cargo, box))
            return true;
        if (!Near(position, pickup.Position))
        {
            Walk(world, slot, pickup.Position);
            return true;
        }
        int staged = ledger.StagePickup(order.Id, settings.Porter, cargo, box, settings.Batch, GameMinute(world) + 24 * 60);
        if (staged > 0)
            Note($"Отложено в ящик: {staged}. Оплата при выдаче.", $"order {order.Id}: staged {staged} unpaid in pickup");
        return true;
    }

    private void Note(string label, string diagnostic)
    {
        orderNote = label;
        log("QA porter: " + diagnostic);
    }
}
