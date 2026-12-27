using System.Linq;
using Meitou.Modding;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

internal static class NativeHaulOrder
{
    internal static void Register(ModContext context)
    {
        context.AddConsoleCommand("leb-haul", "leb-haul <machine site ID>",
            "Order one selected worker to operate a machine and use its native supply behavior.", Queue);
    }

    private static string Queue(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 1 || command.Selected.Count != 1)
            return "Select exactly one character and enter leb-haul <machine site ID>.";

        var worker = command.Snapshot.Characters.FirstOrDefault(c => c.Id == command.Selected[0]);
        if (worker is not { IsPlayer: true })
            return "The selected worker must belong to the player.";

        string site = command.Arguments[0];
        var machine = command.Snapshot.Machines.FirstOrDefault(row => row.Site == site);
        var building = command.Snapshot.Buildings.FirstOrDefault(row => row.Id == site);
        if (machine is not { IsContainer: false } || building is not { Complete: true })
            return "The target must be a loaded, completed machine.";
        if (!machine.IsAutomatic && !machine.Inputs.Any())
            return "A manually operated target must have an input section.";

        command.Enqueue(new OperateOrder([command.Selected[0]], site) { Tick = command.Tick });
        return $"Native operate order queued for {site}. Meitou decides whether to accept the order and which stock to take.";
    }
}
