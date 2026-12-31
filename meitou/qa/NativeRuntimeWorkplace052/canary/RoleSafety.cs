using Meitou.Data;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Fcs;
using Meitou.Simulation;

// Standalone stock SDK sample, source-only. No task, stock or World operations.
internal static class RoleSafety
{
    public static bool RecordSafe(AiTask task, TaskType type, string record)=>
        (int)type>=SimulationExtensions.FirstModCode && !string.IsNullOrWhiteSpace(record) &&
        task.Id==record && task.Type==type && task.Priority==TaskPriority.NonUrgent &&
        task.Target==TaskTargetType.Specific && task.Ending==TaskEndEvent.Nothing;

    public static bool Owned(GameDatabase db, SimulationExtensions extensions, TaskType type,string record,string owner)=>
        !string.IsNullOrWhiteSpace(owner) && db.Find(record) is {Type:FcsRecordType.AiTask} r &&
        RecordSafe(AiTask.From(r),type,record) && extensions.GoalTypes.TryGetValue(type,out var claim) &&
        claim.Owner==owner && extensions.TaskOwners.GetValueOrDefault(type)==owner;

    // Explicit package role only. Any same code in native effective own/race/faction list or
    // duplicate in package (even currently off-hours) is rejected: Desire gets only type/target,
    // not exact FCS row. No hour-transition race during an immutable offer's lifetime.
    public static bool Admitted(IEnumerable<AiGoal> activePackageRole,IEnumerable<AiGoal> effectiveOwnGoals,TaskType type,string record,int hour)
    {
        if(hour is <0 or >23 || effectiveOwnGoals.Any(g=>g.Task.Type==type))return false;
        var rows=activePackageRole.Where(g=>g.Task.Type==type).Take(2).ToArray();
        return rows is [var one] && RecordSafe(one.Task,type,record) && float.IsFinite(one.Weight) && one.Weight>0 && one.InWindow(hour);
    }
    public static bool Selected(AiGoal? selected,TaskType type,string record,TaskTargetType targeting,int hour)=>
        selected is {} g && targeting==TaskTargetType.Specific && RecordSafe(g.Task,type,record) &&
        hour is >=0 and <=23 && g.InWindow(hour) && float.IsFinite(g.Weight) && g.Weight>0;
}
