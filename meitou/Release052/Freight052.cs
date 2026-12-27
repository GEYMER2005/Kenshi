using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Player;
using Meitou.Simulation.Production;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Meitou;

// A one-shot, preloaded native route; neither purchasing nor producing is in this plugin.
internal sealed record Freight052Plan(string SaveFolder, string SeedSaveSha256, ulong Carrier,
    int Faction, string DepotId, string DepotRecord, int TownSite, string Item, int Units,
    float X, float Y, float Z, int Batch)
{
    internal Vector3 Point => new(X,Y,Z);
    internal Vector2 Map => new(X,Z);
    internal bool Valid => Faction >= 0 && TownSite >= 0 && Carrier != 0 &&
        Units is > 0 and <= 10000 && Batch > 0 && Batch <= Units &&
        new[] { DepotId, DepotRecord, Item }.All(s => !string.IsNullOrWhiteSpace(s) && s.Length <= 200) &&
        float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z) && MathF.Abs(Y) <= 100000 &&
        WorldLayout.ZoneOf(X,Z).IsInsideGrid && SeedSaveSha256 is { Length:64 } &&
        SeedSaveSha256.All(Uri.IsHexDigit);

    internal static string? QASave(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value)) return null;
        var path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(value));
        return Path.GetFileName(path).StartsWith("Bridge-QA-", StringComparison.Ordinal) ? path : null;
    }
}

internal sealed class Freight052(Freight052Plan plan, Action<string> log)
    : ITickSystem, IWorldReady, IModSaveData, IStateHashed
{
    private const string Owner = "living-economy-bridge.freight052";
    private const float Contact = 18, MaxApproach = 2000;
    private readonly byte[] fingerprint = SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(plan));
    private readonly LastingId identity = new(plan.Carrier);
    private readonly Freight052Receipt progress = new(plan.Units);
    private string Tag => Convert.ToHexString(fingerprint);
    private bool enabled, savedStateRead;
    private string? last;
    private long nextDrive;

    internal static void Register(ModContext context)
    {
        var config = Path.Combine(context.Folder, "freight052.json");
        if (!File.Exists(config)) return;
        try
        {
            if (new FileInfo(config).Length > 4096) throw new InvalidDataException("Config exceeds 4 KiB.");
            var value = JsonSerializer.Deserialize<Freight052Plan>(File.ReadAllText(config),
                new JsonSerializerOptions {
                    RespectRequiredConstructorParameters = true,
                    UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow
                });
            if (value is not { Valid:true } || Freight052Plan.QASave(value.SaveFolder) is not { } exact)
                throw new InvalidDataException("Invalid freight plan; select a copied Bridge-QA-* save.");
            var plan = value with { SaveFolder = exact, SeedSaveSha256 = value.SeedSaveSha256.ToUpperInvariant() };
            // Same system key on config edits: a mismatching persisted fingerprint locks the route.
            context.AddSystem("freight052-native", _ => new Freight052(plan, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException)
        { context.Log($"LEB052 freight disabled: {ex.Message}"); }
    }

    public void Ready(World w, bool fromSave)
    {
        if (!fromSave || w.Settings.Server is not null || w.Players.Seats.Count != 1 ||
            plan.Faction == w.Players.Seats[0].Faction.Index ||
            !string.Equals(Freight052Plan.QASave(w.Start.SaveFolder), plan.SaveFolder, StringComparison.OrdinalIgnoreCase))
            return;

        if (progress.Phase == FreightPhase.Frozen) { Note("frozen receipt; no route write"); return; }
        if (progress.Phase == FreightPhase.Done) { Note($"already delivered {plan.Units}; no replay"); return; }
        if (progress.Phase == FreightPhase.New)
        {
            if (savedStateRead) { Note("unexpected blank saved receipt; not arming"); return; }
            try
            {
                using var source = File.OpenRead(Path.Combine(plan.SaveFolder, "quick.save"));
                if (Convert.ToHexString(SHA256.HashData(source)) != plan.SeedSaveSha256)
                { Note("initial save fingerprint differs; not arming"); return; }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            { Note("initial save unavailable; not arming"); return; }
        }
        enabled = true;
        Note(progress.Phase == FreightPhase.EnRoute
            ? $"resumed {progress.Delivered}/{plan.Units}; awaiting the same native carrier"
            : $"bound to copied seed; awaiting preloaded native carrier {plan.Carrier}");
    }

    public void SlowWorld(World w)
    {
        if (!enabled || w.Tick < nextDrive) return;
        // Limit orders and freight handoffs; no CPU-expensive route decisions every frame.
        nextDrive = w.Tick + 150;
        var tagged = w.Platoons.FindByTag(Owner, Tag);
        var carrier = w.LastingIds.Find(identity);
        if (!w.Characters.TryResolveNext(carrier, out int slot))
        {
            if (progress.Phase != FreightPhase.EnRoute || tagged is not { State:PlatoonState.Unloaded, Stored:{} archive } ||
                !Ours(tagged)) { Note("waiting for native carrier and lease"); return; }

            if (archive.Dead.Any(m => m.Cold.LastingId == identity && m.Cold.DiedTick >= 0))
            { Freeze(w, tagged, "carrier death confirmed; no credit or replacement"); return; }
            var matches = archive.Members.Where(m => m.Cold.LastingId == identity).Take(2).ToArray();
            if (matches is not [{ Cold: { IsPlayer:false, DiedTick:<0, Inventory:{} remote } }])
            { Note("waiting for exact archived carrier"); return; }
            if (Counts(remote) != progress.Remaining)
            { Freeze(w, tagged, "archived cargo differs; no credit or replacement"); return; }
            // Native engine owns the road; an off-screen arrival never writes to the warehouse.
            if (tagged.ModGoal != plan.Map)
            { Freeze(w, tagged, "native route goal changed"); return; }
            Note(tagged.ModArrived ? "native map arrival; waiting for physical contact" : "native off-screen travel");
            return;
        }

        if (w.Characters.Cold(slot) is not { IsPlayer:false, Inventory:{} cargo } npc ||
            npc.LastingId != identity || npc.Faction != plan.Faction ||
            w.Squads.Find(npc.SquadId) is not { PlatoonId:>=0 } squad || squad.Leader != carrier ||
            w.Platoons.Find(squad.PlatoonId) is not { State:PlatoonState.Loaded } platoon ||
            platoon.SquadId != squad.Id || platoon.Faction != plan.Faction)
        { Note("native carrier/squad identity unavailable"); return; }
        if (!w.Characters.IsAlive(carrier))
        {
            if (npc.DiedTick >= 0 && progress.Phase == FreightPhase.EnRoute)
                Freeze(w, tagged, "carrier death confirmed; no credit or replacement");
            return;
        }
        if (npc.InCombat || npc.Fleeing || npc.InSomething != HeldState.None ||
            npc.Medical is { Incapacitated:true } || !npc.Carrying.IsNone || !npc.CarriedBy.IsNone)
        { Note("carrier busy, injured or captive"); return; }

        var building = w.Buildings.Find(plan.DepotId);
        if (building is not null && (!building.Complete || building.Owner != plan.Faction ||
            building.Record != plan.DepotRecord || !building.TownBuilt || building.TownSiteIndex != plan.TownSite ||
            Vector3.DistanceSquared(building.Position, plan.Point) > 25))
        { Freeze(w, tagged, "exact warehouse witness differs"); return; }

        if (progress.Phase == FreightPhase.New)
        {
            // An actually active destination whose native storage did not load is
            // different from a distant, not-yet-loaded destination. Do not send a
            // new carrier to a cold NPC site that only has a saved building shell.
            if(w.ActiveZones?.Contains(WorldLayout.ZoneOf(plan.X,plan.Z))==true &&
               (building is null || !ExactStorage(w.Machines.Find(plan.DepotId))))
            { Note("active depot has no exact native storage; not dispatching"); return; }
            if (tagged is not null || platoon.Held || platoon.Pinned || platoon.Campaign is not null ||
                platoon.ModTags.ContainsKey(Owner) || Counts(cargo) != plan.Units || npc.OrderQueue.Count != 0)
            { Note("seed carrier must be free and already hold the exact configured cargo"); return; }
            if (!PopulationSystem.HoldPlatoon(w, platoon.Id, Owner, true)) { Note("native hold denied"); return; }
            if (!PopulationSystem.SendPlatoon(w, platoon.Id, Owner, plan.Map))
            {
                PopulationSystem.HoldPlatoon(w, platoon.Id, Owner, false);
                Note("native route denied"); return;
            }
            platoon.ModTags[Owner] = Tag;
            progress.Dispatch();
            Note($"dispatched carrier={plan.Carrier} cargo={plan.Units} site={plan.DepotId}; no purchase");
        }
        if (progress.Phase != FreightPhase.EnRoute || !Ours(platoon) || platoon.ModGoal != plan.Map)
        { Note("matching native lease unavailable; no re-dispatch"); return; }
        var have = Counts(cargo);
        if (have != progress.Remaining)
        { Freeze(w, platoon, "live cargo differs; no credit or replacement"); return; }

        var at = w.Characters.Next[slot].Position;
        var delta = at - plan.Point;
        // Old saves may materialise occupants using a stale group anchor after map arrival.
        // Never teleport or credit on that symptom.
        if (delta.LengthSquared() > MaxApproach * MaxApproach)
        {
            if (platoon.ModArrived)
                Note("arrived stand-in / live position differs; waiting for native recovery");
            else if (building is null && Vector2.DistanceSquared(platoon.Position, new Vector2(at.X, at.Z)) <= 10000)
                Walk(w, slot, npc, plan.Point);
            return;
        }

        var depot = w.Machines.Find(plan.DepotId);
        if (building is null || depot is null)
        { Walk(w, slot, npc, plan.Point); Note("awaiting loaded warehouse"); return; }

        if (!ExactStorage(depot) || depot.Storage is not { } stock)
        { Freeze(w, platoon, "warehouse storage, access or accepted item differs"); return; }

        delta = at - depot.Position;
        if (delta.LengthSquared() > Contact * Contact || Math.Abs(delta.Y) > 5)
        { Walk(w, slot, npc, depot.Position); Note("waiting for native last-mile walk"); return; }

        long before = Counts(stock);
        if (!progress.Balances(have, before))
        { Freeze(w, platoon, "warehouse balance differs from saved receipt"); return; }
        var source = cargo;
        var lot = cargo.Items.FirstOrDefault(e => e.Record == plan.Item && e.Quantity > 0 && e.Section == "main");
        if (lot is null && cargo.Backpack?.Contents is {} worn)
        {
            source = worn;
            lot = worn.Items.FirstOrDefault(e => e.Record == plan.Item && e.Quantity > 0 && e.Section == "main");
        }
        if (lot is null || ReferenceEquals(source, stock))
        { Freeze(w, platoon, "carrier inventory has no admissible physical lot"); return; }

        long money = squad.Money;
        int moved = InventoryTransfer.TryMoveUpTo(source, lot, stock, Math.Min(plan.Batch,progress.Remaining));
        if (moved == 0) { Note("warehouse full; cargo and wallet unchanged"); return; }
        long afterCargo = Counts(cargo), afterStock = Counts(stock);
        if (!progress.Commit(have, before, moved, afterCargo, afterStock) || squad.Money != money)
        {
            // Terminal: no more transfers; do not make a second non-native correction.
            Freeze(w, platoon, "unexpected native transfer postcondition"); return;
        }
        Note($"unloaded site={plan.DepotId} carrier={plan.Carrier} cargo={have}->{afterCargo} stock={before}->{afterStock} wallet={money}->{squad.Money} cumulative={progress.Delivered}/{plan.Units}");
        if (progress.Phase == FreightPhase.Done)
        { Release(w, platoon); enabled = false; }
    }

    private bool ExactStorage(Machine? depot) =>
        depot is { Data.IsStorage:true, Indoors:false, Storage:not null } &&
        depot.Site == plan.DepotId && depot.Data.Accepts(plan.Item, FcsRecordType.Item) &&
        Vector3.DistanceSquared(depot.Position, plan.Point) <= 25;

    private long Counts(Inventory g) =>
        g.Items.Where(i => i.Record == plan.Item).Sum(i => (long)Math.Max(0,i.Quantity)) +
        (g.Backpack?.Contents is {} b ? b.Items.Where(i => i.Record == plan.Item).Sum(i => (long)Math.Max(0,i.Quantity)) : 0);

    private bool Ours(Platoon p) => p.Held && p.HoldOwner == Owner &&
        p.ModTags.TryGetValue(Owner,out var tag) && tag == Tag && p.Faction == plan.Faction;

    private static void Walk(World w, int slot, CharacterCold npc, Vector3 target)
    {
        var task = (CharacterTask)w.Characters.Next[slot].Task;
        if (npc.OrderQueue.Count != 0 ||
            !(task == CharacterTask.Idle && npc.AmIdle ||
              task == CharacterTask.Rest && (npc.Running is null || npc.Running.Source == TaskSource.Goal)) ||
            w.SystemOf<MovementSystem>() is not {} movement) return;
        var order = new OrderEntry(TaskType.MoveCusOrdered,movement) { Point=target,TaskPoint=target };
        if (PlayerOrders.CanRun(w,slot,order).CanRun) PlayerOrders.Give(w,slot,order,queued:true,show:false);
    }

    private void Release(World w, Platoon? p)
    {
        if (p is null || !Ours(p)) return;
        if (PopulationSystem.HoldPlatoon(w,p.Id,Owner,false)) p.ModTags.Remove(Owner);
    }

    private void Freeze(World w, Platoon? p, string reason)
    { progress.Freeze(); enabled = false; Release(w,p); Note(reason); }
    private void Note(string message)
    { if (last == message) return; last = message; log("LEB052 freight " + message); }

    public void Write(Stream stream) => progress.Write(stream, fingerprint);
    public void Read(Stream stream) { savedStateRead = true; progress.Read(stream, fingerprint); }
    public void Hash(ref StateHasher h)
    {
        h.Add((int)progress.Phase);
        h.Add(progress.Delivered);
        h.Add((ulong)progress.Baseline);
    }
}
