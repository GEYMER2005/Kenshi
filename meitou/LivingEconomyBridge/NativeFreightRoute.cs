using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Meitou;

public sealed record FreightApproach(float X, float Y, float Z, int Faction)
{
    internal Vector3 Point => new(X, Y, Z);
    internal Vector2 MapPoint => new(X, Z);
    internal bool Valid => Faction >= 0 && float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z)
        && MathF.Abs(Y) <= 100_000 && WorldLayout.ZoneOf(X, Z).IsInsideGrid;
}

// The native platoon carries its own inventory and advances by the game's off-screen simulation.
// Bridge only assigns a destination. Arrival of a stand-in never moves goods into the depot.
internal sealed class NativeFreightRoute(FreightApproach destination, string routeTag)
{
    private const string Owner = "living-economy-bridge";
    private int? lastId;

    private Platoon? Tagged(World world)
    {
        if (lastId is int id && world.Platoons.Find(id) is { } known &&
            known.ModTags.TryGetValue(Owner, out var label) && label == routeTag)
            return known;
        return world.Platoons.FindByTag(Owner, routeTag);
    }

    private bool Candidate(World world, Platoon p) => !p.Pinned && p.Campaign is null && p.Faction == destination.Faction
        && p.Faction != world.Players.Seats[0].Faction.Index &&
        (!p.Held || p.HoldOwner == Owner) &&
        (!p.ModTags.TryGetValue(Owner, out var existing) || existing == routeTag);

    internal static long Units(Inventory inventory, string item)
    {
        long count = inventory.Items.Where(i => i.Record == item).Sum(i => (long)Math.Max(0, i.Quantity));
        if (inventory.Backpack?.Contents is { } bag)
            count += bag.Items.Where(i => i.Record == item).Sum(i => (long)Math.Max(0, i.Quantity));
        return count;
    }

    private bool Send(World world, Platoon platoon)
    {
        if (!Candidate(world, platoon))
            return false;
        if (!platoon.Held && !PopulationSystem.HoldPlatoon(world, platoon.Id, Owner, true))
            return false;
        if (platoon.ModGoal != destination.MapPoint &&
            !PopulationSystem.SendPlatoon(world, platoon.Id, Owner, destination.MapPoint))
            return false;

        platoon.ModTags[Owner] = routeTag;
        lastId = platoon.Id;
        return true;
    }

    // Only the configured carrier can bind a loaded platoon; no other expedition is taken over.
    internal string? Loaded(World world, CharacterId carrier, LastingId identity, string item, bool depotLoaded)
    {
        if (!destination.Valid || identity.IsNone || world.Settings.Server is not null)
            return "route unavailable";
        var characters = world.Characters;
        if (!characters.TryResolveNext(carrier, out int slot) || !characters.IsAlive(carrier) ||
            characters.Cold(slot) is not { IsPlayer: false, InCombat: false, Inventory: { } cargo } cold ||
            cold.LastingId != identity || cold.Faction != destination.Faction || Units(cargo, item) == 0)
            return "carrier or cargo unavailable";
        if (world.Squads.Find(cold.SquadId) is not { PlatoonId: >= 0 } squad || squad.Leader != carrier ||
            world.Platoons.Find(squad.PlatoonId) is not { State: PlatoonState.Loaded } platoon ||
            platoon.SquadId != squad.Id || Tagged(world) is { } existing && existing.Id != platoon.Id || !Send(world, platoon))
            return "carrier has no available dedicated roaming platoon";
        if (depotLoaded)
            return null;

        var position = characters.Next[slot].Position;
        if (Vector3.DistanceSquared(position, destination.Point) <= 25)
            return "at approach; waiting for warehouse to load";
        if (LocalProcurementDelivery.CanStartWalk(cold, (CharacterTask)characters.Next[slot].Task))
        {
            var result = LocalProcurementDelivery.QueueWalk(world, slot, destination.Point);
            return result == OrderVerdict.Run ? "carrier walking toward unloaded destination" : $"native approach refused: {result}";
        }
        return "carrier busy or walking toward the destination";
    }

    internal string Unloaded(World world, LastingId identity, string item)
    {
        if (!destination.Valid || identity.IsNone || world.Settings.Server is not null || Tagged(world) is not { } platoon ||
            !Candidate(world, platoon))
            return "no matching held carrier platoon";
        if (platoon.State != PlatoonState.Unloaded)
            return "carrier platoon is activating";
        if (platoon.Stored is not { } stored)
            return "native route retained; waiting for saved carrier materialization";
        var members = stored.Members.Where(m => m.Cold.LastingId == identity).Take(2).ToArray();
        if (members is not [{ Cold: { IsPlayer: false, DiedTick: < 0, Inventory: { } stock } cold }] ||
            cold.Faction != destination.Faction || Units(stock, item) == 0)
            return "off-screen carrier or physical shipment missing; warehouse unchanged";
        if (!Send(world, platoon))
            return "native platoon route unavailable";
        return platoon.ModArrived ? "off-screen arrival; waiting for physical unloading" : "native platoon travelling off screen";
    }

    // Death, an empty SKU count and an unresolved holder are not receipts.
    internal FreightCargoReadiness.Sample ObserveCargo(World world, LastingId identity, string item)
    {
        const FreightCargoReadiness.Sample Unknown = FreightCargoReadiness.Sample.Unknown;
        if (identity.IsNone || world.Settings.Server is not null || world.Players.Seats.Count != 1)
            return Unknown;
        var id = world.LastingIds.Find(identity);
        if (!id.IsNone && world.Characters.TryResolveNext(id, out int slot))
        {
            if (world.Characters.Cold(slot) is not { IsPlayer: false } live ||
                live.LastingId != identity || live.Faction != destination.Faction)
                return Unknown;
            if (live.DiedTick >= 0)
                return FreightCargoReadiness.Classify(true, true, null);
            return FreightCargoReadiness.Classify(world.Characters.IsAlive(id), false,
                live.Inventory is { } cargo ? Units(cargo, item) : null);
        }

        if (!HasRoute(world) || Tagged(world) is not { State: PlatoonState.Unloaded, Stored: { } stored } platoon ||
            !Candidate(world, platoon))
            return Unknown;
        var dead = stored.Dead.Where(m => m.Cold.LastingId == identity).Take(2).ToArray();
        var living = stored.Members.Where(m => m.Cold.LastingId == identity).Take(2).ToArray();
        if (dead.Length + living.Length != 1)
            return Unknown;
        if (dead is [{ Cold: { IsPlayer: false, DiedTick: >= 0 } corpse }] && corpse.Faction == destination.Faction)
            return FreightCargoReadiness.Classify(true, true, null);
        if (living is [{ Cold: { IsPlayer: false, DiedTick: < 0 } member }] && member.Faction == destination.Faction)
            return FreightCargoReadiness.Classify(true, false,
                member.Inventory is { } stock ? Units(stock, item) : null);
        return Unknown;
    }

    internal bool HasRoute(World world) => Tagged(world) is { Held: true, HoldOwner: Owner };

    internal void Release(World world)
    {
        if (Tagged(world) is not { } p)
            return;
        if (p.HoldOwner == Owner)
            PopulationSystem.HoldPlatoon(world, p.Id, Owner, false);
        p.ModTags.Remove(Owner);
        lastId = null;
    }
}
