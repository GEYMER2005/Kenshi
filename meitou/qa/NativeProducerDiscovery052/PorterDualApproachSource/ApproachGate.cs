using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;

namespace LebProducerDiscovery052;

// Generic detached route validation. No named item, site, role or writer.
internal static class ApproachGate
{
    internal sealed record PathCut(bool Found,bool Unreachable,bool Provisional,bool DeadEnd,int Exact,IReadOnlyList<Vector3> Points);
    internal static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    internal static bool Exact(PathCut p,Vector3 start,Vector3 destination,Func<Vector3,bool> safe)
    {
        if(!Finite(start)||!Finite(destination)||!p.Found||p.Unreachable||p.Provisional||p.DeadEnd||
           p.Points.Count is <2 or >128||p.Exact<p.Points.Count||
           Vector3.Distance(start,p.Points[0])>2||Vector3.Distance(destination,p.Points[^1])>2)return false;
        float length=0;
        for(int i=0;i<p.Points.Count;i++)
        {
            var n=p.Points[i];if(!Finite(n)||!safe(n))return false;
            if(i==0)continue;
            var from=p.Points[i-1];float span=Vector3.Distance(from,n);length+=span;
            if(!float.IsFinite(length)||length>600)return false;
            for(int j=1;j<Math.Ceiling(span/8);j++)
                if(!safe(Vector3.Lerp(from,n,j*8/span)))return false;
        }
        // Deliberately useful approach, not a standing-contact proof.
        return length>=10;
    }
    // Real fixture permission must be independently revalidated; this only compares snapshots.
    // Native source can grow, but never be debited by this empty approach diagnostic.
    internal static bool Continuous(Discovery.Pair original,Discovery.Pair now,int lastStock)=>
        original.Scope==now.Scope&&now.Tick>=original.Tick&&now.RegistryVersion>=original.RegistryVersion&&
        ReferenceEquals(original.Source.Identity,now.Source.Identity)&&ReferenceEquals(original.Recipient.Identity,now.Recipient.Identity)&&
        original.Source.DataId==now.Source.DataId&&original.Recipient.DataId==now.Recipient.DataId&&
        ReferenceEquals(original.Slot.Identity,now.Slot.Identity)&&original.Slot==now.Slot&&
        original.Recipient.Slots.SequenceEqual(now.Recipient.Slots)&&original.Recipient.Product==now.Recipient.Product&&
        original.Product.Item==now.Product.Item&&original.Product.Capacity==now.Product.Capacity&&
        now.Product.Count>=lastStock&&now.Product.Count<=now.Product.Capacity&&now.Product.Count>0;
    internal static bool ActualMove(Vector3 previous,Vector3 current,long previousTick,long tick)=>
        Finite(previous)&&Finite(current)&&tick>previousTick&&tick-previousTick<=6&&
        Vector3.Distance(previous,current)<=12*(tick-previousTick);
    internal static bool Arrived(Vector3 origin,Vector3 actual,Vector3 target,int movedFrames,bool ownedWalkEnded,bool onSurface,bool nativeContact)=>
        Finite(origin)&&Finite(actual)&&Finite(target)&&movedFrames>=2&&ownedWalkEnded&&onSurface&&nativeContact&&
        Vector3.Distance(origin,actual)>=8&&Vector3.Distance(actual,target)<=4;
}
