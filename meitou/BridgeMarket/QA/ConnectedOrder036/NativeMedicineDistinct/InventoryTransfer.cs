using System;
using System.Linq;
using Meitou.Simulation.Items;

namespace LivingEconomyBridge.Meitou;

internal static class InventoryTransfer
{
    enum Placement { None, Native, MainGrid }
    static long CountRecord(Inventory grid,string record) =>
        LocalCount(grid,record)+(grid.Backpack?.Contents is {} worn && !ReferenceEquals(worn,grid)
          ? LocalCount(worn,record) : 0L);
    static long LocalCount(Inventory grid,string record) =>
        grid.Items.Where(i=>i.Record==record).Sum(i=>(long)i.Quantity);

    static ItemInstance CopyUnits(ItemInstance lot,int units)
    {
        var copy=lot.Copy();
        copy.Quantity=units;
        copy.Section="main";
        return copy;
    }

    static Placement Plan(Inventory destination,ItemInstance lot,int units)
    {
        long before=CountRecord(destination,lot.Record);
        var trial=destination.Copy();
        bool accepted=trial.Add(CopyUnits(lot,units));
        long delta=CountRecord(trial,lot.Record)-before;
        if(accepted && delta==units)return Placement.Native;
        if(!accepted || delta>=units)return Placement.None;

        // Meitou combines charges by deleting the incoming partially used kit.
        // For a counted move, put that one kit into an actual free main-grid cell.
        // Restrict explicit placement to this proven charged-item behavior.
        if(delta!=0 || units!=1 || lot.Charges<=0 || lot.MaxCharges<=1 ||
           lot.Contents is not null || !float.IsFinite(lot.Charges) || !float.IsFinite(lot.MaxCharges))
            return Placement.None;
        var grid=destination.Copy();
        return PlaceKit(grid,CopyUnits(lot,1)) &&
            CountRecord(grid,lot.Record)==before+1 ? Placement.MainGrid : Placement.None;
    }

    static bool PlaceKit(Inventory grid,ItemInstance kit)
    {
        if(kit.Width<=0 || kit.Height<=0 || grid.LimitOf(kit)<1 ||
           !grid.FindCell("main",kit.Width,kit.Height,out int x,out int y) ||
           !grid.IsFree("main",x,y,kit.Width,kit.Height))return false;
        kit.X=x;kit.Y=y;
        grid.Items.Add(kit);
        if(!grid.IsFree("main",x,y,kit.Width,kit.Height))return true;
        grid.Items.Remove(kit);
        return false;
    }

    internal static int TryMoveUpTo(Inventory source, ItemInstance lot, Inventory destination, int units)
    {
        if (units <= 0 || !source.Items.Any(item => ReferenceEquals(item, lot)) ||
            ReferenceEquals(source, destination)) return 0;
        int low=0, high=Math.Min(units,lot.Quantity);
        while(low<high)
        {
            int middle=low+(int)(((long)high-low+1)/2);
            if(Plan(destination,lot,middle)!=Placement.None)low=middle;
            else high=middle-1;
        }
        return low>0 && TryMove(source,lot,destination,low) ? low : 0;
    }

    // The transactional basket uses this same measured placement on its dry-run grid.
    internal static bool TryInsertExact(Inventory destination,ItemInstance lot,int units)
    {
        if(units<=0 || units>lot.Quantity)return false;
        var mode=Plan(destination,lot,units);
        if(mode==Placement.None)return false;
        long before=CountRecord(destination,lot.Record);
        var moved=CopyUnits(lot,units);
        bool applied=mode==Placement.Native ? destination.Add(moved) : PlaceKit(destination,moved);
        if(!applied || CountRecord(destination,lot.Record)-before!=units)
            throw new InvalidOperationException("The destination diverged from its measured transfer plan.");
        return true;
    }

    // One serial simulation phase: destination and source must not mutate between steps.
    internal static bool TryMove(Inventory source, ItemInstance lot, Inventory destination, int units)
    {
        if(ReferenceEquals(source,destination) || units<=0 || units>lot.Quantity ||
           !source.Items.Any(item=>ReferenceEquals(item,lot)))return false;
        if(!TryInsertExact(destination,lot,units))return false;
        if(units==lot.Quantity)source.Remove(lot);
        else lot.Quantity-=units;
        return true;
    }
}
