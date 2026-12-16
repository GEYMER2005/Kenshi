using System.Linq;
using Meitou.Modding;

namespace LivingEconomyBridge.Meitou;

internal static class CargoSnapshot
{
    internal static void Register(ModContext context)
    {
        context.AddConsoleCommand("leb-cargo", "leb-cargo <source site ID> <destination site ID>",
            "Read the same item at both machines and in the selected carrier's published inventory.", command =>
        {
            string observation = Read(command);
            context.Log(observation);
            return observation;
        });
    }

    private static string Read(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 2 || command.Selected.Count != 1 ||
            command.Arguments[0] == command.Arguments[1])
            return "Select one carrier and enter leb-cargo <source site ID> <different destination site ID>.";

        var snapshot = command.Snapshot;
        var source = snapshot.Machines.FirstOrDefault(row => row.Site == command.Arguments[0]);
        var destination = snapshot.Machines.FirstOrDefault(row => row.Site == command.Arguments[1]);
        if (source?.Output is not { } output || destination is null || string.IsNullOrEmpty(output.Item))
            return "Both machines and a named source output must be visible.";

        var inputs = destination.Inputs.Where(slot => !slot.Idle && slot.Item == output.Item).ToArray();
        if (inputs.Length == 0)
            return "No compatible destination input is visible.";

        var carrier = snapshot.Characters.FirstOrDefault(character => character.Id == command.Selected[0]);
        var inventory = carrier?.ItemGrid;
        string carried = inventory is null
            ? "unavailable"
            : inventory.Items.Where(item => item.Record == output.Item).Sum(item => (long)item.Quantity).ToString();
        long received = inputs.Sum(slot => (long)slot.Count);
        return $"Tick {snapshot.Tick}; {output.Item}; source {source.Site}: {output.Count}; carrier {command.Selected[0]} visible grid: {carried}; destination {destination.Site}: {received}";
    }
}
