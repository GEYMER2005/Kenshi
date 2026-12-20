using System;
using Meitou.Simulation.Items;
namespace BridgeMarket.Wandering;

// Measure one actual cargo grid's nominal size using native packing on a scratch copy.
// Does not inspect or empty the owner's inventory; never adds anything to the world.
internal static class OpeningPurseCapacity
{
    internal static int FoodUnits(Inventory cargo,ItemInstance food,int limit=4096)
    {
        if(limit<=0 || limit>4096 || cargo.Width is <=0 or >128 || cargo.Height is <=0 or >128 ||
           food.Width<=0 || food.Height<=0 || food.Contents is not null)return 0;
        var shape=new Inventory(cargo.Width,cargo.Height)
        {
            StackBonusMinimum=cargo.StackBonusMinimum, StackBonusMult=cargo.StackBonusMult, Limited=cargo.Limited
        };
        int low=0,high=limit;
        while(low<high)
        {
            int m=low+(high-low+1)/2;
            if(shape.Copy().Add(food.WithQuantity(m)))low=m;
            else high=m-1;
        }
        return low;
    }
}
