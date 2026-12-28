namespace LivingEconomyBridge.Qa.TownCustody;

public enum Verdict { Waiting, CollectObserved, CarryObserved, Delivered, Blocked }
public sealed record Sample(long Tick,int Source,int Carrier,int Input,int Output,string Actor,string Scope,
    bool NativeCollect,bool NativeFill,bool AtSource,bool AtTarget,bool OtherUnchanged,bool ExternalReceipt,
    bool CleanVariant,bool HasTravelWitness);
public sealed record State(Verdict Verdict,Sample? Baseline=null,Sample? Last=null,int Quantity=0,string? Reason=null);

public static class Evidence
{
    public static State Advance(State s,Sample n)
    {
        if(s.Verdict is Verdict.Delivered or Verdict.Blocked)return s;
        State Fail(string why)=>s with {Verdict=Verdict.Blocked,Reason=why};
        if(n.ExternalReceipt||!n.OtherUnchanged||!n.CleanVariant||n.NativeCollect&&n.NativeFill||
           n.Source<0||n.Carrier<0||n.Input<0||n.Output<0)return Fail("unresolved-external-or-aggregate-confound");
        if(s.Baseline is not {} a)
        {
            if(!n.NativeCollect||!n.AtSource||n.Carrier!=0||n.Source<=0)return s;
            return new(Verdict.CollectObserved,n,n);
        }
        if(s.Last is not {} last||n.Tick<=last.Tick||n.Tick-last.Tick>2||
           n.Actor!=a.Actor||n.Scope!=a.Scope||n.Output!=a.Output)return Fail("continuity-or-station-output-changed");
        if(s.Verdict==Verdict.CollectObserved)
        {
            if(n.Input!=a.Input)return Fail("input-changed-before-independent-carried-sample");
            if(n.Carrier==0)
            {
                if(n.Source!=a.Source)return Fail("source-changed-without-unique-carrier-increase");
                return s with {Last=n};
            }
            if(a.Source-n.Source!=n.Carrier||!n.NativeCollect||!n.AtSource)
                return Fail("pickup-balance-or-native-source-action-not-witnessed");
            return s with {Verdict=Verdict.CarryObserved,Last=n,Quantity=n.Carrier};
        }
        if(n.Source!=a.Source-s.Quantity)return Fail("source-changed-in-transit");
        if(n.Carrier==s.Quantity&&n.Input==a.Input)return s with {Last=n};
        if(n.Carrier!=0||n.Input-a.Input!=s.Quantity||!n.NativeFill||!n.AtTarget||!n.HasTravelWitness)
            return Fail("target-balance-or-continuous-native-return-unproved");
        return s with {Verdict=Verdict.Delivered,Last=n};
    }
}
