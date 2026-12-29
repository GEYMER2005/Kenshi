#if MEITOU_DRY_QA && MEITOU_DRY_QA_SOURCE_TESTS
using Meitou.Data.Gameplay.Ai;
namespace Meitou.Simulation.Ai;
public sealed partial class AiSystem
{
    // Tests inject only an already selected goal, exactly at the Think/Act boundary.
    // The production helper has no call to this source-test seam.
    internal void DryQaTestUseChosenGoal(World world,int slot,AiMind mind,AiGoal selected,Blackboard board)
    {
        if((selected.Task.Type!=Production.ProductionSystem.DryCarryGoal&&
            (!DryQaCarryHost.WarehouseRouteCompiled||selected.Task.Type!=DryQaCarryHost.WarehouseProductGoal))||world.Characters.Phase!=TablePhase.Commit)
            throw new InvalidOperationException("QA source-test cannot drive any other actor boundary.");
        Act(world,slot,mind,selected,board);
    }
}
#endif
