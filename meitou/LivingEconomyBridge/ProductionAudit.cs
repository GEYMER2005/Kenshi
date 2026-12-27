using System;
using System.Collections.Generic;
using System.IO;
using System.Globalization;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

internal sealed class ProductionAudit(HashSet<string> products, Action<string> log) : IItemCreatedObserver, IItemUseObserver
{
    internal static void Register(ModContext context)
    {
        RegisterReadOnly(context);

        string path = Path.Combine(context.Folder, "production-audit.txt");
        if (!File.Exists(path))
            return;

        try
        {
            var products = File.ReadLines(path)
                .Select(line => line.Trim())
                .Where(line => line.Length > 0)
                .Distinct(StringComparer.Ordinal)
                .Take(17)
                .ToHashSet(StringComparer.Ordinal);
            if (products.Count is < 1 or > 16 || products.Any(id => id.Length > 256))
            {
                context.Log("Production audit ignored: use 1 to 16 item record IDs.");
                return;
            }

            context.AddSystem("production-audit", _ => new ProductionAudit(products, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            context.Log($"Production audit ignored: {ex.Message}");
        }
    }

    internal static void RegisterReadOnly(ModContext context) =>
        context.AddConsoleCommand("leb-machine", "leb-machine [site ID]", "Read a loaded production machine.", ReadMachine);

    private static string ReadMachine(ConsoleCommandContext command)
    {
        string site = string.Join(" ", command.Arguments);
        var machine = command.Snapshot.Machines.FirstOrDefault(row => site.Length == 0 || row.Site == site);
        if (machine is null)
            return "No matching loaded machine.";

        string inputs = string.Join(", ", machine.Inputs.Select(slot => $"{slot.Name} {slot.Count}/{slot.Capacity}"));
        string output = machine.Output is { } slot ? $"{slot.Name} {slot.Count}/{slot.Capacity}" : "none";
        if (machine.Craft is { } craft)
            output = $"{craft.Done.Count} finished stacks; {craft.Queue.Count} queued jobs";
        return $"{machine.Record} [{machine.Site}]; operators {machine.Operators}/{machine.MaxOperators}; inputs: {inputs}; output: {output}";
    }

    public void Created(World world, in ItemCreated item)
    {
        if (item.Kind == ItemCreatedKind.Crafted && products.Contains(item.Item.Record))
            log($"Crafted: {item.Item.Record}; units {item.Item.Quantity}; crafter {item.Character}; tick {item.Tick}.");
    }

    public void ItemUsedUp(World world, in ItemUsed item)
    {
        if (item.Kind == ItemUseKind.MachineInput && products.Contains(item.Record))
            log($"Machine input consumed: {item.Record}; amount {item.Amount.ToString(CultureInfo.InvariantCulture)}; site {item.Site}; tick {item.Tick}.");
    }
}
