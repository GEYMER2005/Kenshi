using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using Meitou.Data.Save;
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

    // In 0.36 a reloaded roaming platoon need not have materialized Stored members.
    // The engine keeps exact saved members and their inventory until activation.
    private static readonly MethodInfo? SavedIdentity = typeof(LastingIds).GetMethod("ForSaved",
        BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(SaveCharacter)], null);

    private long? ReadOffscreenCargo(World world, Platoon platoon, LastingId identity, string item)
    {
        if (platoon.Stored is { } stored)
        {
            var members = stored.Members.Where(m => m.Cold.LastingId == identity).Take(2).ToArray();
            return members is [{ Cold: { IsPlayer: false, DiedTick: < 0, Inventory: { } grid } cold }] &&
                cold.Faction == destination.Faction ? Units(grid, item) : null;
        }
        if (SavedIdentity?.ReturnType != typeof(LastingId) || platoon.Saved is not { } saved)
            return null;
        var match = saved.Members.Where(m => SavedIdentity.Invoke(world.LastingIds, [m.Source]) is LastingId found &&
            found == identity).Take(2).ToArray();
        if (match is not [{ Gone: false, Dead: false } member] ||
            member.Source.Medical?.Bools.GetValueOrDefault("dead") == true)
            return null;
        if (member.Cold is { } known && (known.IsPlayer || known.Faction != destination.Faction || known.DiedTick >= 0))
            return null;
        if (world.SystemOf<PopulationSystem>() is not { } population ||
            member.Source.OwnerFactionId != population.Data.FactionId(destination.Faction)) return null;
        if ((member.Cold?.Inventory ?? member.Inventory) is { } stock) return Units(stock, item);
        return member.Source.Inventory is { } native && member.Source.Platoon.File is { } file
            ? SaveInventory.Read(file, native).Where(x => x.BaseId == item).Sum(x => (long)x.Quantity) : null;
    }

    internal string Unloaded(World world, LastingId identity, string item)
    {
        if (!destination.Valid || identity.IsNone || world.Settings.Server is not null || Tagged(world) is not { } platoon ||
            !Candidate(world, platoon))
            return "no matching held carrier platoon";
        if (platoon.State != PlatoonState.Unloaded)
            return "carrier platoon is activating";
        if (ReadOffscreenCargo(world, platoon, identity, item) is not > 0)
            return "off-screen cargo missing or unresolved; warehouse unchanged";
        if (!Send(world, platoon))
            return "native platoon route unavailable";
        return platoon.ModArrived ? "off-screen arrival; waiting for physical unloading" : "native platoon travelling off screen";
    }

    // Missing identity, an activating zone or absent inventory is not evidence of loss.
    internal bool ConfirmedLost(World world, LastingId identity, string item)
    {
        if (identity.IsNone || !HasRoute(world))
            return false;
        var id = world.LastingIds.Find(identity);
        if (!id.IsNone && world.Characters.TryResolveNext(id, out int slot) &&
            world.Characters.Cold(slot) is { } live && live.LastingId == identity && live.Faction == destination.Faction)
            return live.DiedTick >= 0 || live.Inventory is { } cargo && Units(cargo, item) == 0;

        if (Tagged(world) is not { State: PlatoonState.Unloaded, Stored: { } stored } platoon ||
            !Candidate(world, platoon))
            return false;
        if (stored.Dead.Any(m => m.Cold.LastingId == identity && m.Cold.DiedTick >= 0))
            return true;
        var matches = stored.Members.Where(m => m.Cold.LastingId == identity).Take(2).ToArray();
        return matches is [{ Cold: { Faction: var faction, Inventory: { } stock } }] &&
            faction == destination.Faction && Units(stock, item) == 0;
    }

    internal bool CanAuthorizeLoadedCarrier(World world,CharacterId id,LastingId stable)
    {
        if(stable.IsNone || !world.Characters.TryResolveNext(id,out int slot) ||
           world.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false} a || a.LastingId!=stable ||
           world.Squads.Find(a.SquadId) is not {PlatoonId:>=0} squad || squad.Leader!=id ||
           world.Platoons.Find(squad.PlatoonId) is not {State:PlatoonState.Loaded} p || p.SquadId!=squad.Id ||
           !Candidate(world,p))return false;
        return Tagged(world) is not {} other || other.Id==p.Id;
    }

    internal bool ClaimLoadedCarrierForPurchase(World world, CharacterId id, LastingId stable)
    {
        if(!CanAuthorizeLoadedCarrier(world,id,stable) ||
           !world.Characters.TryResolveNext(id,out int slot) || world.Characters.Cold(slot) is not {} a ||
           world.Squads.Find(a.SquadId) is not {} squad || world.Platoons.Find(squad.PlatoonId) is not {} platoon)
            return false;
        if(!platoon.Held && !PopulationSystem.HoldPlatoon(world,platoon.Id,Owner,true))return false;
        platoon.ModTags[Owner]=routeTag;
        lastId=platoon.Id;
        return OwnsLoadedCarrier(world,id);
    }

    internal bool OwnsLoadedCarrier(World world, CharacterId id) =>
        Tagged(world) is { State: PlatoonState.Loaded, Held: true, HoldOwner: Owner } p &&
        Candidate(world, p) && world.Squads.Find(p.SquadId) is { } squad &&
        squad.PlatoonId == p.Id && squad.Leader == id;

    internal bool HasAssignedDestination(World world) =>
        Tagged(world) is {Held:true, HoldOwner:Owner} p && p.ModGoal==destination.MapPoint;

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
