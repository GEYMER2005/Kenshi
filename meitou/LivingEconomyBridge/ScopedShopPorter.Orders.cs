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
            world.Squads.Find(seller.SquadId) is { Shop: not null } squad && squad.Leader == id &&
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

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        if (!enabled || corrupt || !Orders || !LocalOnly(world))
            return;
        foreach (var command in commands.OfType<PorterOrderCommand>())
        {
            if (command.Seat != 0 || command.Quote != revision || command.Quantity is <= 0 or > 1000)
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

    private bool ProcessOrder(World world, CharacterId carrier, int slot, Inventory cargo, Machine warehouse)
    {
        var pending = ledger.Save().Active;
        if (pending.Length == 0)
            return false;
        var order = pending.FirstOrDefault(o => o.InTransit > 0);
        bool inTransit = order.Id != 0;
        if (!inTransit)
            order = pending.FirstOrDefault(o => o.AtWarehouse > 0);
        if (order.Id == 0 || Seller(world) is not { } merchant)
            return true;
        var customer = world.LastingIds.Find(new LastingId(order.Customer));
        if (Buyer(world, customer, merchant.Id) is not { } bag ||
            !world.Characters.TryResolveNext(customer, out int buyerSlot))
            return true;
        Vector3 target = inTransit ? world.Characters.Next[buyerSlot].Position : warehouse.Position;
        if (Vector3.Distance(world.Characters.Next[slot].Position, target) > settings.AccessRange)
        {
            Walk(world, slot, target);
            return true;
        }
        if (!inTransit)
        {
            int took = ledger.CollectOrder(order.Id, settings.Porter, warehouse.Storage!, cargo, settings.Batch);
            if (took > 0)
                Note($"Грузчик несёт {took}.", $"order {order.Id}: collected {took} into porter inventory");
        }
        else
        {
            long buyerFunds = world.Player.Money, sellerFunds = merchant.Squad.Money;
            int sent = ledger.HandOffCargo(order.Id, order.Customer, settings.Porter, cargo, bag, settings.Batch,
                ref buyerFunds, ref sellerFunds);
            world.Player.Money = buyerFunds;
            merchant.Squad.Money = sellerFunds;
            if (sent > 0)
                Note(ledger.Order(order.Id) is null ? "Заказ выдан полностью." : $"Грузчик выдал ещё {sent}.",
                    $"order {order.Id}: handed off {sent} from porter inventory; paid {sent * order.UnitPrice}");
        }
        return true;
    }

    private void Note(string label, string diagnostic)
    {
        orderNote = label;
        log("QA porter: " + diagnostic);
    }
}
