using System;
using System.Collections.Generic;
using System.Linq;

namespace BridgeMarket.QA;

// Pure structural model. A trusted host would have to attest every native sample,
// maintain the native save fence and perform effects; this type does none of them.
internal sealed class MultiTripFence
{
    internal enum Outcome { Applied, Refused, WaitNoFunds, Frozen }
    internal sealed record Order(Guid Id,Guid Consent,string SaveLineage,string Site,string Owner,string Variant,
        ulong Seller,ulong Buyer,ulong Porter,int Units,long UnitPrice,int MaxTripUnits,int MaxTrips);
    internal sealed record Context(Order Parent,long Tick,object World,object Site,object Porter,object BuyerBag,object SellerPurse,object BuyerPurse);
    internal sealed record Mark(Guid OrderId,int Sequence);
    internal sealed record Amount(long Escrow,long Carrier,long BuyerGoods,long ReturnedGoods,long BuyerCats,long SellerCats);
    internal sealed record Evidence(Context Context,Amount Amount,bool ExactLot,bool AllLocationsKnown,bool Disjoint,bool PersistedCustody,Mark? CarrierMark);
    internal sealed record Cargo(Evidence Before,Evidence After);
    internal sealed record Money(Context Before,Context After,long BuyerBefore,long BuyerAfter,long SellerBefore,long SellerAfter,bool PairedNative);
    internal sealed record Trip(Mark Id,int Units);
    internal sealed record Receipt(Trip Trip,long Tick,long BuyerBefore,long BuyerAfter,long SellerBefore,long SellerAfter);
    internal sealed record Image(Order Parent,long Revision,long LastTick,int Reserved,int Paid,int Returned,Trip? Active,Receipt[] Receipts,bool WasFrozen);
    readonly Order parent; readonly Context mounted;
    long rev,last;
    int reserved,paid,returned;
    Trip? trip;
    readonly List<Receipt> receipts=[];
    bool frozen;
    MultiTripFence(Order order,Context anchor)=>(parent,mounted)=(order,anchor);
    internal bool IsFrozen=>frozen;
    internal Image State=>new(parent,rev,last,reserved,paid,returned,trip,receipts.ToArray(),frozen);

    static bool Text(string? x)=>!string.IsNullOrWhiteSpace(x);
    static bool Parent(Order o)=>o.Id!=Guid.Empty&&o.Consent!=Guid.Empty&&Text(o.SaveLineage)&&Text(o.Site)&&Text(o.Owner)&&Text(o.Variant)&&
        o.Seller>0&&o.Buyer>0&&o.Porter>0&&o.Seller!=o.Buyer&&o.Buyer!=o.Porter&&o.Porter!=o.Seller&&
        o.Units>0&&o.UnitPrice>0&&o.UnitPrice<=long.MaxValue/o.Units&&o.MaxTripUnits>0&&o.MaxTrips is >0 and <=4096;
    static bool Roots(Evidence e,Order o)
    {
        if(e.Context.Parent!=o||e.Context.Tick<0||!e.ExactLot||!e.AllLocationsKnown||!e.Disjoint||!e.PersistedCustody)return false;
        object[] refs=[e.Context.World,e.Context.Site,e.Context.Porter,e.Context.BuyerBag,e.Context.SellerPurse,e.Context.BuyerPurse];
        var a=e.Amount;
        return refs.All(x=>x is not null)&&refs.Distinct(ReferenceEqualityComparer.Instance).Count()==refs.Length&&
            a.Escrow>=0&&a.Carrier>=0&&a.BuyerGoods>=0&&a.ReturnedGoods>=0&&a.BuyerCats>=0&&a.SellerCats>=0;
    }
    static bool Same(Context a,Context b)=>a.Parent==b.Parent&&a.Tick==b.Tick&&ReferenceEquals(a.World,b.World)&&
        ReferenceEquals(a.Site,b.Site)&&ReferenceEquals(a.Porter,b.Porter)&&ReferenceEquals(a.BuyerBag,b.BuyerBag)&&
        ReferenceEquals(a.SellerPurse,b.SellerPurse)&&ReferenceEquals(a.BuyerPurse,b.BuyerPurse);
    bool At(Evidence e)=>Roots(e,parent)&&Same(mounted with {Tick=e.Context.Tick},e.Context)&&e.Context.Tick>=last&&e.Amount.Escrow==reserved&&e.Amount.Carrier==(trip?.Units??0)&&e.CarrierMark==trip?.Id;
    bool Eligible(Cargo c)=>At(c.Before)&&Roots(c.After,parent)&&Same(c.Before.Context,c.After.Context)&&rev<long.MaxValue;
    Outcome Freeze(){frozen=true;return Outcome.Frozen;}
    void Advance(long tick){rev++;last=tick;}
    internal static MultiTripFence? Open(Order order,Evidence independentlyObservedReserved)
    {
        if(!Parent(order)||!Roots(independentlyObservedReserved,order)||independentlyObservedReserved.Amount.Escrow!=order.Units||
           independentlyObservedReserved.Amount.Carrier!=0||independentlyObservedReserved.CarrierMark is not null)return null;
        return new(order,independentlyObservedReserved.Context){reserved=order.Units,last=independentlyObservedReserved.Context.Tick};
    }
    static bool Cash(long q,long price,long b0,long b1,long s0,long s1)
    {
        if(q<=0||price<=0||price>long.MaxValue/q)return false;
        long cost=q*price;
        return b0>=cost&&s0>=0&&s0<=long.MaxValue-cost&&b1==b0-cost&&s1==s0+cost;
    }
    // This boolean is NOT a native-save implementation: restore is a structural
    // consumer of an independent canonical fence assertion and live custody.
    internal static MultiTripFence? Restore(Order expected,Image saved,Evidence now,bool exactNativeFence)
    {
        if(!exactNativeFence||saved.WasFrozen||!Parent(expected)||saved.Parent!=expected||saved.Revision<0||saved.LastTick<0||
           saved.Reserved<0||saved.Paid<0||saved.Returned<0||saved.Receipts is null||saved.Receipts.Length>expected.MaxTrips||
           ((long)saved.Reserved+saved.Paid+saved.Returned+(saved.Active?.Units??0))!=expected.Units)return null;
        if(!Roots(now,expected)||now.Context.Tick<saved.LastTick||now.Amount.Escrow!=saved.Reserved||
           now.Amount.Carrier!=(saved.Active?.Units??0)||now.CarrierMark!=saved.Active?.Id)return null;
        int n=0;long sum=0,tick=-1;
        foreach(var receipt in saved.Receipts)
        {
            if(receipt is null||receipt.Trip is null||receipt.Trip.Id!=new Mark(expected.Id,++n)||receipt.Trip.Units<=0||
               receipt.Trip.Units>expected.MaxTripUnits||receipt.Tick<0||receipt.Tick<tick||receipt.Tick>saved.LastTick||
               !Cash(receipt.Trip.Units,expected.UnitPrice,receipt.BuyerBefore,receipt.BuyerAfter,receipt.SellerBefore,receipt.SellerAfter))return null;
            sum+=receipt.Trip.Units;tick=receipt.Tick;
        }
        if(sum!=saved.Paid||saved.Active is {} active&&(n==expected.MaxTrips||active.Id!=new Mark(expected.Id,n+1)||
           active.Units<=0||active.Units>expected.MaxTripUnits)||saved.Returned>0&&(saved.Active is not null||saved.Reserved!=0)||
           (saved.Returned==0?saved.Revision!=2L*n+(saved.Active is null?0:1):
             saved.Revision!=2L*n+1&&(n==expected.MaxTrips||saved.Revision!=2L*n+2)))return null;
        var next=new MultiTripFence(expected,now.Context){rev=saved.Revision,last=saved.LastTick,reserved=saved.Reserved,paid=saved.Paid,returned=saved.Returned,trip=saved.Active};
        next.receipts.AddRange(saved.Receipts);return next;
    }
    internal Outcome Load(Mark next,int units,int verifiedFit,long expectedRevision,Cargo observed,bool effectsMayHaveOccurred)
    {
        if(frozen)return Outcome.Frozen;
        bool valid=expectedRevision==rev&&trip is null&&receipts.Count<parent.MaxTrips&&next==new Mark(parent.Id,receipts.Count+1)&&
            units>0&&units<=parent.MaxTripUnits&&units<=reserved&&units<=verifiedFit&&Eligible(observed)&&
            observed.After.CarrierMark==next&&observed.After.Amount==
                (observed.Before.Amount with { Escrow=reserved-units,Carrier=units });
        if(!valid)return effectsMayHaveOccurred?Freeze():Outcome.Refused;
        if(!effectsMayHaveOccurred)return Outcome.Refused;
        reserved-=units;trip=new(next,units);Advance(observed.After.Context.Tick);return Outcome.Applied;
    }
    internal Outcome Handoff(Mark id,long expectedRevision,Cargo observed,Money? money,bool effectsMayHaveOccurred)
    {
        if(frozen)return Outcome.Frozen;
        if(expectedRevision!=rev||trip is not {} active||active.Id!=id||!Eligible(observed))
            return effectsMayHaveOccurred?Freeze():Outcome.Refused;
        var a=observed.Before.Amount;var b=observed.After.Amount;
        long cost=active.Units*parent.UnitPrice;
        if(!effectsMayHaveOccurred)return money is null&&a==b&&observed.After.CarrierMark==id&&a.BuyerCats<cost?Outcome.WaitNoFunds:Outcome.Refused;
        if(money is not {PairedNative:true} m||!Same(m.Before,observed.Before.Context)||!Same(m.After,observed.After.Context)||
           a.BuyerCats!=m.BuyerBefore||a.SellerCats!=m.SellerBefore||b.BuyerCats!=m.BuyerAfter||b.SellerCats!=m.SellerAfter||
           !Cash(active.Units,parent.UnitPrice,m.BuyerBefore,m.BuyerAfter,m.SellerBefore,m.SellerAfter)||
           a.BuyerGoods>long.MaxValue-active.Units||observed.After.CarrierMark is not null||
           b!=(a with { Carrier=0,BuyerGoods=a.BuyerGoods+active.Units,BuyerCats=m.BuyerAfter,SellerCats=m.SellerAfter }))return Freeze();
        paid+=active.Units;receipts.Add(new(active,observed.After.Context.Tick,m.BuyerBefore,m.BuyerAfter,m.SellerBefore,m.SellerAfter));
        trip=null;Advance(observed.After.Context.Tick);return Outcome.Applied;
    }
    // One terminal return of the entire unpaid exact remaining stock, including
    // any tagged current trip, with zero wallet change and no paid-unit refund.
    internal Outcome ReturnUnpaid(long expectedRevision,Cargo observed,bool effectsMayHaveOccurred)
    {
        if(frozen)return Outcome.Frozen;
        var a=observed.Before.Amount;
        int left=reserved+(trip?.Units??0);
        bool valid=expectedRevision==rev&&left>0&&Eligible(observed)&&a.ReturnedGoods<=long.MaxValue-left&&
            observed.After.CarrierMark is null&&observed.After.Amount==(a with { Escrow=0,Carrier=0,ReturnedGoods=a.ReturnedGoods+left });
        if(!valid)return effectsMayHaveOccurred?Freeze():Outcome.Refused;
        if(!effectsMayHaveOccurred)return Outcome.Refused;
        // Pending trip was already durably recorded even when later returned.
        // Terminal ledger counts retain that transition via the image's revision.
        returned+=left;reserved=0;trip=null;Advance(observed.After.Context.Tick);return Outcome.Applied;
    }
}
