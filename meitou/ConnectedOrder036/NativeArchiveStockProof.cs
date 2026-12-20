using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only comparison before a mounted native storage may be restored from its
/// own saved native rows. Callers must never substitute a quote or a receipt for
/// evidence from the exact native file. This policy does not hydrate any grid.
internal static class NativeArchiveStockProof
{
    internal sealed record Warehouse(string Lineage,string ExactSite,string NativeRecord,string Owner,int Town);
    // ExactVariant is a canonical, complete native item-state fingerprint. It
    // must not be constructed by concatenating record IDs or translated names.
    internal sealed record Lot(string Record,string ExactVariant,string Section,int Units);
    internal sealed record Prior(Warehouse Binding,int NativeInventoryRecords,bool NativeOwnerConfirmed,IReadOnlyList<Lot> SavedRows);
    internal sealed record Live(Warehouse Binding,bool Active,bool Complete,bool ExactMachine,bool NativeShop,
       bool IsProducer,IReadOnlyList<Lot> Existing);
    internal enum Result { Unattested, NotReady, NonEmpty, EmptySaved, DryRunMismatch, ExactArchive }
    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&x.Trim()==x&&!x.Any(char.IsControl);
    static bool Valid(Warehouse w)=>Key(w.Lineage)&&Key(w.ExactSite)&&Key(w.NativeRecord)&&Key(w.Owner)&&w.Town>=0;
    static Dictionary<(string Record,string Variant,string Section),long>? Bill(IReadOnlyList<Lot>? rows)
    {
       if(rows is null||rows.Count>4096)return null;
       var result=new Dictionary<(string,string,string),long>();
       foreach(var r in rows){
          if(r is null||!Key(r.Record)||!Key(r.ExactVariant,4096)||r.Section!="backpack_content"||r.Units is <=0 or >1_000_000)
             return null;
          var key=(r.Record,r.ExactVariant,r.Section);
          result[key]=result.GetValueOrDefault(key)+r.Units;
       }
       return result;
    }
    internal static Result Preview(Warehouse independentlyAuthorized,Prior fromDisk,Live current,IReadOnlyList<Lot> detachedNativeReaderResult)
    {
       if(!Valid(independentlyAuthorized)||fromDisk.Binding!=independentlyAuthorized||current.Binding!=independentlyAuthorized||
          !fromDisk.NativeOwnerConfirmed||fromDisk.NativeInventoryRecords!=1||Bill(fromDisk.SavedRows) is not {} saved)
             return Result.Unattested;
       if(!current.Active||!current.Complete||!current.ExactMachine||current.NativeShop||current.IsProducer||
          Bill(current.Existing) is not {} present) return Result.NotReady;
       if(present.Count!=0)return Result.NonEmpty;
       if(saved.Count==0)return Result.EmptySaved;
       var dry=Bill(detachedNativeReaderResult);
       if(dry is null||dry.Count!=saved.Count||saved.Any(pair=>!dry.TryGetValue(pair.Key,out long have)||have!=pair.Value))
          return Result.DryRunMismatch;
       return Result.ExactArchive;
    }
}
