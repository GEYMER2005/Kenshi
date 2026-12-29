using System;

namespace LivingEconomyBridge.Qa.TownCustody;

/// <summary>Detached QA verifier for a possible future serial native NPC transaction. Never mutates.</summary>
internal static class DryNativeReceipt
{
    internal enum Leg { Take, Put }
    internal enum Result { Unverifiable, UnchangedRefusal, ExactCommit }
    internal record Identity(string Owner,string Worker,string Source,string Target,string Sku,string CanonicalVariant,int Slot,long Request);
    internal record Cut(long Tick,long SerialFence,Identity Binding,int Source,int Bag,int Target,string UnrelatedDigest,string CompleteDigest);
    internal record Request(Identity Binding,Leg Leg,int Units,bool Scoped,bool FreeNonPlayer,bool SameOwner,
        bool ExactContact,bool WholePlainVariant,bool Capacity,bool AllWritesCovered);
    internal record Acknowledgement(Identity Binding,Leg Leg,int Units,bool Applied);
    static bool Present(string? s)=>!string.IsNullOrWhiteSpace(s)&&s.Length<=256;
    static bool Valid(Cut f)=>f.Tick>=0&&f.SerialFence>=0&&f.Source>=0&&f.Bag>=0&&f.Target>=0&&
        Present(f.CompleteDigest)&&Present(f.UnrelatedDigest);

    internal static Result Verify(Request q,Cut before,Cut after,Acknowledgement a)
    {
        if(q.Leg is not (Leg.Take or Leg.Put)||q.Units<=0||q.Binding.Request<=0||q.Binding.Slot<0||!Present(q.Binding.Owner)||!Present(q.Binding.Worker)||
            !Present(q.Binding.Source)||!Present(q.Binding.Target)||q.Binding.Source==q.Binding.Target||
            !Present(q.Binding.Sku)||!Present(q.Binding.CanonicalVariant)||!q.Scoped||!q.FreeNonPlayer||!q.SameOwner||
            !q.ExactContact||!q.WholePlainVariant||!q.AllWritesCovered||
            !Valid(before)||!Valid(after)||before.Tick!=after.Tick||before.SerialFence!=after.SerialFence||
            before.Binding!=q.Binding||after.Binding!=q.Binding||a.Binding!=q.Binding||a.Leg!=q.Leg||
            !string.Equals(before.UnrelatedDigest,after.UnrelatedDigest,StringComparison.Ordinal))
            return Result.Unverifiable;
        if(!a.Applied)
            return a.Units==0&&before==after?Result.UnchangedRefusal:Result.Unverifiable;
        if(!q.Capacity||a.Units!=q.Units||before.CompleteDigest==after.CompleteDigest)return Result.Unverifiable;
        long sourceDelta=(long)after.Source-before.Source,bagDelta=(long)after.Bag-before.Bag,targetDelta=(long)after.Target-before.Target;
        bool conserved=q.Leg switch
        {
            Leg.Take=>before.Bag==0&&sourceDelta==-q.Units&&bagDelta==q.Units&&targetDelta==0,
            Leg.Put=>before.Bag==q.Units&&sourceDelta==0&&bagDelta==-q.Units&&targetDelta==q.Units,
            _=>false
        };
        return conserved?Result.ExactCommit:Result.Unverifiable;
    }
}
