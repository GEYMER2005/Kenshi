using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation.Items;
namespace LivingEconomyBridge.ConnectedOrder;

/// Exact tagged transfer for a caller that already established permissions and exclusive
/// serial access. No NPC orders, money updates, reserve creation, or save hydration.
internal static class ExactCargoTransfer
{
    internal enum Result { Moved, NotEligible, InsufficientTagged, CannotFit, Diverged }
    static IEnumerable<(Inventory Grid,ItemInstance Native)> Lots(Inventory inv,string origin,string tag)
       => InventoryGridTransaction.Grids(inv).SelectMany(g=>g.Items.Where(x=>string.Equals(x.TagOf(origin),tag,StringComparison.Ordinal)).Select(x=>(g,x)));
    static long Count(Inventory inv,string origin,string tag)=>Lots(inv,origin,tag).Sum(x=>(long)x.Native.Quantity);
    static bool SameManifest(Inventory inv,ItemInstance pattern,string origin,string tag)
       => Lots(inv,origin,tag).All(x=>PlainGoodsIdentity.CanCompare(pattern,x.Native));
    static bool Apply(Inventory from,Inventory into,ItemInstance pattern,string origin,string tag,int quantity)
    {
        var items=Lots(from,origin,tag).ToArray();
        foreach(var (grid,item) in items)
        {
            if(!PlainGoodsIdentity.CanCompare(item,pattern)||item.Quantity<=0)return false;
            int moving=Math.Min(quantity,item.Quantity);
            var held=item.Copy().WithQuantity(moving);
            if(!into.Add(held))return false;
            if(moving==item.Quantity){grid.Remove(item);}else item.Quantity-=moving;
            quantity-=moving;
            if(quantity==0)return true;
        }
        return false;
    }
    internal static Result Try(Inventory from,Inventory into,string modId,string tag,int quantity,
        Func<bool>? verifyAdditionalReadOnlyState=null)
    {
        if(quantity<=0||quantity>4096||string.IsNullOrWhiteSpace(modId)||string.IsNullOrWhiteSpace(tag))return Result.NotEligible;
        var tx=InventoryGridTransaction.Prepare(from,into);
        if(tx is null)return Result.NotEligible;
        var source=Lots(from,modId,tag).ToArray();
        if(source.Length==0)return Result.InsufficientTagged;
        var pattern=source[0].Native.Copy();
        if(!PlainGoodsIdentity.Eligible(pattern)||!SameManifest(from,pattern,modId,tag)||
           !SameManifest(into,pattern,modId,tag))return Result.NotEligible;
        long sourceCount=Count(from,modId,tag), receiverCount=Count(into,modId,tag);
        if(sourceCount<quantity)return Result.InsufficientTagged;
        bool Verify(Inventory s,Inventory d)=>SameManifest(s,pattern,modId,tag)&&SameManifest(d,pattern,modId,tag)&&
          Count(s,modId,tag)==sourceCount-quantity&&Count(d,modId,tag)==receiverCount+quantity;
        if(!SameManifest(tx.Source,pattern,modId,tag)||!SameManifest(tx.Receiver,pattern,modId,tag)||
           Count(tx.Source,modId,tag)!=sourceCount||Count(tx.Receiver,modId,tag)!=receiverCount)return Result.NotEligible;
        bool Transfer(Inventory s,Inventory d)=>Apply(s,d,pattern,modId,tag,quantity)&&Verify(s,d);
        if(!tx.Probe(Transfer))return Result.CannotFit;
        return tx.Commit((s,d)=>Transfer(s,d)&&(verifyAdditionalReadOnlyState?.Invoke()??true))
           ?Result.Moved:Result.Diverged;
    }
}

/// Serial inventory-list transaction for quantity/membership changes on main and worn
/// grids. Callers must mutate only detached incoming items and original stack quantities.
internal sealed class InventoryGridTransaction(Inventory from,Inventory into,Inventory sourceProbe,Inventory receiverProbe,Inventory[] liveGrids)
{
    internal Inventory Source => sourceProbe;
    internal Inventory Receiver => receiverProbe;
    internal static IEnumerable<Inventory> Grids(Inventory root)
    {
        yield return root;
        if(root.Backpack?.Contents is {} worn)yield return worn;
    }
    sealed class GridSnapshot(Inventory grid)
    {
        readonly (ItemInstance Item,int Units)[] entries=grid.Items.Select(i=>(i,i.Quantity)).ToArray();
        internal void Restore()
        {
            grid.Items.Clear();
            foreach(var (item,units) in entries){item.Quantity=units;grid.Items.Add(item);}
        }
    }

    static bool Independent(Inventory[] grids)
    {
        var seen=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
        var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
        return grids.All(g=>seen.Add(g)&&g.Items.All(items.Add));
    }
    internal static InventoryGridTransaction? Prepare(Inventory from,Inventory into)
    {
        var source=Grids(from).ToArray();var receiver=Grids(into).ToArray();
        Inventory[] live=[..source,..receiver];
        if(!Independent(live))return null;
        var testS=from.Copy();var testD=into.Copy();
        var copySource=Grids(testS).ToArray();var copyReceiver=Grids(testD).ToArray();
        return copySource.Length==source.Length&&copyReceiver.Length==receiver.Length&&
           Independent([..live,..copySource,..copyReceiver])?new(from,into,testS,testD,live):null;
    }
    internal bool Probe(Func<Inventory,Inventory,bool> action)
    {
        try{return action(sourceProbe,receiverProbe);}
        catch(Exception e) when(e is InvalidOperationException or ArgumentException){return false;}
    }
    internal bool Commit(Func<Inventory,Inventory,bool> action)
    {
        if(!Grids(from).Concat(Grids(into)).SequenceEqual(liveGrids,ReferenceEqualityComparer.Instance)||
           !Independent(liveGrids))return false;
        var backups=liveGrids.Select(g=>new GridSnapshot(g)).ToArray();
        bool committed=false;
        try{return committed=action(from,into);}
        catch(Exception e) when(e is InvalidOperationException or ArgumentException){return false;}
        finally{if(!committed)foreach(var backup in backups)backup.Restore();}
    }
}
