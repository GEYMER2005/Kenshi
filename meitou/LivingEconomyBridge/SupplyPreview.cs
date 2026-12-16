using System;
using System.Linq;
using System.Collections.Generic;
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
        context.AddConsoleCommand("leb-plan", "leb-plan <destination site ID> <destination site ID> [...]",
            "Preview several deliveries without allocating the same stock twice.", Plan);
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
        long demand = Demand(destination, output.Item);
        long amount = TransferAmount(output.Count, demand);
        return $"Preview {source.Site} -> {destination.Site}: {output.Name} [{output.Item}]; source {output.Count}; destination demand {demand}; suggested units {amount}";
    }

    private static string FindSource(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 1)
            return "Usage: leb-source <destination site ID>";

        return Suggest(command, command.Arguments[0], new Dictionary<string, long>(StringComparer.Ordinal));
    }

    private static string Plan(ConsoleCommandContext command)
    {
        if (command.Arguments.Count is < 2 or > 8 ||
            command.Arguments.Distinct(StringComparer.Ordinal).Count() != command.Arguments.Count)
            return "Usage: leb-plan <2 to 8 distinct destination site IDs>";

        var reserved = new Dictionary<string, long>(StringComparer.Ordinal);
        return string.Join(Environment.NewLine, command.Arguments.Select(id => Suggest(command, id, reserved)));
    }

    private static string Suggest(ConsoleCommandContext command, string id, Dictionary<string, long> reserved)
    {
        var snapshot = command.Snapshot;
        var destination = snapshot.Machines.FirstOrDefault(machine => machine.Site == id);
        var target = snapshot.Buildings.FirstOrDefault(building => building.Id == id && building.Complete && building.Owner >= 0);
        if (destination is null || target is null)
            return $"{id}: destination needs a loaded machine and a completed building with a known owner.";

        var candidates =
            from machine in snapshot.Machines
            where machine.Site != id && machine.Record != destination.Record && machine.Output.HasValue
            let output = machine.Output.GetValueOrDefault()
            where output.Count > 1 && !string.IsNullOrEmpty(output.Item)
            join building in snapshot.Buildings on machine.Site equals building.Id
            where building.Complete && building.Owner == target.Owner
            let amount = TransferAmount(output.Count - reserved.GetValueOrDefault(machine.Site), EmptyInputDemand(destination, output.Item))
            where amount > 0
            let distance = Vector3.DistanceSquared(building.Position, target.Position)
            where distance <= ConstructionSystem.SourceRangeSquared
            select new { machine.Site, output.Name, output.Item, amount, distance };
        var source = candidates.OrderBy(candidate => candidate.distance)
            .ThenBy(candidate => candidate.Site, StringComparer.Ordinal).FirstOrDefault();
        if (source is null)
            return $"{id}: no nearby same-owner source has unallocated surplus for an empty compatible input.";

        reserved[source.Site] = reserved.GetValueOrDefault(source.Site) + source.amount;
        return $"Suggested source {source.Site} -> {id}: {source.Name} [{source.Item}]; suggested units {source.amount}";
    }

    private static long Demand(MachineSnapshot destination, string item) =>
        destination.Inputs.Where(slot => slot.Item == item && !slot.Idle)
            .Sum(slot => Math.Max(0L, (long)slot.Capacity - slot.Count));

    private static long EmptyInputDemand(MachineSnapshot destination, string item) =>
        destination.Inputs.Where(slot => slot.Item == item && !slot.Idle && slot.Count == 0)
            .Sum(slot => Math.Max(0L, slot.Capacity));

    private static long TransferAmount(long stock, long demand) =>
        Math.Min(4L, Math.Min(Math.Max(0L, stock - 1), demand));
}
