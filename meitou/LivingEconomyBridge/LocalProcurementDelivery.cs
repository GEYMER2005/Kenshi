using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;

namespace LivingEconomyBridge.Meitou;

internal static class LocalProcurementDelivery
{
    internal static bool Coverage(World world, CharacterId carrier, string site, string item, int target, out int units)
    {
        units = 0;
        var characters = world.Characters;
        if (!characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false } buyer ||
            world.Buildings.Find(site) is not { Complete: true } building || building.Owner != buyer.Faction ||
            world.Machines.Find(site) is not { Storage: { } stock } machine || !machine.Data.Accepts(item, FcsRecordType.Item))
            return false;
        units = target - LocalProcurement.MissingCargoUnits(stock, item, target);
        return true;
    }

    // Only called after the serial purchase validator found a real trader and returned OutOfRange.
    internal static void WalkToShop(World world, CharacterId carrier, string building)
    {
        var characters = world.Characters;
        if (!characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false, AmIdle: true } worker ||
            worker.OrderQueue.Count != 0 ||
            world.Squads.All.Where(s => s.Shop?.Building == building).Take(2).ToArray() is not [{ } seller] ||
            !characters.TryResolveNext(seller.Leader, out int merchant) || !characters.IsAlive(seller.Leader))
            return;
        TaskStart.Walk(world, slot, characters.Next[merchant].Position, worker.RunSpeed, TaskType.MoveOnFreeWill, TaskSource.Npc);
    }

    // Moves only inventory actually present on the designated carrier. No stock is spawned.
    internal static int Advance(World world, CharacterId carrier, string site, string item, int pending, float unloadRange,
        out string? waitReason)
    {
        waitReason = null;
        if (pending <= 0)
            return 0;

        var characters = world.Characters;
        if (!characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } buyer)
        {
            waitReason = "carrier unavailable or in combat";
            return 0;
        }
        if (world.Buildings.Find(site) is not { Complete: true } building || building.Owner != buyer.Faction)
        {
            waitReason = "warehouse is incomplete, unavailable or belongs to another faction";
            return 0;
        }
        if (world.Machines.Find(site) is not { Storage: { } storage } machine ||
            !machine.Data.Accepts(item, FcsRecordType.Item))
        {
            waitReason = "warehouse storage is unavailable or rejects this item";
            return 0;
        }

        var source = cargo;
        var lot = source.Items.FirstOrDefault(entry => entry.Record == item && entry.Section == "main");
        if (lot is null && cargo.Backpack?.Contents is { } bag)
        {
            source = bag;
            lot = source.Items.FirstOrDefault(entry => entry.Record == item);
        }
        if (lot is null)
        {
            waitReason = "designated carrier does not have the shipment";
            return 0;
        }

        if (Vector3.Distance(characters.Next[slot].Position, machine.Position) > unloadRange)
        {
            if (!buyer.AmIdle || buyer.OrderQueue.Count != 0)
                waitReason = "carrier is busy or walking";
            else
            {
                var walk = TaskStart.Walk(world, slot, machine.Position, buyer.RunSpeed, TaskType.MoveOnFreeWill, TaskSource.Npc);
                waitReason = walk == StartResult.Started ? "carrier started walking" : $"NPC walk declined: {walk}";
            }
            return 0;
        }

        int units = Math.Min(pending, lot.Quantity);
        int delivered = InventoryTransfer.TryMoveUpTo(source, lot, storage, units);
        if (delivered == 0)
            waitReason = "warehouse has no free space";
        return delivered;
    }
}
