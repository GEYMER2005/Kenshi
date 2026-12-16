using System.Linq;
using Meitou.Modding;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

internal static class NativeHaulOrder
{
    internal static void Register(ModContext context)
    {
        context.AddConsoleCommand("leb-haul", "leb-haul <automatic machine site ID>",
            "Order one selected character to use the native auto-haul action.", Queue);
    }

    private static string Queue(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 1 || command.Selected.Count != 1)
            return "Select exactly one character and enter leb-haul <automatic machine site ID>.";

        string site = command.Arguments[0];
        var machine = command.Snapshot.Machines.FirstOrDefault(row => row.Site == site);
        var building = command.Snapshot.Buildings.FirstOrDefault(row => row.Id == site);
        if (machine is not { IsAutomatic: true, IsContainer: false } || building is not { Complete: true })
            return "The target must be a loaded, completed automatic machine.";

        command.Enqueue(new OperateOrder([command.Selected[0]], site) { Tick = command.Tick });
        return $"Native auto-haul action queued for {site}. Meitou decides whether to accept the order and which stock to take.";
    }
}
