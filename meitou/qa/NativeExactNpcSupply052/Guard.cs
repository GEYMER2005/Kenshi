using System.Numerics;

namespace LebQa.NativeExactNpcSupply052;

public enum Leg { Enrolled, WalkingToDonor, AwaitingPickup, Carrying, WalkingToProducer, AwaitingDeposit, Delivered, Blocked, CarrierCustodyUnresolved }
public enum ActionKind { WalkToExactDonor, TakeOneAtBoundDonor, WalkToExactProducer, PutOneIntoBoundInput }
public sealed record Permit(string Session, string PermitId, string PaidReceiptId, string Donor, string Producer, int InputSlot,
    string Town, string Owner, string Record, string Variant, string CarrierStable, string CarrierLiveGeneration,
    string SeparateOperator, long ExpiresAt);
public sealed record Frame(string Session, string EnrolledPermitId, string VerifiedPaidReceiptId, string CarrierStable, string CarrierLiveGeneration, string CarrierOwner, string Town,
    string Operator, string Donor, string DonorOwner, string Producer, string ProducerOwner,
    string DonorGridIdentity, string CarrierGridIdentity, string ProducerInputIdentity,
    string DonorRecord, string DonorVariant, string? CarriedRecord, string? CarriedVariant,
    string InputRecord, int InputSlot, int InputCapacity, int DonorUnits, int CarrierUnits, int InputUnits,
    long BuyerCats, long SellerCats, long Tick, Vector3 CarrierAt, Vector3 DonorAt, Vector3 ProducerAt,
    string? CarrierInterior, string? DonorInterior, string? ProducerInterior,
    bool Loaded, bool ActorIdleAndLawful, bool NativeRouteExclusive, bool CleanUnalteredGrids,
    bool ProducerOff, bool DonorNotShopStock, bool PaidReceiptVerified, bool NoOtherUsageOrOrder,
    bool ColdOrReload = false, Token? ObservedNativeWalk = null);
public sealed record Token(string PermitId, string Session, ActionKind Kind, int Ordinal, long ObservedAt, string Target,
    string CarrierLiveGeneration, string Record, string Variant, int Slot);
public sealed record TransferReceipt(Token Token, int Units, string Record, string Variant, string SourceIdentity, string TargetIdentity);
public sealed record State(Permit Permit, Leg Leg, Frame Baseline, Frame Previous, Vector3? WalkStart,
    Vector3? PickupAt, Token? Pending, bool NativeWalkWitnessed, string? StopReason);
public sealed record Decision(State State, Token? Action = null);

/// <summary>
/// Boundary only: no game API, no writer, no implicit retries.
/// A mounted adapter must dispatch once on the same guarded serial frame and enforce all native authority itself.
/// </summary>
public interface IExactSupplyAdapter
{
    Frame ReadExactFrame(Permit permit);
    bool AlreadySpent(string permitId, string paidReceiptId);
    // Must atomically mark this action token emitted before any game mutation. Unknown results must stay unknown.
    bool TryMarkDispatched(Token token);
    // Optional native implementation. Absence of a lawful exact writer means this remains unimplemented.
    TransferReceipt? DispatchExact(Token token);
}

public static class SupplyGuard
{
    const float Contact = 20, Vertical = 8, MinimumWalk = 30, MaxStep = 45;
    const long MaxObservationGap = 60;
    static bool Known(string? value) => !string.IsNullOrWhiteSpace(value);
    static bool Finite(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
    static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.Ordinal);

    public static State? Enroll(Permit p, Frame f, bool alreadySpent)
    {
        if (alreadySpent || !new[]{p.Session,p.PermitId,p.PaidReceiptId,p.Donor,p.Producer,p.Town,p.Owner,p.Record,p.Variant,
              p.CarrierStable,p.CarrierLiveGeneration,p.SeparateOperator}.All(Known) ||
            p.InputSlot < 0 || p.CarrierStable == p.SeparateOperator || p.Donor == p.Producer ||
            !Core(p, f) || !Balances(f,1,0,0) || Vector3.Distance(f.DonorAt,f.ProducerAt) < MinimumWalk + 2*Contact)
            return null;
        return new(p,Leg.Enrolled,f,f,null,null,null,false,null);
    }

    public static Decision Observe(State s, Frame f, TransferReceipt? receipt = null, bool cancel = false)
    {
        if (s.Leg is Leg.Delivered or Leg.Blocked or Leg.CarrierCustodyUnresolved) return new(s);
        if (cancel) return Stop(s,"cancelled");
        if (!Core(s.Permit,f) || !SameGridScope(s.Baseline,f) || f.Tick <= s.Previous.Tick ||
            f.Tick-s.Previous.Tick > MaxObservationGap || Vector3.Distance(f.CarrierAt,s.Previous.CarrierAt)>MaxStep)
            return Stop(s,"scope-continuity-or-external-change");
        var prior=s.Previous;
        if(f.ObservedNativeWalk is {} walk&&(s.Leg is not (Leg.WalkingToDonor or Leg.WalkingToProducer)||walk!=s.Pending))
            return Stop(s,"unbound-native-walk");
        s=s with {Previous=f,NativeWalkWitnessed=s.NativeWalkWitnessed||f.ObservedNativeWalk is not null};
        if (receipt is not null && s.Leg is not (Leg.AwaitingPickup or Leg.AwaitingDeposit))
            return Stop(s,"out-of-phase-receipt");

        switch(s.Leg)
        {
            case Leg.Enrolled:
                if (!Balances(f,1,0,0)) return Stop(s,"donor-baseline-changed");
                return Emit(s with {Leg=Leg.WalkingToDonor,WalkStart=f.CarrierAt},ActionKind.WalkToExactDonor,f,1,s.Permit.Donor);
            case Leg.WalkingToDonor:
                if (!Balances(f,1,0,0)) return Stop(s,"stock-moved-before-pickup");
                if (!At(f.CarrierAt,f.DonorAt,f.CarrierInterior,f.DonorInterior) || !Walked(s,f)) return new(s);
                return Emit(s with {Leg=Leg.AwaitingPickup,PickupAt=f.CarrierAt},ActionKind.TakeOneAtBoundDonor,f,2,s.Permit.Donor);
            case Leg.AwaitingPickup:
                if (!At(f.CarrierAt,f.DonorAt,f.CarrierInterior,f.DonorInterior)) return Stop(s,"lost-donor-contact");
                if (receipt is null)
                    return Balances(f,1,0,0) ? new(s) : Stop(s,"unreceipted-pickup");
                if (!ExactReceipt(s,receipt,f.DonorGridIdentity,f.CarrierGridIdentity) || !Balances(f,0,1,0))
                    return Stop(s,"pickup-did-not-reconcile");
                return new(s with {Leg=Leg.Carrying,Pending=null,PickupAt=f.CarrierAt});
            case Leg.Carrying:
                if (!Balances(f,0,1,0)) return Stop(s,"custody-changed");
                return Emit(s with {Leg=Leg.WalkingToProducer,WalkStart=f.CarrierAt},ActionKind.WalkToExactProducer,f,3,s.Permit.Producer);
            case Leg.WalkingToProducer:
                if (!Balances(f,0,1,0)) return Stop(s,"stock-moved-in-transit");
                if (!At(f.CarrierAt,f.ProducerAt,f.CarrierInterior,f.ProducerInterior)||!Walked(s,f)||
                    s.PickupAt is not {} p||Vector3.Distance(p,f.CarrierAt)<MinimumWalk) return new(s);
                return Emit(s with {Leg=Leg.AwaitingDeposit},ActionKind.PutOneIntoBoundInput,f,4,s.Permit.Producer);
            case Leg.AwaitingDeposit:
                if (!At(f.CarrierAt,f.ProducerAt,f.CarrierInterior,f.ProducerInterior)) return Stop(s,"lost-producer-contact");
                if (receipt is null)
                    return Balances(f,0,1,0) ? new(s) : Stop(s,"unreceipted-deposit");
                if (!ExactReceipt(s,receipt,f.CarrierGridIdentity,f.ProducerInputIdentity)||!Balances(f,0,0,1))
                    return Stop(s,"deposit-did-not-reconcile");
                return new(s with {Leg=Leg.Delivered,Pending=null});
            default: return new(s with {Previous=prior});
        }
    }

    private static bool Core(Permit p, Frame f) => !f.ColdOrReload && f.Tick>=0 && f.Tick<=p.ExpiresAt &&
        f.Loaded && f.ActorIdleAndLawful && f.NativeRouteExclusive && f.CleanUnalteredGrids && f.ProducerOff && f.DonorNotShopStock &&
        f.PaidReceiptVerified && f.NoOtherUsageOrOrder && f.BuyerCats>=0 && f.SellerCats>=0 &&
        Same(f.Session,p.Session) && Same(f.EnrolledPermitId,p.PermitId) && Same(f.VerifiedPaidReceiptId,p.PaidReceiptId) &&
        Same(f.CarrierStable,p.CarrierStable) && Same(f.CarrierLiveGeneration,p.CarrierLiveGeneration) &&
        Same(f.CarrierOwner,p.Owner) && Same(f.Town,p.Town) && Same(f.Operator,p.SeparateOperator) &&
        Same(f.Donor,p.Donor) && Same(f.DonorOwner,p.Owner) && Same(f.Producer,p.Producer) && Same(f.ProducerOwner,p.Owner) &&
        Same(f.DonorRecord,p.Record) && Same(f.DonorVariant,p.Variant) && Same(f.InputRecord,p.Record) &&
        f.InputSlot==p.InputSlot && f.InputCapacity>0 && f.InputUnits<=f.InputCapacity &&
        (f.CarrierUnits==0 ? f.CarriedRecord is null && f.CarriedVariant is null :
                            Same(f.CarriedRecord,p.Record) && Same(f.CarriedVariant,p.Variant)) &&
        new[]{f.DonorGridIdentity,f.CarrierGridIdentity,f.ProducerInputIdentity}.All(Known) &&
        new[]{f.DonorGridIdentity,f.CarrierGridIdentity,f.ProducerInputIdentity}.Distinct(StringComparer.Ordinal).Count()==3 &&
        Finite(f.CarrierAt)&&Finite(f.DonorAt)&&Finite(f.ProducerAt);

    private static bool SameGridScope(Frame a, Frame b) =>
        a.DonorGridIdentity==b.DonorGridIdentity&&a.CarrierGridIdentity==b.CarrierGridIdentity&&a.ProducerInputIdentity==b.ProducerInputIdentity&&
        a.DonorAt==b.DonorAt&&a.ProducerAt==b.ProducerAt&&a.DonorInterior==b.DonorInterior&&a.ProducerInterior==b.ProducerInterior&&
        a.InputCapacity==b.InputCapacity&&a.BuyerCats==b.BuyerCats&&a.SellerCats==b.SellerCats;

    private static bool Balances(Frame f,int a,int b,int c) => f.DonorUnits==a&&f.CarrierUnits==b&&f.InputUnits==c;
    private static bool Walked(State s,Frame f) => s.NativeWalkWitnessed&&s.WalkStart is {} start&&Vector3.Distance(start,f.CarrierAt)>=MinimumWalk;
    private static bool At(Vector3 a,Vector3 b,string? x,string? y) =>
        Same(x,y)&&Math.Abs(a.Y-b.Y)<=Vertical&&Vector3.Distance(a,b)<=Contact;

    private static bool ExactReceipt(State s,TransferReceipt r,string source,string target) =>
        s.Pending is {} token && r.Token==token&&r.Units==1&&r.Record==s.Permit.Record&&r.Variant==s.Permit.Variant&&
        r.SourceIdentity==source&&r.TargetIdentity==target;

    private static Decision Emit(State s,ActionKind kind,Frame f,int ordinal,string site)
    {
        var token=new Token(s.Permit.PermitId,s.Permit.Session,kind,ordinal,f.Tick,site,s.Permit.CarrierLiveGeneration,
            s.Permit.Record,s.Permit.Variant,kind==ActionKind.PutOneIntoBoundInput?s.Permit.InputSlot:-1);
        return new(s with {Pending=token,NativeWalkWitnessed=false},token);
    }

    private static Decision Stop(State s,string reason) =>
        new(s with {Leg=s.Leg is Leg.AwaitingPickup or Leg.Carrying or Leg.WalkingToProducer or Leg.AwaitingDeposit ?
                        Leg.CarrierCustodyUnresolved : Leg.Blocked,Pending=null,StopReason=reason});
}
