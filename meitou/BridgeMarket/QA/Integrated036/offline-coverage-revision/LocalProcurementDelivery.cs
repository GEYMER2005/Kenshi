using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;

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
    internal static void WalkToShop(World world, CharacterId carrier, string building, bool dedicatedFreight = false)
    {
        var characters = world.Characters;
        if (!characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false } worker ||
            !CanStartWalk(worker, (CharacterTask)characters.Next[slot].Task, dedicatedFreight) ||
            world.Squads.All.Where(s => s.Shop?.Building == building).Take(2).ToArray() is not [{ } seller] ||
            !characters.TryResolveNext(seller.Leader, out int merchant) || !characters.IsAlive(seller.Leader))
            return;
        QueueWalk(world, slot, characters.Next[merchant].Position, dedicatedFreight);
    }

    // Moves only inventory actually present on the designated carrier. No stock is spawned.
    internal static int Advance(World world, CharacterId carrier, string site, string item, int pending, float unloadRange,
        out string? waitReason, bool dedicatedFreight = false)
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
            if (!CanStartWalk(buyer, (CharacterTask)characters.Next[slot].Task, dedicatedFreight))
                waitReason = "carrier is busy or walking";
            else
            {
                var walk = QueueWalk(world, slot, machine.Position, dedicatedFreight);
                waitReason = walk == OrderVerdict.Run ? "carrier started walking" : $"NPC walk declined: {walk}";
            }
            return 0;
        }

        int units = Math.Min(pending, lot.Quantity);
        int delivered = InventoryTransfer.TryMoveUpTo(source, lot, storage, units);
        if (delivered == 0)
            waitReason = "warehouse has no free space";
        return delivered;
    }

    // AmIdle excludes an NPC sitting in a chair, even when it has no order or active duty.
    // Replace only ordinary idle or voluntary rest, never a bed, custody, combat or another task.
    internal static bool CanStartWalk(CharacterCold actor, CharacterTask task, bool dedicatedFreight = false) =>
        !actor.IsPlayer && !actor.InCombat && !actor.Fleeing && actor.InSomething == HeldState.None &&
        actor.Medical is not { Incapacitated: true } && actor.Carrying.IsNone && actor.CarriedBy.IsNone &&
        actor.OrderQueue.Count == 0 &&
        (task == CharacterTask.Idle && actor.AmIdle ||
         task == CharacterTask.Rest && (actor.Running is null || actor.Running.Source == TaskSource.Goal) ||
         dedicatedFreight && task == CharacterTask.GoTo && actor.Running is { Source: TaskSource.Goal });

    // A native walk alone is replaced on the next AI decision by the town routine.
    // Append a native move order so the engine owns the whole walk and can resume the routine afterward.
    internal static OrderVerdict QueueWalk(World world, int slot, Vector3 goal, bool dedicatedFreight = false)
    {
        if (world.SystemOf<MovementSystem>() is not { } movement ||
            world.Characters.Cold(slot) is not { } actor || !CanStartWalk(actor, (CharacterTask)world.Characters.Next[slot].Task, dedicatedFreight))
            return OrderVerdict.Blocked;
        var order = new OrderEntry(TaskType.MoveCusOrdered, movement) { Point = goal, TaskPoint = goal };
        var check = PlayerOrders.CanRun(world, slot, order);
        return check.CanRun ? PlayerOrders.Give(world, slot, order, queued: true, show: false).Verdict : check.Verdict;
    }
}
