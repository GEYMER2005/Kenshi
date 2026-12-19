using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Production;
using System.Text.Json;
using Meitou.Data.Gameplay.Ai;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Player;

namespace LivingEconomyBridge.Meitou;

internal sealed record AutoHaulRule(string SaveFolder, ulong Worker, string Site, string? SupplyItem = null)
{
    internal static void Register(ModContext context)
    {
        string path = Path.Combine(context.Folder, "auto-haul.json");
        if (!File.Exists(path))
            return;

        try
        {
            if (new FileInfo(path).Length > 16384)
                throw new InvalidDataException("Rule file exceeds 16 KiB.");

            using var json = JsonDocument.Parse(File.ReadAllText(path));
            var options = new JsonSerializerOptions { RespectRequiredConstructorParameters = true };
            AutoHaulRule[]? rules = json.RootElement.ValueKind == JsonValueKind.Array
                ? json.RootElement.Deserialize<AutoHaulRule[]>(options)
                : [json.RootElement.Deserialize<AutoHaulRule>(options)
                    ?? throw new InvalidDataException("Expected a rule.")];

            if (rules is null || rules.Length is < 1 or > 8 || rules.Any(rule =>
                rule is null || string.IsNullOrWhiteSpace(rule.SaveFolder) ||
                !Path.IsPathFullyQualified(rule.SaveFolder) ||
                !Path.GetFileName(Path.TrimEndingDirectorySeparator(rule.SaveFolder)).StartsWith("Bridge-QA-",StringComparison.Ordinal) || rule.Worker==0 || string.IsNullOrWhiteSpace(rule.Site) || (rule.SupplyItem is not null && string.IsNullOrWhiteSpace(rule.SupplyItem))))
                throw new InvalidDataException("Expected up to eight rules with full save paths, workers and machines.");

            if (rules.Any(rule => !string.Equals(rule.SaveFolder, rules[0].SaveFolder, StringComparison.OrdinalIgnoreCase)) ||
                rules.Select(rule => rule.Worker).Distinct().Count() != rules.Length ||
                rules.Select(rule => rule.Site).Distinct(StringComparer.Ordinal).Count() != rules.Length)
                throw new InvalidDataException("Rules must use one save and distinct workers and machines.");

            var ordered = rules.OrderBy(rule => rule.Worker).ToArray();
            context.AddSystem("scoped-auto-haul", _ => new ScopedAutoHaul(ordered, context.Log), SystemAnchor.End);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
        {
            context.Log($"Automatic haul ignored: {ex.Message}");
        }
    }
}

internal sealed class ScopedAutoHaul(AutoHaulRule[] rules, Action<string> log) : ITickSystem, IWorldReady
{
    private const int Interval = 300;
    private bool enabled;
    private readonly (string? Site, string? Fetch)[] observed = new (string?, string?)[rules.Length];

    public void Ready(World world, bool fromSave)
    {
        enabled = fromSave && world.Settings.Server is null && world.Players.Seats.Count==1 &&
            string.Equals(world.Start.SaveFolder,rules[0].SaveFolder,StringComparison.OrdinalIgnoreCase);
        if (enabled)
            log($"Automatic haul armed: {rules.Length} workers.");
    }

    public void SlowWorld(World world)
    {
        if (!enabled)
            return;

        Observe(world);
        if (world.Tick % Interval != 0)
            return;

        int start = (int)(world.Tick / Interval % rules.Length);
        for (int offset = 0; offset < rules.Length; offset++)
        {
            var rule = rules[(start + offset) % rules.Length];
            if (TryQueue(world, rule))
                break;
        }
    }

    private void Observe(World world)
    {
        for (int i = 0; i < rules.Length; i++)
        {
            var rule = rules[i];
            if (!world.Characters.TryResolveNext(world.LastingIds.Find(new LastingId(rule.Worker)), out int slot) ||
                world.Characters.Cold(slot) is not { IsPlayer: true } character)
            {
                observed[i] = default;
                continue;
            }

            var previous = observed[i];
            var current = (Site: character.HaulSite, Fetch: character.HaulFetch);
            if (previous == current)
                continue;

            observed[i] = current;
            if (current.Site is { } site)
            {
                string kind = current.Fetch is { } item ? $"fetch {item}" : "unload";
                log($"Native haul leg: worker {rule.Worker}; target {site}; {kind}; tick {world.Tick}.");
            }
            else if (previous.Site is { } ended)
            {
                log($"Native haul leg cleared: worker {rule.Worker}; last target {ended}; tick {world.Tick}.");
            }
        }
    }

    private readonly System.Collections.Generic.Dictionary<ulong,string> gates=new();
    private bool Refuse(AutoHaulRule rule,string reason)
    {
        if(!gates.TryGetValue(rule.Worker,out var prior) || prior!=reason){gates[rule.Worker]=reason;log($"QA_FARM_GATE worker={rule.Worker} {reason}");}
        return false;
    }

    private bool TryQueue(World world, AutoHaulRule rule)
    {
        var worker=world.LastingIds.Find(new LastingId(rule.Worker));
        if(worker.IsNone || !world.Characters.IsAlive(worker) ||
           !world.Characters.TryResolveNext(worker,out int slot) ||
           world.Characters.Cold(slot) is not {IsPlayer:true} character)
            return Refuse(rule,"stable worker is not available");
        if(character.CombatRunning || character.InCombat || character.Fleeing ||
           character.Jobs.Count!=0 && (character.Orders & CharacterOrders.Jobs)!=0 ||
           character.OrderQueue.Count!=0 || character.Running is not null && !character.AmIdle)
            return Refuse(rule,$"worker busy combat={character.CombatRunning} inCombat={character.InCombat} jobs={character.Jobs.Count} jobsOn={(character.Orders & CharacterOrders.Jobs)!=0} queued={character.OrderQueue.Count} running={character.Running is not null} idle={character.AmIdle}");
        if(world.Machines.Find(rule.Site) is not {Data.Operable:true} machine ||
           !machine.Data.IsAutomatic && machine.Farm is null)
           return Refuse(rule,"target is not a supported loaded machine");
        bool empty=machine.Farm is not null && rule.SupplyItem is {} cropInput
            ? machine.Inputs.Any(x=>x.Takes(cropInput) && x.Count==0 && x.Level<=0.001f && x.Recipe.Capacity>x.StrayCount)
            : machine.HasEmptyInputs;
        if(!empty)return Refuse(rule,"no empty input for this rule");
        string? source=null;
        if(rule.SupplyItem is {} item)
        {
            source=FindSupply(world,machine,character.Faction,item);
            if(source is null)return Refuse(rule,"no completed owned source with a real eligible stock");
        }
        var row=machine.Data.IsAutomatic?TaskType.OperateAutomaticMachinery:TaskType.OperateMachinery;
        var result=world.GiveOrder(worker,row,site:rule.Site,queued:true);
        log($"Automatic haul order: worker {worker}; machine {rule.Site}; accepted={result.CanRun || result.Posted}; posted={result.Posted}; verdict={result.Verdict}; eligible source {source??"not checked"}; tick {world.Tick}.");
        return result.CanRun || result.Posted;
    }

    private static string? FindSupply(World world, Machine destination, int owner, string item)
    {
        if (world.Buildings.Find(destination.Site) is not { Complete: true } target || target.Owner != owner ||
            !destination.Inputs.Any(input => input.Takes(item) && input.Count == 0 &&
               (destination.Farm is not null ? input.Recipe.Capacity > input.StrayCount : input.FillRoom > 0)))
            return null;

        string? best = null;
        float bestDistance = ConstructionSystem.SourceRangeSquared;
        foreach (var source in world.Machines.All)
        {
            if (source.Site == destination.Site || source.Data.Id == destination.Data.Id ||
                source.Output is not { Count: > 1 } output || output.Recipe.Item != item ||
                world.Buildings.Find(source.Site) is not { Complete: true } building || building.Owner != owner)
                continue;

            float distance = Vector3.DistanceSquared(building.Position, target.Position);
            if (!float.IsFinite(distance) || distance > bestDistance ||
                (distance == bestDistance && best is not null && string.CompareOrdinal(source.Site, best) >= 0))
                continue;

            best = source.Site;
            bestDistance = distance;
        }
        return best;
    }
}
