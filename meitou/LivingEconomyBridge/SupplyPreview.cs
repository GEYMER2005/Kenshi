using System;
using System.Linq;
using System.Numerics;
using Meitou.Simulation.Production;
using Meitou.Modding;
using Meitou.Simulation.Construction;

namespace LivingEconomyBridge.Meitou;

internal static class SupplyPreview
{
    internal static void Register(ModContext context)
    {
        context.AddConsoleCommand("leb-supply", "leb-supply <source site ID> <destination site ID>",
            "Preview a small transfer between two loaded production machines.", Preview);
        context.AddConsoleCommand("leb-source", "leb-source <destination site ID>",
            "Find the closest compatible loaded source with the same building owner.", FindSource);
    }

    private static string Preview(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 2 || command.Arguments[0] == command.Arguments[1])
            return "Usage: leb-supply <source site ID> <different destination site ID>";

        var machines = command.Snapshot.Machines;
        var source = machines.FirstOrDefault(row => row.Site == command.Arguments[0]);
        var destination = machines.FirstOrDefault(row => row.Site == command.Arguments[1]);
        if (source is null || destination is null)
            return "Both machines must appear in the loaded production snapshot.";

        if (source.Output is not { } output || string.IsNullOrEmpty(output.Item))
            return "The source has no standard production output.";
        long demand = destination.Inputs
            .Where(slot => slot.Item == output.Item && !slot.Idle)
            .Sum(slot => Math.Max(0L, (long)slot.Capacity - slot.Count));
        long available = Math.Max(0L, (long)output.Count - 1);
        long amount = Math.Min(4L, Math.Min(available, demand));
        return $"Preview {source.Site} -> {destination.Site}: {output.Name} [{output.Item}]; source {output.Count}; destination demand {demand}; suggested units {amount}";
    }

    private static string FindSource(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 1)
            return "Usage: leb-source <destination site ID>";

        string id = command.Arguments[0];
        var snapshot = command.Snapshot;
        var destination = snapshot.Machines.FirstOrDefault(machine => machine.Site == id);
        var target = snapshot.Buildings.FirstOrDefault(building => building.Id == id && building.Complete && building.Owner >= 0);
        if (destination is null || target is null)
            return "The destination needs a loaded machine and a completed building with a known owner.";

        var candidates =
            from machine in snapshot.Machines
            where machine.Site != id && machine.Record != destination.Record && machine.Output.HasValue
            let output = machine.Output.GetValueOrDefault()
            where output.Count > 1 && !string.IsNullOrEmpty(output.Item)
            join building in snapshot.Buildings on machine.Site equals building.Id
            where building.Complete && building.Owner == target.Owner
            let amount = TransferAmount(output.Count, EmptyInputDemand(destination, output.Item))
            where amount > 0
            let distance = Vector3.DistanceSquared(building.Position, target.Position)
            where distance <= ConstructionSystem.SourceRangeSquared
            select new { machine.Site, output.Name, output.Item, amount, distance };
        var source = candidates.OrderBy(candidate => candidate.distance)
            .ThenBy(candidate => candidate.Site, StringComparer.Ordinal).FirstOrDefault();
        return source is null
            ? "No nearby same-owner source has surplus for an empty compatible input."
            : $"Suggested source {source.Site} -> {id}: {source.Name} [{source.Item}]; suggested units {source.amount}";
    }

    private static long Demand(MachineSnapshot destination, string item) =>
        destination.Inputs.Where(slot => slot.Item == item && !slot.Idle)
            .Sum(slot => Math.Max(0L, (long)slot.Capacity - slot.Count));

    private static long EmptyInputDemand(MachineSnapshot destination, string item) =>
        destination.Inputs.Where(slot => slot.Item == item && !slot.Idle && slot.Count == 0)
            .Sum(slot => Math.Max(0L, slot.Capacity));

    private static long TransferAmount(int stock, long demand) =>
        Math.Min(4L, Math.Min(Math.Max(0L, (long)stock - 1), demand));
}
