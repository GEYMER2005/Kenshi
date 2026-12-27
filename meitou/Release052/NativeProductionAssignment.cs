using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Production;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;

namespace LivingEconomyBridge.Meitou;

// Installs precisely one persistent native work assignment, with no custom economy
// mutations or save state. The native scheduler, inventories and recipe own all progress.
internal sealed class NativeProductionAssignment(Action<string> log) : ITickSystem
{
    internal sealed record Assign(CharacterId Worker, string Site) : SimCommand;

    internal static void Register(ModContext context)
    {
        context.AddSystem("leb-native-production", _ => new NativeProductionAssignment(context.Log), SystemAnchor.End);
        context.AddConsoleCommand("leb-produce", "leb-produce <ID станка>",
            "Назначить выбранного бойца на постоянную работу у своего переработчика.", Queue);
    }

    private static string Queue(ConsoleCommandContext command)
    {
        if (command.Arguments.Count != 1 || command.Selected.Count != 1 || command.Arguments[0].Length is < 1 or > 256)
            return "Выбери одного бойца: leb-produce <ID станка>.";
        var actor = command.Snapshot.Characters.FirstOrDefault(c => c.Id == command.Selected[0]);
        if (actor is not { IsPlayer: true })
            return "Нужен персонаж игрока.";
        string site = command.Arguments[0];
        if (!command.Snapshot.Buildings.Any(b => b.Id == site && b.Complete) ||
            !command.Snapshot.Machines.Any(m => m.Site == site && !m.IsContainer && !m.IsAutomatic && m.Inputs.Any()))
            return "Нужен загруженный готовый переработчик с входящим сырьём.";
        command.Enqueue(new Assign(command.Selected[0], site) { Tick = command.Tick });
        return "Запрошено назначение. Результат проверки сообщает журнал; запасы не изменяются.";
    }

    public void Inputs(World world, IReadOnlyList<SimCommand> commands)
    {
        foreach (var request in commands.OfType<Assign>())
        {
            var reason = Apply(world, request);
            log($"LEB052 production: {reason}; site={request.Site}; worker={request.Worker}; tick={world.Tick}");
        }
    }

    private static string Apply(World w, Assign q)
    {
        if (w.Settings.Server is not null || w.Players.Seats.Count != 1 || q.Seat != 0)
            return "rejected-not-local-single-player";
        if (q.Site.Length is < 1 or > 256 || !w.Characters.TryResolveNext(q.Worker, out var slot) ||
            !w.Characters.IsAlive(q.Worker) ||
            w.Characters.Cold(slot) is not { IsPlayer: true, InCombat: false, Fleeing: false, IsImprisoned: false,
                Medical: { Dead: false, Incapacitated: false }, Inventory: { } } actor ||
            actor.Age < 0.9f || !actor.CarriedBy.IsNone || !actor.Carrying.IsNone ||
            actor.OrderQueue.Count != 0 || actor.Operating || CarrySystem.Asleep(w.Characters, slot))
            return "rejected-worker-unavailable";
        if (w.Buildings.Find(q.Site) is not { Complete: true, Destroyed: false, Stowed: false } target ||
            target.Owner != actor.Faction || w.ActiveZones?.Contains(target.Zone) != true)
            return "rejected-not-owned-loaded-completed";
        if (w.Machines.Find(q.Site) is not { Data: { Unattended: false, IsProducer: true, IsResearch: false, IsFuelGenerator: false },
                Farm: null, Craft: null, Output: { } } machine ||
            !machine.Inputs.Any(x => x.Rate > 0) || machine.Data.MaxOperators < 1)
            return "rejected-not-staffed-processor";
        var at = w.Characters.Next[slot].Position;
        if (w.ActiveZones?.Contains(WorldLayout.ZoneOf(at.X, at.Z)) != true ||
            Vector3.DistanceSquared(at, target.Position) is not (>= 0 and <= 250000))
            return "rejected-worker-too-far";
        // Never displace an existing schedule or enqueue a competing direct order.
        if (actor.Jobs.Count != 0)
            return "rejected-existing-schedule";
        return PermaJobs.Add(actor, TaskType.OperateMachinery, new PermaJob(TaskType.OperateMachinery, q.Site))
            ? "assigned-native-job" : "native-job-rejected";
    }
}
