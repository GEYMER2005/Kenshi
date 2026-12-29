using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.Qa.TownCustody;

/// <summary>Detached QA planner. Intents are proposals, not Meitou commands or authority.</summary>
internal static class DryWorkshopPlan
{
    internal record Candidate(string Town,string Owner,string Worker,string Source,string Target,string Sku,
        int Stock,int FillRoom,int RecipeLot,int CarryRoom,
        bool Authority,bool VoluntaryCivilianDuty,bool ExactLiveDemand,bool AuthenticatedEndpoints,bool CompleteRoutes);
    static bool Key(string? s)=>s is {Length:>0 and <=200}&&!string.IsNullOrWhiteSpace(s)&&!s.Any(char.IsControl);
    internal static Candidate? Select(IEnumerable<Candidate> rows)
    {
        var unique=rows.Where(x=>x is not null&&Key(x.Town)&&Key(x.Owner)&&Key(x.Worker)&&Key(x.Source)&&Key(x.Target)&&Key(x.Sku)&&
            x.Source!=x.Target&&x.Authority&&x.VoluntaryCivilianDuty&&x.ExactLiveDemand&&x.AuthenticatedEndpoints&&x.CompleteRoutes&&
            x.RecipeLot>0&&x.RecipeLot<=x.Stock&&x.RecipeLot<=x.FillRoom&&x.RecipeLot<=x.CarryRoom).Distinct().Take(2).ToArray();
        return unique is [var one]?one:null; // one global transaction; no arbitrary tie break
    }

    internal enum Intent { None, WalkToSource, TakeNative, WalkToTarget, PutNative, Complete, Abort, Reconcile }
    internal enum Stage { New, Approach, Taking, Carry, Putting, Done, Aborted, Uncertain }
    internal record Frame(long Tick,int Source,int Carrier,int Target,bool ExactIdentityAndScope,bool LegalCurrentState,
        bool SourceContact,bool TargetContact,bool ObservedWalk,bool NativeReceipt);
    internal sealed class Trip(Candidate plan,long deadline)
    {
        internal Stage State {get;private set;}
        long tick=-1;
        int source,target;
        bool carriedWalk;
        internal Intent Step(Frame f)
        {
            if(State is Stage.Done or Stage.Aborted or Stage.Uncertain)return Intent.None;
            if(f.Tick<=tick||f.Tick>deadline||f.Tick<0||!f.ExactIdentityAndScope||!f.LegalCurrentState||
                f.Source<0||f.Carrier<0||f.Target<0)
                return Stop();
            tick=f.Tick;
            switch(State)
            {
                case Stage.New:
                    if(Select([plan]) is null||f.Carrier!=0||f.Source!=plan.Stock||f.Source<plan.RecipeLot||
                        (long)f.Target+plan.RecipeLot>int.MaxValue||f.NativeReceipt)
                        return Stop();
                    source=f.Source;target=f.Target;
                    State=Stage.Approach;
                    return Intent.WalkToSource;
                case Stage.Approach:
                    if(f.Carrier!=0||f.Source!=source||f.Target!=target||f.NativeReceipt)return Stop();
                    if(!f.SourceContact)return Intent.None;
                    State=Stage.Taking;
                    return Intent.TakeNative;
                case Stage.Taking:
                    if(f.Source==source&&f.Carrier==0&&f.Target==target&&!f.NativeReceipt)return Intent.None;
                    if(!f.SourceContact||!f.NativeReceipt||f.Source!=source-plan.RecipeLot||
                        f.Carrier!=plan.RecipeLot||f.Target!=target)return Stop();
                    State=Stage.Carry;
                    return Intent.WalkToTarget;
                case Stage.Carry:
                    if(f.NativeReceipt||f.Source!=source-plan.RecipeLot||f.Carrier!=plan.RecipeLot||f.Target!=target)return Stop();
                    carriedWalk|=f.ObservedWalk;
                    if(!f.TargetContact||!carriedWalk)return Intent.None;
                    State=Stage.Putting;
                    return Intent.PutNative;
                case Stage.Putting:
                    if(f.Source==source-plan.RecipeLot&&f.Carrier==plan.RecipeLot&&f.Target==target&&!f.NativeReceipt)
                        return Intent.None;
                    if(!f.TargetContact||!f.NativeReceipt||f.Source!=source-plan.RecipeLot||
                        f.Carrier!=0||f.Target!=target+plan.RecipeLot)return Stop();
                    State=Stage.Done;
                    return Intent.Complete;
                default: return Intent.None;
            }
        }
        Intent Stop()
        {
            // Once pickup was requested, keep the trip quarantined. No refund, retry,
            // synthetic rollback, reassignment, or assumption that the native lot is gone.
            if(State is Stage.Taking or Stage.Carry or Stage.Putting){State=Stage.Uncertain;return Intent.Reconcile;}
            State=Stage.Aborted;
            return Intent.Abort;
        }
    }
}
