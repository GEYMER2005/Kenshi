#if MEITOU_DRY_QA
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace Meitou.Simulation.Production;

public sealed partial class ProductionSystem
{
    // Private-D research only. No package, loader hook, player command or world registration.
    internal const string DryQaTown = "18205330-LEBDryWorkshop052QA-INGAME";
    internal const string DryQaTownRecord = "18205331-LEBDryWorkshop052QA.mod";
    internal const string DryQaOwner = "18205332-LEBDryWorkshop052QA.mod";
    internal const string DryQaDonor = "44.11:18205333-LEBDryWorkshop052QA-INGAME";
    internal const string DryQaTarget = "44.11:18205334-LEBDryWorkshop052QA-INGAME";
    internal const string DryQaWorker = "18205335-LEBDryWorkshop052QA.mod";
    internal const string DryQaRaw = "1515-gamedata.base";
    internal const string DryQaMaterial = "1867-gamedata.base";
    internal const string DryQaSquad = "18205336-LEBDryWorkshop052QA.mod";

    internal enum DryUnitLeg { Take, Put }
    internal enum DryUnitReason { Committed, WrongPhase, Stale, NotQa, NotWorker, MissingSites, NoContact, WrongRecipe, NoRoom, WrongUnit }
    internal readonly record struct DryUnitCut(long Tick, long Version, int Source, int Bag, int Target);
    internal readonly record struct DryUnitReceipt(DryUnitReason Reason, DryUnitCut Before, DryUnitCut After, ItemInstance? Token);
    internal readonly record struct DryUnitAsk(DryUnitLeg Leg, CharacterId Worker, DryUnitCut Expected, ItemInstance? Token);

    private readonly record struct DryQaPending(World World, CharacterId Worker, ItemInstance Item, long PickupTick);
    private DryQaPending? _dryQaPending;

    // Not called by the stock engine. A future D runner needs its own real authorized role and
    // cargo planner, both of which remain deliberately absent here.
    internal DryUnitReceipt TryTransferUnit(World world, DryUnitAsk ask)
    {
        DryUnitReceipt Refuse(DryUnitReason why) => new(why, default, default, null);
        var chars = world.Characters;
        if (chars.Phase != TablePhase.Commit) return Refuse(DryUnitReason.WrongPhase);
        if (world.Tick != ask.Expected.Tick || world.Machines.Version != ask.Expected.Version)
            return Refuse(DryUnitReason.Stale);
        if (world.Settings.Server is not null || !string.IsNullOrEmpty(world.Start.SaveFolder) ||
            world.Players.Seats.Count != 1 || world.SystemOf<PopulationSystem>()?.Data is not { } population ||
            population.Sites.Where(t => t.InstanceId == DryQaTown).Take(2).ToArray() is not [var site] ||
            site.Town.Id != DryQaTownRecord)
            return Refuse(DryUnitReason.NotQa);
        int owner = population.FactionOfSite(site.Index);
        if (owner < 0 || owner == world.Player.Faction || population.FactionId(owner) != DryQaOwner)
            return Refuse(DryUnitReason.NotQa);
        if (!chars.IsAlive(ask.Worker) || !chars.TryResolveNext(ask.Worker, out int slot) ||
            chars.Cold(slot) is not { IsPlayer: false, RecordId: DryQaWorker, Age: >= .9f, SlaveState: 0, SlaveOwner: < 0,
                IsImprisoned: false, InCombat: false, Fleeing: false, Inventory: { } bag, Medical: { Dead: false, Incapacitated: false } } actor ||
            actor.Faction != owner || actor.NpcClass.ToString() != "Civilian" || actor.OrderQueue.Count != 0 ||
            actor.Guarding || !actor.Carrying.IsNone || !actor.CarriedBy.IsNone ||
            world.Squads.Find(actor.SquadId) is not { Shop: null, TemplateId: DryQaSquad } squad || squad.Town != site.Index ||
            squad.Faction != owner || squad.Ai?.Contract is not null || !squad.Members.Contains(ask.Worker))
            return Refuse(DryUnitReason.NotWorker);
        if (site.Buildings.Where(b => b.Key == DryQaDonor).Take(2).ToArray() is not [var donor] ||
            site.Buildings.Where(b => b.Key == DryQaTarget).Take(2).ToArray() is not [var target] ||
            donor.IsShop || target.IsShop || world.Fixtures.IsDestroyed(donor) || world.Fixtures.IsDestroyed(target) ||
            population.LevelOwnerOf(donor, owner) != owner || population.LevelOwnerOf(target, owner) != owner ||
            TownWorkOf(world, donor) is not { } source || TownWorkOf(world, target) is not { } destination ||
            source.Site != TownWorkId(donor) || destination.Site != TownWorkId(target) ||
            !Live(world, source) || !Live(world, destination) ||
            !DryLoaded(world, source) || !DryLoaded(world, destination) || destination.Data.PowerOutput != 0)
            return Refuse(DryUnitReason.MissingSites);
        var contact = ask.Leg == DryUnitLeg.Take ? donor : target;
        if (world.SystemOf<Ai.AiSystem>() is null || !AtTownWork(world, slot, contact, 0) ||
            world.Walkability.InteriorNear(chars.Next[slot].Position, 4) is not null)
            return Refuse(DryUnitReason.NoContact);
        if ((ask.Leg == DryUnitLeg.Take && _dryQaPending is not null) ||
            (ask.Leg == DryUnitLeg.Put && (_dryQaPending is not { } pending || !ReferenceEquals(world, pending.World) ||
                ask.Worker != pending.Worker || !ReferenceEquals(ask.Token, pending.Item) || world.Tick <= pending.PickupTick)))
            return Refuse(DryUnitReason.WrongUnit);
        var canonical = new ItemFactory(_items.Db, _items.Constants).Create(DryQaRaw, 1);
        var result = CommitPreparedDryUnit(world.Machines, world.Tick, source, destination, bag, canonical, ask);
        if (result.Reason == DryUnitReason.Committed)
            _dryQaPending = result.Token is { } unit ? new(world, ask.Worker, unit, world.Tick) : null;
        return result;
    }

    // Isolated engine tests call this kernel on scratch objects. A World caller must pass the
    // checks above during its owned serial commit phase; do not expose this as a mod API.
    internal static DryUnitReceipt CommitPreparedDryUnit(MachineRegistry registry, long tick, Machine source,
        Machine target, Inventory bag, ItemInstance? canonical, DryUnitAsk ask)
    {
        DryUnitReceipt Refuse(DryUnitReason why) => new(why, default, default, null);
        if (ask.Leg is not (DryUnitLeg.Take or DryUnitLeg.Put) || source.Site != "townwork:" + DryQaDonor ||
            target.Site != "townwork:" + DryQaTarget || ReferenceEquals(source, target) ||
            source.Data is not { Function: MachineData.MineFunction, Farm: null, Id: "2073-gamedata.base" } ||
            target.Data is not { Function: MachineData.RefineryFunction, Farm: null, Id: "1863-gamedata.base" } ||
            source.Storage is not null || target.Storage is not null || target.Craft is not null ||
            source.Output is not { Recipe.Item: DryQaRaw } output ||
            target.Inputs is not [{ Item: DryQaRaw, Level: 0, StrayCount: 0 } input] ||
            output.Count < 0 || output.Count > output.Recipe.Capacity || input.Count < 0 ||
            source.Status is not (1 or 2) || !target.FillOrder.Contains(input) || target.Output is not { Full: false })
            return Refuse(DryUnitReason.WrongRecipe);
        if (bag.Backpack is not null || canonical is null || !DryPlain(canonical))
            return Refuse(DryUnitReason.WrongUnit);
        int index = bag.Items.FindIndex(i => i.Record == DryQaRaw);
        int bagUnits = index < 0 ? 0 : bag.Items[index].Quantity;
        var before = new DryUnitCut(tick, registry.Version, output.Count, bagUnits, input.Count);
        if (before != ask.Expected || registry.Version == long.MaxValue)
            return Refuse(DryUnitReason.Stale);
        if (input.FillRoom < 1) return Refuse(DryUnitReason.NoRoom);

        if (ask.Leg == DryUnitLeg.Take)
        {
            if (ask.Token is not null || index >= 0 || output.Count < 1) return Refuse(DryUnitReason.WrongUnit);
            if (!bag.FindCell("main", canonical.Width, canonical.Height, out int x, out int y) || bag.Items.Count == int.MaxValue)
                return Refuse(DryUnitReason.NoRoom);
            // Do all allocation and item setup before touching a live item or count.
            canonical.Section = "main";
            canonical.X = x;
            canonical.Y = y;
            var receipt = new DryUnitReceipt(DryUnitReason.Committed, before,
                before with { Version = before.Version + 1, Source = before.Source - 1, Bag = 1 }, canonical);
            bag.Items.EnsureCapacity(bag.Items.Count + 1);
            // These operations neither allocate nor call into observers; commit phase is not parallel.
            bag.Items.Add(canonical);
            output.Count--;
            if (source.Status == 1) source.Status = 2;
            registry.Touch();
            return receipt;
        }
        if (index < 0 || bagUnits != 1 || ask.Token is not { Section: "main" } token ||
            !ReferenceEquals(token, bag.Items[index]) || bag.Items.Count(i => i.Record == DryQaRaw) != 1 ||
            !DryPlain(token) || token.Width != canonical.Width || token.Height != canonical.Height || token.Quality != canonical.Quality || token.Level != canonical.Level || token.ColourId != canonical.ColourId)
            return Refuse(DryUnitReason.WrongUnit);
        var deposited = new DryUnitReceipt(DryUnitReason.Committed, before,
            before with { Version = before.Version + 1, Bag = 0, Target = before.Target + 1 }, null);
        bag.Items.RemoveAt(index); // checked exact token while in the same exclusive serial phase
        input.Count++;
        registry.Touch();
        return deposited;
    }

    private static bool DryLoaded(World world, Machine m)
    {
        var zone = WorldLayout.ZoneOf(m.Position.X, m.Position.Z);
        return world.ActiveZones?.Contains(zone) == true && world.LoadedZones?.Contains(zone) == true &&
            !world.Walkability.AwaitsMesh(m.Position.X, m.Position.Z);
    }

    private static bool DryPlain(ItemInstance unit) =>
        unit is { Record: DryQaRaw, Type: FcsRecordType.Item, Quantity: 1, Death: false, Unique: false, IsLocked: false,
            Lock: null, IsFood: false, ItemFunction: 0, Contents: null, Buyback: null, Width: 6, Height: 4, Rotated: false } &&
        unit.Mark == StolenMark.None && unit.MaterialId == DryQaMaterial && unit.CompanyId == "" && unit.Tags == "" &&
        float.IsFinite(unit.Quality) && unit.Charges == unit.MaxCharges && unit.MaxCharges is 0 or 1;
}
#endif
