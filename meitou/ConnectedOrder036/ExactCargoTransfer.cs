using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Simulation.Items;
namespace LivingEconomyBridge.ConnectedOrder;

/// Exact tagged transfer for a caller that already established permissions and exclusive
/// serial access. No NPC orders, money updates, reserve creation, or save hydration.
internal static class ExactCargoTransfer
{
    internal enum Result { Moved, NotEligible, InsufficientTagged, CannotFit, Diverged, Prepared }
    static IEnumerable<Inventory> Grids(Inventory root)
    {
        yield return root;
        if(root.Backpack?.Contents is {} worn&&!ReferenceEquals(worn,root))yield return worn;
    }
    static IEnumerable<(Inventory Grid,ItemInstance Native)> Lots(Inventory inv,string origin,string tag)
       => Grids(inv).SelectMany(g=>g.Items.Where(x=>string.Equals(x.TagOf(origin),tag,StringComparison.Ordinal)).Select(x=>(g,x)));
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
            var held=item.WithQuantity(moving);
            if(!into.Add(held))return false;
            if(moving==item.Quantity){grid.Remove(item);}else item.Quantity-=moving;
            quantity-=moving;
            if(quantity==0)return true;
        }
        return false;
    }
    static void Undo(Inventory live,Inventory copy)
    {
        live.Items.Clear();live.Items.AddRange(copy.Items);
    }
    internal static Result Preview(Inventory from,Inventory into,string modId,string tag,int quantity)
        => Check(from,into,modId,tag,quantity,false);
    internal static Result Try(Inventory from,Inventory into,string modId,string tag,int quantity)
        => Check(from,into,modId,tag,quantity,true);
    static Result Check(Inventory from,Inventory into,string modId,string tag,int quantity,bool commit)
    {
        if(quantity<=0||quantity>4096||string.IsNullOrWhiteSpace(modId)||string.IsNullOrWhiteSpace(tag)||
           Grids(from).Any(s=>Grids(into).Any(d=>ReferenceEquals(s,d))))return Result.NotEligible;
        var source=Lots(from,modId,tag).ToArray();
        if(source.Length==0)return Result.InsufficientTagged;
        var pattern=source[0].Native.Copy();
        if(!PlainGoodsIdentity.Eligible(pattern)||!SameManifest(from,pattern,modId,tag)||
           !SameManifest(into,pattern,modId,tag))return Result.NotEligible;
        long sourceCount=Count(from,modId,tag), receiverCount=Count(into,modId,tag);
        if(sourceCount<quantity)return Result.InsufficientTagged;
        bool Verify(Inventory s,Inventory d)=>SameManifest(s,pattern,modId,tag)&&SameManifest(d,pattern,modId,tag)&&
          Count(s,modId,tag)==sourceCount-quantity&&Count(d,modId,tag)==receiverCount+quantity;
        var testS=from.Copy();var testD=into.Copy();
        if(!Apply(testS,testD,pattern,modId,tag,quantity)||!Verify(testS,testD))return Result.CannotFit;
        if(!commit)return Result.Prepared;
        var backupS=from.Copy();var backupD=into.Copy();
        try
        {
            if(Apply(from,into,pattern,modId,tag,quantity)&&Verify(from,into))return Result.Moved;
        }
        catch(Exception e) when(e is InvalidOperationException or ArgumentException)
        {
            // Expected inventory rejection in the serial action: restore before returning refusal.
        }
        Undo(from,backupS);Undo(into,backupD);
        return Result.Diverged;
    }
}
