using System;
using System.IO;
using System.Text.Json;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;

namespace LivingEconomyBridge.Meitou;

internal sealed record AutoHaulRule(string SaveFolder, int WorkerSlot, int WorkerGeneration, string Site)
{
    internal static void Register(ModContext context)
    {
        string path = Path.Combine(context.Folder, "auto-haul.json");
        if (!File.Exists(path))
            return;

        try
        {
            var rule = JsonSerializer.Deserialize<AutoHaulRule>(File.ReadAllText(path),
                new JsonSerializerOptions { RespectRequiredConstructorParameters = true });
            if (rule is null || string.IsNullOrWhiteSpace(rule.SaveFolder) ||
                !Path.IsPathFullyQualified(rule.SaveFolder) || rule.WorkerSlot < 0 ||
                rule.WorkerGeneration < 0 || string.IsNullOrWhiteSpace(rule.Site))
            {
                context.Log("Automatic haul ignored: expected a full save path, worker and machine.");
                return;
            }

            context.AddSystem("one-worker-auto-haul", _ => new ScopedAutoHaul(rule, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            context.Log($"Automatic haul ignored: {ex.Message}");
        }
    }
}

internal sealed class ScopedAutoHaul(AutoHaulRule rule, Action<string> log) : ITickSystem, IWorldReady
{
    private readonly CharacterId worker = new(rule.WorkerSlot, rule.WorkerGeneration);
    private bool enabled;

    public void Ready(World world, bool fromSave)
    {
        enabled = fromSave && string.Equals(world.Start.SaveFolder, rule.SaveFolder, StringComparison.OrdinalIgnoreCase);
        if (enabled)
            log($"Automatic haul armed: worker {worker}; machine {rule.Site}.");
    }

    public void SlowWorld(World world)
    {
        if (!enabled || world.Tick % 300 != 0 ||
            !world.Characters.TryResolveNext(worker, out int slot) ||
            world.Characters.Cold(slot) is not { IsPlayer: true, CombatRunning: false, Running: null } character ||
            character.Jobs.Count != 0 || character.OrderQueue.Count != 0 ||
            world.Machines.Find(rule.Site) is not { Data.IsAutomatic: true, HasEmptyInputs: true })
            return;

        const TaskType row = TaskType.OperateAutomaticMachinery;
        if (!world.CanOrder(row, worker, site: rule.Site).Can)
            return;

        var result = world.GiveOrder(worker, row, site: rule.Site, queued: true);
        log($"Automatic haul order: worker {worker}; machine {rule.Site}; result {result}; tick {world.Tick}.");
    }
}
