using System;
using Meitou.Simulation.Items;
namespace LivingEconomyBridge.ConnectedOrder;

/// Conservative matching for observations of interchangeable, ordinary lots.
/// Scope, native price and stock rights remain separate. Never use to merge,
/// remove or move engine inventory rows. The native stack predicate is broader.
internal static class PlainGoodsIdentity
{
    internal static bool Eligible(ItemInstance x)
        => !string.IsNullOrWhiteSpace(x.Record)&&x.Quantity>0&&!x.Unique&&!x.Death&&
           !x.IsLocked&&x.Lock is null&&x.Contents is null&&x.Width>0&&x.Height>0&&
           float.IsFinite(x.Quality)&&float.IsFinite(x.Charges)&&float.IsFinite(x.MaxCharges)&&
           // Native ItemInstance.Copy in Meitou 0.36.0 discards these
           // fields. Restrict fulfilment to exact neutral limb state, then
           // attest every detached candidate copy against the original.
           BitConverter.SingleToInt32Bits(x.LimbDamage)==0&&BitConverter.SingleToInt32Bits(x.LimbWear)==0&&
           BitConverter.SingleToInt32Bits(x.LimbStun)==0;

    internal static ItemInstance? CopyExact(ItemInstance original)
    {
       if(!Eligible(original))return null;
       var clone=original.Copy();
       return CanCompare(original,clone)&&clone.Quantity==original.Quantity?clone:null;
    }
    internal static bool CanCompare(ItemInstance a,ItemInstance b)
        => Eligible(a)&&Eligible(b)&&a.Record==b.Record&&a.Type==b.Type&&
           a.MaterialId==b.MaterialId&&a.CompanyId==b.CompanyId&&a.ColourId==b.ColourId&&
           a.Tags==b.Tags&&a.Mark==b.Mark&&a.Level==b.Level&&a.Quality==b.Quality&&
           a.Crafter==b.Crafter&&a.CrafterClan==b.CrafterClan&&a.CrafterPlayers==b.CrafterPlayers&&a.Uniform==b.Uniform&&
           a.ItemFunction==b.ItemFunction&&a.Charges==b.Charges&&a.MaxCharges==b.MaxCharges&&
           a.LimbDamage==b.LimbDamage&&a.LimbWear==b.LimbWear&&a.LimbStun==b.LimbStun&&
           a.Rotated==b.Rotated&&a.Width==b.Width&&a.Height==b.Height&&a.StackLimit==b.StackLimit;
}
