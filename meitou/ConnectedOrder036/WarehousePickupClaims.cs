using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single-world serial admission limiter. A soft claim blocks a second offer on
/// the same physical source across shops, but it does not mint/reserve inventory
/// or debit anyone. The caller must checkpoint phase alongside native goods.
internal sealed class WarehousePickupClaims
{
    internal sealed record Bucket(string Lineage,string Owner,string Warehouse,string Record,string Variant);
    internal enum Stage { AwaitingPorter, LoadingOrNeedsWitness, InNativeCustody, Cancelled }
    internal sealed record Claim(Guid Order,Bucket Source,int Units,long Expires,Stage State,long Revision,ulong NativeCarrier=0);
    readonly string lineage;
    readonly Dictionary<Guid,Claim> rows=new();
    internal WarehousePickupClaims(string verifiedWorldLineage)=>lineage=verifiedWorldLineage;
    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&x==x.Trim()&&!x.Any(char.IsControl);
    bool Valid(Bucket b)=>Key(lineage)&&b.Lineage==lineage&&Key(b.Owner)&&Key(b.Warehouse)&&Key(b.Record)&&Key(b.Variant,4096);
    static bool Counts(Claim c)=>c.State is Stage.AwaitingPorter or Stage.LoadingOrNeedsWitness;

    internal Claim? Admit(Bucket source,Guid order,int units,long now,long expires,long physicalAttested,
                          bool exactNativeConsentAndSource, int cap=128)
    {
       if(!exactNativeConsentAndSource||!Valid(source)||order==Guid.Empty||rows.ContainsKey(order)||
          units is <=0 or >4096||now<0||expires<=now||expires-now>4500||physicalAttested<units||
          cap is <=0 or >1024||rows.Count>=cap)return null;
       long other=rows.Values.Where(x=>x.Source==source&&Counts(x)).Sum(x=>(long)x.Units);
       if(other>physicalAttested-units)return null;
       var q=new Claim(order,source,units,expires,Stage.AwaitingPorter,0);
       rows.Add(order,q);return q;
    }
    internal Claim? BeginLoad(Guid order,long revision,long now,ulong carrier,bool actualSourceContact)
    {
       if(!actualSourceContact||now<0||carrier==0||!rows.TryGetValue(order,out var saved)||saved.Revision!=revision||
          saved.State!=Stage.AwaitingPorter||saved.Expires<=now||saved.Revision==long.MaxValue||
          rows.Values.Any(x=>x.Order!=order&&x.NativeCarrier==carrier&&
          x.State is (Stage.LoadingOrNeedsWitness or Stage.InNativeCustody)))return null;
       var pending=saved with {State=Stage.LoadingOrNeedsWitness,Revision=saved.Revision+1,NativeCarrier=carrier};
       rows[order]=pending;return pending;
    }
    internal Claim? CommitLoad(Guid order,long revision,ulong exactCarrier,long storeBefore,long storeAfter,
                               long markedBefore,long markedAfter,bool physicalIdentityAttested)
    {
       if(!physicalIdentityAttested||exactCarrier==0||markedBefore!=0||
          !rows.TryGetValue(order,out var pending)||pending.Revision!=revision||pending.Revision==long.MaxValue||
          pending.State!=Stage.LoadingOrNeedsWitness||pending.NativeCarrier!=exactCarrier||
          storeBefore<pending.Units||storeAfter!=storeBefore-pending.Units||markedAfter!=pending.Units)return null;
       var complete=pending with {State=Stage.InNativeCustody,Revision=pending.Revision+1};
       rows[order]=complete;return complete;
    }
    internal bool ExpireUnmoved(Guid order,long revision,long now,bool sourceAndNoWithdrawalAttested)
    {
       if(!sourceAndNoWithdrawalAttested||now<0||!rows.TryGetValue(order,out var row)||row.Revision!=revision||
          row.Revision==long.MaxValue||row.State!=Stage.AwaitingPorter||row.Expires>now)return false;
       rows[order]=row with {State=Stage.Cancelled,Revision=row.Revision+1};
       return true;
    }
    internal Claim? Inspect(Guid order)=>rows.GetValueOrDefault(order);
}
