using System;
using System.Linq;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

internal static class SupplyPreview
{
    internal static void Register(ModContext context)
    {
        context.AddConsoleCommand("leb-supply", "leb-supply <source site ID> <destination site ID>",
            "Preview a small transfer between two loaded production machines.", Preview);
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
}
