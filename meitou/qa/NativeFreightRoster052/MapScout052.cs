using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.World;
using Meitou.Simulation.Factions;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Qa;

public sealed class MapScout052 : IMod
{
    private static readonly string RunMode = "LEB052-NATIVE-FREIGHT-SCOUT";
    private static readonly StringComparison Comparison = OperatingSystem.IsWindows()
        ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static bool OrdinaryDirectory(string path)
        => Directory.Exists(path) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0;

    public void Initialize(ModContext context)
    {
        if (Environment.GetEnvironmentVariable("LEB052_SCOUT_MODE") != RunMode ||
            Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not { } raw ||
            Environment.GetEnvironmentVariable("KENSHI_PATH") is not { } game ||
            !Path.IsPathFullyQualified(raw) || !Path.IsPathFullyQualified(game))
            return;
        try
        {
            string profile = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            string? root = Path.GetDirectoryName(profile);
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrEmpty(local) || root is null || !Regex.IsMatch(Path.GetFileName(root),
                @"^Kenshi-FreightScout052-Run-[0-9]{8}-[0-9]{9}$", RegexOptions.CultureInvariant) ||
                !string.Equals(Path.GetDirectoryName(root), local, Comparison) ||
                !string.Equals(profile, Path.Combine(root, "profile"), Comparison) ||
                !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(game)), Path.Combine(root, "game"), Comparison) ||
                !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(context.Folder)),
                    Path.Combine(root, "game", "mods", "LEBFreightScout052"), Comparison))
                return;
            if (!(new[] { root, profile, Path.Combine(root, "game"), Path.Combine(root, "game", "mods"), context.Folder })
                .All(OrdinaryDirectory)) return;

            string saveRoot = Path.Combine(profile, "save");
            string save = Path.Combine(saveRoot, "Bridge-QA-FreightScout052");
            if ((Directory.Exists(saveRoot) && !OrdinaryDirectory(saveRoot)) ||
                (Directory.Exists(save) && !OrdinaryDirectory(save))) return;
            context.AddSystem("leb-freight-scout-052", _ => new Scout(context.Log, save), SystemAnchor.End);
        }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException)
        { context.Log("FREIGHT052_SCOUT invalid isolated scope; not armed"); }
    }

    private sealed class Scout(Action<string> log, string onlySave) : ITickSystem, IWorldReady
    {
        private long next;
        private int samples;
        private int? merchantFaction;
        private Vector3 pickup;
        private ItemInstance? sample;
        private bool enabled;
        private readonly HashSet<int> mapped = [];
        private readonly HashSet<int> shopWitnesses = [];
        private readonly HashSet<(int,ulong)> witnessed = [];

        public void Ready(World w, bool fromSave)
        {
            enabled = w.Settings.Server is null && w.Players.Seats.Count == 1 &&
                (!fromSave ? string.IsNullOrEmpty(w.Start.SaveFolder) :
                    string.Equals(w.Start.SaveFolder, onlySave, Comparison));
            if (enabled) log("FREIGHT052_SCOUT armed readOnly=True");
        }

        public void SlowWorld(World w)
        {
            if (!enabled || w.Tick < next || w.Settings.Server is not null || w.Players.Seats.Count != 1 ||
                w.SystemOf<PopulationSystem>()?.Data is not { } population ||
                w.ActiveZones is not { } zones) return;
            next = w.Tick + 300;
            if (++samples > 160) { enabled = false; log("FREIGHT052_SCOUT_END boundedSamples=160"); return; }

            var seat = w.Players.Seats[0];
            var selection = seat.Selection.FirstOrDefault();
            var characters = w.Characters;
            if (!characters.TryResolveNext(selection, out int posSlot) ||
                characters.Cold(posSlot) is not { IsPlayer:true }) return;
            Vector3 position = characters.Next[posSlot].Position;
            if (!Finite(position)) return;

            if (sample is null)
            {
                foreach (var m in w.Squads.All.Where(x => x.Shop?.Building is not null &&
                            x.Faction != seat.Faction.Index && characters.IsAlive(x.Leader) &&
                            characters.TryResolveNext(x.Leader, out _))
                         .Select(x => (Squad:x, At:characters.Next[x.Leader.Slot].Position))
                         .Where(x => Finite(x.At) && Vector3.DistanceSquared(x.At, position) <= 4000*4000)
                         .OrderBy(x => Vector3.DistanceSquared(x.At, position)).Take(128))
                {
                    if (m.Squad.Shop is not { Building:{} building } shop ||
                        population.Sites.FirstOrDefault(x => x.Index == shop.Terms.Site) is not {} nativeTown ||
                        nativeTown.InstanceId is not {} town ||
                        nativeTown.Buildings.Where(x => x.Key == building || x.RuntimeKey == building).Take(2).ToArray() is not [{ } declared])
                        continue;
                    var physical=w.Buildings.Find(building) ?? (declared.RuntimeKey is {} runtimeKey ? w.Buildings.Find(runtimeKey) : null);
                    if (physical is {Destroyed:true} or {Complete:false}) continue;
                    // Read-only witness only: registration and a live counter inventory are
                    // enough to scout; approval of a freight pickup still needs site/contact.
                    if(shopWitnesses.Add(m.Squad.Id))
                        Report("SHOP",new {tick=w.Tick, faction=m.Squad.Faction, town, building,
                            leader="c:"+m.Squad.Leader, physicalBuilding=physical is not null,
                            stockRows=shop.Stock?.Items.Count()??0, fixtures=shop.Containers.Count()});

                    var bags = new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
                    if (shop.Stock is { } stock) bags.Add(stock);
                    foreach (string key in shop.Containers)
                        if (w.Fixtures.Find(key)?.Contents is { } container) bags.Add(container);
                    var rows = bags.SelectMany(x => x.Items)
                        .Where(x => x.Mark == StolenMark.None && PlainGoodsIdentity.Eligible(x) && population.Items.Info(x.Record) is not null)
                        .OrderBy(x => x.IsFood).ThenBy(x => x.Record,StringComparer.Ordinal).ToArray();
                    var nativeSample = rows.FirstOrDefault();
                    if (nativeSample is null ||
                        PlainGoodsIdentity.CopyExact(nativeSample) is not { } detached) continue;
                    sample = detached;
                    pickup = m.At;
                    merchantFaction = m.Squad.Faction;
                    Report("SOURCE", new {tick=w.Tick, faction=merchantFaction, town, building,
                        leader=m.Squad.Leader.ToString(), physicalBuilding=physical is not null, x=pickup.X, y=pickup.Y, z=pickup.Z, sku=sample.Record,
                        sameVariantUnits=rows.Where(x => PlainGoodsIdentity.CanCompare(x,sample)).Sum(x => (long)x.Quantity)});
                    break;
                }
            }

            if (sample is not { } sku || merchantFaction is not int faction)
            { if (samples%5==1) Report("WAIT", new {tick=w.Tick, reason="no physical stationary shop in observer radius"}); return; }

            var nearby = w.Platoons.All.Where(p => p.Faction == faction && Finite(p.Position) &&
                Vector2.DistanceSquared(p.Position, new(pickup.X,pickup.Z)) <= 64000f*64000f)
                .ToArray();
            var freeMap = nearby.Where(p => !p.Pinned && !p.Held && !p.ModSpawned && p.Campaign is null).ToArray();
            foreach (var p in freeMap.Where(x => x.State != PlatoonState.Loaded)
                         .OrderBy(p => Vector2.DistanceSquared(p.Position,new(pickup.X,pickup.Z))).Take(8))
            {
                if (!mapped.Add(p.Id)) continue;
                var stored = p.Stored?.Members.Where(x => x.Cold.LastingId.Value != 0 && !x.Cold.IsPlayer).Take(64).ToArray();
                var archiveCargo = stored?.Where(x => x.Cold.Inventory is not null).Select(x => new
                {
                    stable=x.Cold.LastingId.Value.ToString(),
                    sameSku=Count(x.Cold.Inventory!,sku,false),
                    sameVariant=Count(x.Cold.Inventory!,sku,true)
                }).ToArray();
                Report("MAP", new {tick=w.Tick, id=p.Id, faction, x=p.Position.X, z=p.Position.Y,
                    state=p.State.ToString(), archiveCargo, sku=sku.Record, claim="map-only"});
            }

            int seen = 0;
            foreach (var p in freeMap.Where(x => x.State == PlatoonState.Loaded && x.SquadId >= 0))
            {
                if (w.Squads.Find(p.SquadId) is not { Shop:null } group || group.PlatoonId != p.Id ||
                    group.Faction!=faction || group.Ai?.Contract is not null ||
                    group.Leader.IsNone || !group.Members.Contains(group.Leader) ||
                    !characters.TryResolveNext(group.Leader, out int slot) || !characters.IsAlive(group.Leader) ||
                    characters.Cold(slot) is not {IsPlayer:false, InCombat:false, Fleeing:false, IsImprisoned:false,
                    Medical:{Dead:false,Incapacitated:false}, Inventory:{} bag} n ||
                    n.Faction != faction || n.LastingId.Value == 0 || !n.Carrying.IsNone || !n.CarriedBy.IsNone ||
                    n.OrderQueue.Count != 0 || n.Running?.Source.ToString() is "Job" or "Order" ||
                    CarrySystem.Asleep(characters,slot)) continue;
                var at=characters.Next[slot].Position;
                if (!Finite(at) || !zones.Contains(WorldLayout.ZoneOf(at.X,at.Z))) continue;
                seen++;
                if (!witnessed.Add((p.Id,n.LastingId.Value))) continue;
                Report("LIVE", new {tick=w.Tick, id=p.Id, faction, stable=n.LastingId.Value.ToString(), x=at.X, y=at.Y, z=at.Z,
                    members=group.Members.Count, sku=sku.Record, sameSku=Count(bag,sku,false), sameVariant=Count(bag,sku,true),
                    previouslyMapped=mapped.Contains(p.Id), canFitOne=bag.HasRoomFor(sku.WithQuantity(1)),
                    claim="observed-not-reserved"});
            }
            if (samples%5==1)
                Report("COUNTS",new {tick=w.Tick,faction,all=nearby.Length, freeMap=freeMap.Length,
                    liveVerified=seen,held=nearby.Count(x=>x.Held),pinned=nearby.Count(x=>x.Pinned),mapEver=mapped.Count});
        }

        private void Report(string key,object payload) =>
            log("FREIGHT052_SCOUT_" + key + " " + JsonSerializer.Serialize(payload));
        private static bool Finite(Vector2 p) => float.IsFinite(p.X)&&float.IsFinite(p.Y);
        private static bool Finite(Vector3 p) => float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z);
        private static long Count(Inventory inventory,ItemInstance item,bool exact) => inventory.All()
            .Where(x => x.Mark == StolenMark.None && x.Record == item.Record && (!exact || PlainGoodsIdentity.CanCompare(x,item)))
            .Sum(x => (long)Math.Max(0,x.Quantity));
    }
}
