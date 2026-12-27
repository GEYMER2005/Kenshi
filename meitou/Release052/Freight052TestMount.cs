using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Meitou;

// Standalone QA entry point; the main release must link only the freight implementation.
public sealed class Freight052TestMount : IMod
{
    public void Initialize(ModContext ctx)
    {
        Freight052.Register(ctx);
        // Distinct read-only witness: no dependency on the freight receipt, route tag or outcome log.
        var file = Path.Combine(ctx.Folder,"freight052-observe.json");
        if (!File.Exists(file)) return;
        try
        {
            if (new FileInfo(file).Length > 4096) return;
            var input = JsonSerializer.Deserialize<WitnessSpec>(File.ReadAllText(file));
            if (input is null || Freight052Plan.QASave(input.SaveFolder) is not {} path || input.Carrier == 0 ||
                string.IsNullOrWhiteSpace(input.Item) || string.IsNullOrWhiteSpace(input.DepotId)) return;
            ctx.AddSystem("freight052-read-native", _ => new Observe(input with { SaveFolder = path },ctx.Log),SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        { ctx.Log("FREIGHT052_NATIVE observer skipped: " + ex.Message); }
    }

    private sealed record WitnessSpec(string SaveFolder,ulong Carrier,int Faction,string Item,string DepotId,string? DecoyDepotId);

    private sealed class Observe(WitnessSpec s,Action<string> log) : ITickSystem
    {
        private long next;
        private long? Count(Inventory? grid) =>
            grid is null ? null : grid.All().Where(x=>x.Record==s.Item).Sum(x=>(long)x.Quantity);
        public void SlowWorld(World w)
        {
            if (w.Tick < next || w.Settings.Server is not null || w.Players.Seats.Count != 1 ||
                !string.Equals(Freight052Plan.QASave(w.Start.SaveFolder),s.SaveFolder,StringComparison.OrdinalIgnoreCase)) return;
            next = w.Tick + 45;
            var id = new LastingId(s.Carrier);
            var carrier = w.LastingIds.Find(id);
            long? cargo=null, wallet=null;
            Platoon? p=null;
            System.Numerics.Vector3? physical=null;
            if (w.Characters.TryResolveNext(carrier,out var i) &&
                w.Characters.Cold(i) is { IsPlayer:false } cold && cold.LastingId==id && cold.Faction==s.Faction)
            {
                cargo = Count(cold.Inventory);
                physical = w.Characters.Next[i].Position;
                if (w.Squads.Find(cold.SquadId) is {} owner)
                {
                    wallet = owner.Money;
                    p = w.Platoons.Find(owner.PlatoonId);
                }
            }
            else
            {
                var rows = w.Platoons.All.Where(x=>x.Faction==s.Faction && x.State==PlatoonState.Unloaded && x.Stored is not null)
                    .SelectMany(x=>x.Stored!.Members.Where(m=>!m.Cold.IsPlayer && m.Cold.LastingId==id)
                        .Select(m=>(Platoon:x, Inventory:m.Cold.Inventory))).Take(2).ToArray();
                if (rows is [var archived])
                {
                    p=archived.Platoon;
                    cargo=Count(archived.Inventory);
                    wallet=p.Money;
                }
            }
            var depot = w.Machines.Find(s.DepotId);
            var decoy = s.DecoyDepotId is {} other ? w.Machines.Find(other) : null;
            log("FREIGHT052_NATIVE "+ JsonSerializer.Serialize(new
            {
                tick=w.Tick, carrier=s.Carrier.ToString(), item=s.Item, cargo, wallet, playerCats=w.Player.Money,
                target=s.DepotId, targetStock=Count(depot?.Storage), decoy=s.DecoyDepotId, decoyStock=Count(decoy?.Storage),
                platoon=p?.Id, state=p?.State.ToString(), roadStep=p?.RouteStep, waypoints=p?.Route?.Count, arrived=p?.ModArrived,
                mapX=p?.Position.X, mapZ=p?.Position.Y, realX=physical?.X, realY=physical?.Y, realZ=physical?.Z
            }));
        }
    }
}
