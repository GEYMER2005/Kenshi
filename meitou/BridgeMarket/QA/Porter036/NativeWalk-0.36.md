# Native move for the dedicated porter (QA)

Before arming the fixture, claim only its freshly spawned native platoon with `PopulationSystem.HoldPlatoon(..., "living-economy-bridge", true)`. No actor location is changed. Add Movement, Locks and Player imports. Replace the old free-will `ScopedShopPorter.Walk` with the tested method below. Caller already resolves the exact live porter.

```csharp
private static void Walk(World world, int slot, Vector3 target)
    {
        if(world.SystemOf<MovementSystem>() is not {} movement ||
           world.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Fleeing:false,InSomething:HeldState.None} porter ||
           porter.Medical is {Incapacitated:true} || !porter.Carrying.IsNone || !porter.CarriedBy.IsNone ||
           porter.OrderQueue.Count!=0)return;
        var order=new OrderEntry(TaskType.MoveCusOrdered,movement){Point=target,TaskPoint=target};
        if(PlayerOrders.CanRun(world,slot,order).CanRun)PlayerOrders.Give(world,slot,order,queued:true,show:false);
    }
```
