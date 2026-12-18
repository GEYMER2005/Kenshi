using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal static class LocalProcurementDelivery
{
    // Returns the quantity received by the warehouse during this simulation tick.
    internal static int Advance(World world, CharacterId carrier, string site, string item, int pending, float unloadRange)
    {
        var characters = world.Characters;
        if (pending <= 0 || !characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } buyer ||
            world.Buildings.Find(site) is not { Complete: true } building || building.Owner != buyer.Faction ||
            world.Machines.Find(site) is not { Storage: { } storage } machine ||
            !machine.Data.Accepts(item, FcsRecordType.Item))
            return 0;

        var source = cargo;
        var lot = source.Items.FirstOrDefault(entry => entry.Record == item && entry.Section == "main");
        if (lot is null && cargo.Backpack?.Contents is { } bag)
        {
            source = bag;
            lot = source.Items.FirstOrDefault(entry => entry.Record == item);
        }
        if (lot is null)
            return 0;

        if (Vector3.Distance(characters.Next[slot].Position, machine.Position) > unloadRange)
        {
            if (buyer.AmIdle && buyer.OrderQueue.Count == 0)
                world.GiveOrder(carrier, TaskType.MoveCusOrdered, point: machine.Position);
            return 0;
        }

        int units = Math.Min(pending, lot.Quantity);
        return InventoryTransfer.TryMove(source, lot, storage, units) ? units : 0;
    }
}
