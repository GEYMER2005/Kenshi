using System;
using System.Collections.Generic;
using System.Linq;

namespace LebProducerDiscovery052;

// Serial simulation-side bookkeeping ONLY. Native observations and chooser receipts
// must come from the eventual trusted native adapter, never from a UI/script.
// Nothing here reserves, moves or creates native stock, starts a task or hires an NPC.
public sealed class CityPorterLedger
{
    public readonly record struct SlotKey(string Recipient,int Index);
    public readonly record struct Permit(string Town,string Owner,string Role,string Package,string Goal,bool ExplicitlyAdmitted);
    public readonly record struct Actor(string Generation,string Town,string Owner,string Role,string Package,long Tick,
        bool RealResident,bool Adult,bool Free,bool AliveAble,bool ExclusiveMembership,bool Available,
        bool Captive,bool InCombat,bool HasConflictingDuty);
    public sealed record Offer(Guid Ledger,long Nonce,SlotKey Slot,Discovery.Scope Scope,string Sku,
        string Generation,string Role,string Package,string Goal,long Issued,long Expires);
    public readonly record struct NativeStart(Guid Ledger,long Nonce,string Generation,string Goal,long Tick,
        bool NativeChooserAccepted,bool StillHeld);
    public readonly record struct NativeEnd(Guid Ledger,long Nonce,string Generation,string Goal,long Tick,
        bool NativeChooserEnded,bool NoTaskOwned,bool NoUnsettledCustody);
    public enum Phase { Offered, Accepted, ExpiredAwaitingEnd }
    public sealed record View(Offer Offer,Phase Phase,long? Accepted);
    sealed record Row(Offer Offer,Permit Permit,Discovery.Pair Evidence,Phase State,long? Accepted);

    readonly Guid epoch=Guid.NewGuid();
    readonly Dictionary<SlotKey,Row> rows=new();
    long nextNonce,clock=-1;
    public const int LifetimeLimit=600;
    static bool Text(string x)=>!string.IsNullOrWhiteSpace(x);
    static bool Eligible(Actor a,Permit p,long now)=>
        a.Tick==now&&Text(a.Generation)&&p.ExplicitlyAdmitted&&Text(p.Town)&&Text(p.Owner)&&Text(p.Role)&&Text(p.Package)&&Text(p.Goal)&&
        a.Town==p.Town&&a.Owner==p.Owner&&a.Role==p.Role&&a.Package==p.Package&&
        a.RealResident&&a.Adult&&a.Free&&a.AliveAble&&a.ExclusiveMembership&&a.Available&&
        !a.Captive&&!a.InCombat&&!a.HasConflictingDuty;
    static Discovery.Pair? Freeze(Discovery.Pair pair,long now)
    {
        if(pair.Tick!=now||pair.RegistryVersion<0)return null;
        // Re-run the discovery gate; external code cannot construct an arbitrary valid-looking Pair.
        var frozen=pair with{Source=pair.Source with{Slots=pair.Source.Slots.ToArray()},
            Recipient=pair.Recipient with{Slots=pair.Recipient.Slots.ToArray()}};
        var fresh=Discovery.Find(frozen.Scope,[frozen.Source,frozen.Recipient],now,pair.RegistryVersion);
        return fresh is not null&&Discovery.SameCut(frozen,fresh)?fresh:null;
    }
    bool Advance(long now)
    {
        if(now<0||now<clock)return false;
        clock=now;
        foreach(var (key,row) in rows.ToArray())
        {
            if(row.Offer.Expires>now)continue;
            if(row.State==Phase.Offered)rows.Remove(key);
            else if(row.State==Phase.Accepted)rows[key]=row with{State=Phase.ExpiredAwaitingEnd};
            // An accepted but expired job is held until actual native end + no custody;
            // it is never auto-reassigned. The ledger doesn't own the cargo.
        }
        return true;
    }
    public IReadOnlyList<View> Snapshot(long now)
    {
        if(!Advance(now))throw new ArgumentOutOfRangeException(nameof(now));
        return rows.Values.Select(x=>new View(x.Offer,x.State,x.Accepted)).ToArray();
    }
    public Offer? TryOffer(Discovery.Pair discovery,Permit permit,Actor actor,long now,int lifetime)
    {
        if(!Advance(now)||lifetime is <1 or >LifetimeLimit||now>long.MaxValue-lifetime||nextNonce==long.MaxValue||
            !Eligible(actor,permit,now)||Freeze(discovery,now) is not {} evidence||
            evidence.Scope.Owner!=permit.Owner||evidence.Scope.Town!=permit.Town)return null;
        var k=new SlotKey(evidence.Scope.Recipient,evidence.Slot.Index);
        // Same physical recipient slot is exclusive even with a different source, SKU or owner.
        if(rows.ContainsKey(k)||rows.Values.Any(x=>x.Offer.Generation==actor.Generation))return null;
        var offer=new Offer(epoch,++nextNonce,k,evidence.Scope,evidence.Product.Item,actor.Generation,
            actor.Role,actor.Package,permit.Goal,now,now+lifetime);
        rows.Add(k,new Row(offer,permit,evidence,Phase.Offered,null));
        return offer;
    }
    bool Find(Offer offer,out Row row)
    {
        if(offer.Ledger==epoch&&rows.TryGetValue(offer.Slot,out var found)&&found.Offer==offer)
        {row=found;return true;}
        row=null!;return false;
    }
    // Native engine calls Start before installing the held duty. This gate alone
    // is not acceptance; caller must fence its slot while awaiting the real hold.
    public bool CanBeginNativeStart(Offer offer,Actor actor,Discovery.Pair current,long now)
    {
        return Advance(now)&&Find(offer,out var row)&&row.State==Phase.Offered&&now>=offer.Issued&&
            Eligible(actor,row.Permit,now)&&actor.Generation==offer.Generation&&Freeze(current,now) is {} fresh&&
            Discovery.SameCut(row.Evidence with{Tick=now},fresh);
    }
    public bool TryAccept(Offer offer,Actor actor,Discovery.Pair current,NativeStart receipt,long now)
    {
        if(!Advance(now)||!Find(offer,out var row)||row.State!=Phase.Offered||now<offer.Issued||
            !Eligible(actor,row.Permit,now)||actor.Generation!=offer.Generation||
            receipt.Ledger!=epoch||receipt.Nonce!=offer.Nonce||receipt.Generation!=offer.Generation||
            receipt.Goal!=offer.Goal||receipt.Tick!=now||!receipt.NativeChooserAccepted||!receipt.StillHeld||
            Freeze(current,now) is not {} fresh||!Discovery.SameCut(row.Evidence with{Tick=now},fresh))return false;
        rows[offer.Slot]=row with{State=Phase.Accepted,Accepted=now};
        return true;
    }
    // Before native acceptance, a caller may abandon exactly its own offer. No replacement is implicit.
    public bool CancelUnaccepted(Offer offer,long now)
    {
        if(!Advance(now)||!Find(offer,out var row)||row.State!=Phase.Offered)return false;
        return rows.Remove(offer.Slot);
    }
    public bool TryRelease(Offer offer,NativeEnd receipt,long now)
    {
        if(!Advance(now)||!Find(offer,out var row)||row.State==Phase.Offered||row.Accepted is not {} accepted||
            receipt.Ledger!=epoch||receipt.Nonce!=offer.Nonce||receipt.Generation!=offer.Generation||
            receipt.Goal!=offer.Goal||receipt.Tick!=now||now<accepted||!receipt.NativeChooserEnded||
            !receipt.NoTaskOwned||!receipt.NoUnsettledCustody)return false;
        return rows.Remove(offer.Slot);
    }
}

