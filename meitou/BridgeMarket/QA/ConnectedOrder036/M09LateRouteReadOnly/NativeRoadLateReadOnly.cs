using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class NativeRoadLateReadOnly : IMod
{
    const string Seed = "E360D605292EF3109B200085AD58A2C28DA84FA369612F99387E32CED83E52B4";
    public void Initialize(ModContext ctx)
    {
        var path = Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
        if (Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") != "m09_exact_late_route_readonly" ||
            path is null || !Path.IsPathFullyQualified(path) || Path.GetFileName(path) != "Bridge-QA-Limits" ||
            !Environment.GetCommandLineArgs().Contains("--no-gpu", StringComparer.Ordinal)) return;
        try
        {
            using var f = File.OpenRead(Path.Combine(path, "quick.save"));
            if (Convert.ToHexString(SHA256.HashData(f)) != Seed) return;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        ctx.AddSystem("native-road-late-read-only", _ => new Probe(ctx.Log, path), SystemAnchor.End);
    }

    sealed class Probe(Action<string> log, string savedAt) : ITickSystem
    {
        const string Hold = "living-economy-bridge";
        const string Cargo = "12617-nodes_otto.mod";
        const string Site = "1-zone12.35-INGAME";
        const string Faction = "11624-Dialogue (10).mod";
        const ulong Carrier = 15150601658964115458;
        static readonly Vector2 Goal = new(-89232.62f, 15330.554f);
        static readonly MethodInfo? ForSaved = typeof(LastingIds).GetMethod("ForSaved",
            BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(SaveCharacter)], null);
        int start = -1, max = -1, samples;
        long next, arrival = -1;
        bool done;
        Platoon? seen;

        (long? Units, bool Live) ObserveCarrier(Platoon platoon, World w)
        {
            var id = w.LastingIds.Find(new(Carrier));
            if (platoon.State == PlatoonState.Loaded && w.Characters.TryResolveNext(id, out var i) &&
                w.Characters.IsAlive(id) &&
                w.Characters.Cold(i) is { IsPlayer: false, DiedTick: < 0, Inventory: {} bag } cold &&
                cold.LastingId.Value == Carrier && w.Squads.Find(cold.SquadId) is {} squad &&
                squad.Leader == id && squad.PlatoonId == platoon.Id)
                return (bag.All().Where(x => x.Record == Cargo).Sum(x => (long)x.Quantity), true);
            if (platoon.State != PlatoonState.Unloaded) return (null, false);
            if (platoon.Stored is {} native)
            {
                var one = native.Members.Where(c => c.Cold.LastingId.Value == Carrier).Take(2).ToArray();
                return (one is [{ Cold: { Inventory: {} grid, IsPlayer: false, DiedTick: < 0 } }]
                    ? grid.All().Where(x => x.Record == Cargo).Sum(x => (long)x.Quantity) : null, false);
            }
            if (platoon.Saved is not {} saved || ForSaved?.ReturnType != typeof(LastingId)) return (null, false);
            var members = saved.Members.Where(x => ForSaved.Invoke(w.LastingIds, [x.Source]) is LastingId match &&
                match.Value == Carrier).Take(2).ToArray();
            if (members is not [{ Gone: false, Dead: false } member] ||
                member.Source.Medical?.Bools.TryGetValue("dead", out var dead) == true && dead) return (null, false);
            if ((member.Cold?.Inventory ?? member.Inventory) is {} materialized)
                return (materialized.All().Where(x => x.Record == Cargo).Sum(x => (long)x.Quantity), false);
            return (member.Source.Inventory is {} inv && member.Source.Platoon.File is {} file
                ? SaveInventory.Read(file, inv).Where(x => x.BaseId == Cargo).Sum(x => (long)x.Quantity) : null, false);
        }

        public void SlowWorld(World w)
        {
            if (done || w.Tick < 150 || w.Tick < next || w.Settings.Server is not null ||
                w.Start.Kind != WorldStartKind.Load || w.Players.Seats.Count != 1 ||
                !string.Equals(w.Start.SaveFolder, savedAt, StringComparison.OrdinalIgnoreCase)) return;
            next = w.Tick + 300;
            var rows = w.Platoons.All.Where(x => x.Faction == 23 && x.HoldOwner == Hold && !x.Pinned &&
                x.Campaign is null && x.ModGoal is {} g && Vector2.DistanceSquared(g, Goal) < 1 &&
                x.ModTags.ContainsKey(Hold)).Take(2).ToArray();
            if (rows is not [var a] || (seen is not null && !ReferenceEquals(seen, a)))
            {
                if (w.Tick > 3500) Finish(w.Tick, "native-hold-unavailable-or-changed", null, false, null);
                return;
            }
            seen = a;
            var (qty, live) = ObserveCarrier(a, w);
            var count = a.Route?.Count ?? 0;
            if (count > 0 && a.RouteGoal == a.ModGoal && qty == 2)
            {
                if (start < 0) start = a.RouteStep;
                max = Math.Max(max, a.RouteStep);
                samples++;
            }
            var distance = Vector2.Distance(a.Position, Goal);
            if (arrival < 0 && a.ModArrived && (a.State == PlatoonState.Loaded || distance <= 100)) arrival = w.Tick;
            var region = WorldLayout.ZoneOf(a.Position.X, a.Position.Y);
            var pop = w.SystemOf<PopulationSystem>();
            var b = w.Buildings.Find(Site);
            var ready = b is { TownBuilt: true, Complete: true, Destroyed: false, Owner: 23, TownSiteIndex: 244 } &&
                b.Record == "5351-furniture_otto.mod" && pop?.Data.FactionId(b.Owner) == Faction &&
                w.ActiveZones?.Contains(b.Zone) == true;
            long? depot = null;
            if (ready && w.Machines.Find(Site) is { Site: Site, Data.IsStorage: true, ShopStock: false, Storage: {} store })
                depot = store.All().Where(x => x.Record == Cargo).Sum(x => (long)x.Quantity);
            if (samples < 4 || a.RouteStep >= 95 || w.Tick % 3000 < 300 || arrival >= 0)
                log(FormattableString.Invariant($"M09_LATE_TRACE tick={w.Tick} stable={Carrier} runtime={a.Id} routePoints={count} step={a.RouteStep} nativeArrived={a.ModArrived} distance={distance:F1} state={a.State} active={w.ActiveZones?.Contains(region)} loaded={w.LoadedZones?.Contains(region)} requested={w.RequestedZones?.Contains(region)} carrierLive={live} carrierUnits={qty?.ToString() ?? "unknown"} depotReady={ready} depotUnits={depot?.ToString() ?? "unknown"} lotIdentity=unknown"));
            if ((arrival >= 0 && live && depot.HasValue) || (arrival >= 0 && w.Tick - arrival >= 3600) || w.Tick >= 60000)
                Finish(w.Tick, arrival >= 0 ? "native-arrival-observed" : "bounded-no-native-arrival", qty, live, depot);
        }
        void Finish(long tick, string reason, long? qty, bool live, long? depot)
        {
            done = true;
            log($"M09_LATE_END tick={tick} reason={reason} arrivalTick={arrival} steps={start}->{max} samples={samples} carrierLive={live} carrierUnits={qty?.ToString() ?? "unknown"} depotUnits={depot?.ToString() ?? "unknown"} lotIdentity=unknown deliveryClaim=False readOnly=True");
        }
    }
}
