
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
namespace LivingEconomyBridge.ConnectedOrder;

/// Structural no-dispatch wrapper. Flags and native references below are proof obligations,
/// not evidence manufactured by this type. All transitions are immutable proposals:
/// the live host would need to authenticate native witnesses and persist exact CAS.
internal static class ScopedProcurementPlan
{
    internal sealed record Destination(string Lineage,string NamedSave,string NativeSite,string Owner,string StorageKey,string Record,string ExactVariant);
    internal sealed record Mount(Destination Binding,object NativeWorld,object NativeInventory);
    internal sealed record Physical(int OnHand,int HeldForOthers);
    internal sealed record InboundLot(Guid Order, string PhysicalLot, ulong StableCarrier, Destination Destination,
        int Remaining, bool PhysicalCargoWitnessed, bool LiveOrExactOwnedArchive);
    internal sealed record Observation(Destination Destination,long Serial,long Tick,Mount? Mounted,Physical? Live,
        ImmutableArray<InboundLot> ActiveIncoming,bool IncomingRegisterComplete);
    internal sealed record Claim(Guid Id,Destination Destination,long Observation,long Tick,
        ImmutableArray<ProcurementBillPlan.NativeBid> Quotes);
    internal sealed record Book(Mount Mount,long Revision,long UsedObservation,Observation? Current,
        Observation? LastLive,Claim? Planned,ImmutableHashSet<Guid> SeenClaimIds,ImmutableHashSet<Guid> FinishedEvents);
    internal sealed record Proposal(Book Expected,Book Next);
    internal enum Outcome { Invalid, StaleOrUnknownStock, UnknownIncoming, ActivePlan, ReusedObservation,
        DestinationComplete, CoveredByActiveIncoming, QuoteCannotFill, QuoteOverBudget, PlannedOnly }
    internal sealed record Result(Outcome Status,int? ActualOnHand=null,int? IncomingSeparate=null,int? PlannedUnits=null,Proposal? Proposal=null);
    internal enum End { MateriallyDeposited, ConfirmedLoss }
    internal sealed record CloseEvidence(Guid Event,Guid Claim,Destination Destination,long Tick,long ObservationSerial,End End,
        ImmutableArray<LotEvidence> Lots,bool ExactAuthoritativeEvent);
    internal sealed record LotEvidence(string PhysicalLot,int Units,ulong StableCarrier,
        bool WasBoundToThisClaim,bool ExactNativeDepositOrLoss);

    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&x.Trim()==x&&!x.Any(char.IsControl);
    static bool D(Destination d)=>Key(d.Lineage)&&Key(d.NamedSave)&&Key(d.NativeSite)&&Key(d.Owner)&&Key(d.StorageKey)&&
        Key(d.Record)&&Key(d.ExactVariant,4096);
    static bool SameMount(Mount a,Mount b)=>a.Binding==b.Binding&&
        ReferenceEquals(a.NativeWorld,b.NativeWorld)&&ReferenceEquals(a.NativeInventory,b.NativeInventory);
    static bool Known(Physical p)=>p.OnHand>=0&&p.HeldForOthers>=0&&p.HeldForOthers<=p.OnHand;
    internal static Book? Start(Mount m)=>D(m.Binding)&&m.NativeWorld is not null&&m.NativeInventory is not null
        ?new(m,0,0,null,null,null,ImmutableHashSet<Guid>.Empty,ImmutableHashSet<Guid>.Empty):null;

    internal static Proposal? Publish(Book expected,long observedRevision,Observation snapshot)
    {
        if(expected.Revision!=observedRevision||expected.Revision==long.MaxValue||snapshot.Destination!=expected.Mount.Binding||
           snapshot.Serial<=0||snapshot.Tick<0||
           (expected.Current is {} previous&&(snapshot.Serial<=previous.Serial||snapshot.Tick<=previous.Tick))||
           (snapshot.Live is not null&&(snapshot.Mounted is null||!SameMount(expected.Mount,snapshot.Mounted)||!Known(snapshot.Live)))||
           (snapshot.Live is null&&snapshot.Mounted is not null)||
           snapshot.ActiveIncoming.IsDefault||snapshot.ActiveIncoming.Length>128)return null;

        // A missing active machine stays null. Keep the prior live snapshot for
        // display/diagnostics only; Ask never consults LastLive.
        var next=expected with {Revision=expected.Revision+1,Current=snapshot,
            LastLive=snapshot.Live is not null?snapshot:expected.LastLive};
        return new(expected,next);
    }

    static int? Inbound(Observation o)
    {
        if(!o.IncomingRegisterComplete||o.ActiveIncoming.IsDefault||o.ActiveIncoming.Length>128)return null;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        long total=0;
        foreach(var x in o.ActiveIncoming){
            if(x is null||x.Destination!=o.Destination||x.Order==Guid.Empty||x.StableCarrier==0||
               !Key(x.PhysicalLot)||!ids.Add(x.PhysicalLot)||!x.PhysicalCargoWitnessed||!x.LiveOrExactOwnedArchive||
               x.Remaining is <=0 or >4096)return null;
            total+=x.Remaining;
        }
        return total<=int.MaxValue?(int)total:null;
    }

    internal static Result Ask(Book expected,long observedRevision,long now,int target,long payable,
        IReadOnlyList<ProcurementBillPlan.NativeBid> quotes,Guid newClaimId)
    {
        if(expected.Revision!=observedRevision||expected.Revision==long.MaxValue||now<0||target is <=0 or >4096||
           payable<0||newClaimId==Guid.Empty||expected.SeenClaimIds.Count>=4096||expected.SeenClaimIds.Contains(newClaimId))
            return new(Outcome.Invalid);
        if(expected.Current is not {Mounted:{} mounted,Live:{} live} o||o.Tick!=now||!SameMount(expected.Mount,mounted))
            return new(Outcome.StaleOrUnknownStock);
        if(!Known(live))return new(Outcome.StaleOrUnknownStock);
        int? incoming=Inbound(o);
        if(incoming is null)return new(Outcome.UnknownIncoming,live.OnHand);
        Result Stop(Outcome x)=>new(x,live.OnHand,incoming);
        if(expected.Planned is not null)return Stop(Outcome.ActivePlan);
        if(expected.UsedObservation>=o.Serial)return Stop(Outcome.ReusedObservation);

        int free=live.OnHand-live.HeldForOthers;
        int originalDeficit=Math.Max(0,target-free);
        if(originalDeficit==0)return Stop(Outcome.DestinationComplete);
        int toCover=Math.Min(originalDeficit,incoming.Value);
        if(toCover==originalDeficit)return Stop(Outcome.CoveredByActiveIncoming);
        // Keep real on-hand unchanged, including held stock. Incoming only
        // reduces the planning target, never warehouse availability or display.
        int effectiveTarget=target-toCover;
        var own=o.Destination;
        if(quotes.Count>4096)return Stop(Outcome.Invalid);
        var conflictingLots=o.ActiveIncoming.Select(x=>x.PhysicalLot).ToHashSet(StringComparer.Ordinal);
        var eligible=quotes.Where(b=>b is not null&&b.Record==own.Record&&b.ExactVariant==own.ExactVariant&&
           !conflictingLots.Contains(b.NativeLot)).ToArray();
        // Source lot strings must be canonical, globally scoped IDs supplied
        // by the future host. Two distinct quotes for one lot may not be used.
        var alias=eligible.GroupBy(x=>x.NativeLot,StringComparer.Ordinal).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.Ordinal);
        eligible=eligible.Where(x=>!alias.Contains(x.NativeLot)).ToArray();
        var answer=ProcurementBillPlan.Plan([new(own.Record,effectiveTarget,live.OnHand,live.HeldForOthers,true)],eligible,now,payable);
        if(answer.Status==ProcurementBillPlan.Result.OverBudget)return Stop(Outcome.QuoteOverBudget);
        if(answer.Status!=ProcurementBillPlan.Result.Ready||answer.Plan is not {} intent)return Stop(Outcome.QuoteCannotFill);
        var bids=intent.Bids.ToImmutableArray();
        if(bids.Select(x=>x.Units).Sum()!=originalDeficit-toCover||o.ActiveIncoming.Any(x=>x.Order==newClaimId))
            return Stop(Outcome.Invalid);
        var claim=new Claim(newClaimId,own,o.Serial,now,bids);
        var proposed=expected with {Revision=expected.Revision+1,UsedObservation=o.Serial,
           SeenClaimIds=expected.SeenClaimIds.Add(newClaimId),Planned=claim};
        return new(Outcome.PlannedOnly,live.OnHand,incoming,originalDeficit-toCover,new(expected,proposed));
    }

    internal static Proposal? Close(Book expected,long observedRevision,CloseEvidence proof)
    {
        var c=expected.Planned;
        if(expected.Revision!=observedRevision||expected.Revision==long.MaxValue||c is null||
           c.Id!=proof.Claim||proof.Destination!=c.Destination||proof.Event==Guid.Empty||
           !proof.ExactAuthoritativeEvent||proof.Tick<=c.Tick||expected.FinishedEvents.Count>=4096||
           expected.FinishedEvents.Contains(proof.Event)||proof.Lots.IsDefaultOrEmpty||proof.Lots.Length!=c.Quotes.Length)
             return null;
        if(proof.End==End.MateriallyDeposited)
        {
            if(expected.Current is not {Mounted:{} m,Live:not null} now||now.Serial<=c.Observation||now.Serial!=proof.ObservationSerial||
               now.Tick!=proof.Tick||!SameMount(m,expected.Mount)||Inbound(now) is null||now.ActiveIncoming.Any(x=>x.Order==c.Id))
                return null;
        }
        else if(proof.End!=End.ConfirmedLoss||proof.ObservationSerial<c.Observation||
                (expected.Current is {} prior&&(proof.ObservationSerial!=prior.Serial||proof.Tick<prior.Tick||
                 prior.ActiveIncoming.Any(x=>x is {PhysicalCargoWitnessed:true,LiveOrExactOwnedArchive:true}&&x.Order==c.Id))))
             return null;
        var bids=c.Quotes.ToDictionary(x=>x.NativeLot,StringComparer.Ordinal);
        var names=new HashSet<string>(StringComparer.Ordinal);
        foreach(var l in proof.Lots){
            if(l is null||!Key(l.PhysicalLot)||!names.Add(l.PhysicalLot)||!bids.TryGetValue(l.PhysicalLot,out var q)||
               l.Units!=q.Units||l.StableCarrier==0||!l.WasBoundToThisClaim||!l.ExactNativeDepositOrLoss)return null;
        }
        // Even proved loss cannot re-use the old stock sample; UsedObservation
        // is preserved, and Ask enforces exact fresh sampling tick.
        return new(expected,expected with {Revision=expected.Revision+1,Planned=null,
                FinishedEvents=expected.FinishedEvents.Add(proof.Event)});
    }

    // Test helper/structural shape only. Real persistence must use one atomic
    // CAS over the verified exact active Book in the same native lineage.
    internal static Book? CompareAndSwap(Book current,Proposal proposal)=>
        ReferenceEquals(current,proposal.Expected)&&proposal.Next.Revision==current.Revision+1?proposal.Next:null;
}
