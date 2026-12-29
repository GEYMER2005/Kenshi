using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;

namespace LebProducerDiscovery052;

// Native authored-use-node alternative, data driven. Only one exact node
// whose native marker at the hypothetical stood-on floor still selects that
// same node may become a prospective route endpoint. No actual actor edits.
internal static class NativeNodeSelection
{
    internal sealed record Node(int Index,string Id,Vector3 Raw,Vector3? Floor,Vector3? NativeMarkerFromFloor,
        bool RawExteriorLoaded,bool RawWalkable,bool RawOnSurface,bool FloorExteriorLoaded,bool FloorWalkable,
        bool FloorOnSurface,bool Stand,float StandDelta,bool DetachedNativeContact);
    internal sealed record Selected(Node Node,int OriginalIndex,float Snap,bool Alternative);
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    static bool Near(Vector3 a,Vector3 b)=>Finite(a)&&Finite(b)&&Vector3.Distance(a,b)<.01f;
    internal static Selected? Choose(Vector3 center,Vector3 originalMarker,Vector3 origin,IReadOnlyList<Node> nodes,bool decoderVerified)
    {
        if(!decoderVerified||!Finite(center)||!Finite(origin)||!Finite(originalMarker)||Near(center,originalMarker)||
           nodes.Count is <1 or >64||nodes.Any(n=>!Finite(n.Raw)||string.IsNullOrEmpty(n.Id))||
           nodes.Select(n=>n.Index).Distinct().Count()!=nodes.Count||nodes.Select(n=>n.Id).Distinct().Count()!=nodes.Count)
            return null;
        var original=nodes.Where(n=>Near(originalMarker,n.Raw)).ToArray();
        if(original is not [var initial])return null; // never escape native center fallback or missing/ambiguous native original marker
        bool Qualified(Node n)
        {
            if(Near(center,n.Raw)||nodes.Count(q=>Near(n.Raw,q.Raw))!=1||n.Floor is not {} p||
               n.NativeMarkerFromFloor is not {} selected||!Near(selected,n.Raw)||Near(selected,center)||
               !n.RawExteriorLoaded||!n.RawWalkable||!n.RawOnSurface||
               !n.FloorExteriorLoaded||!n.FloorWalkable||!n.FloorOnSurface||!n.Stand||
               !float.IsFinite(n.StandDelta)||n.StandDelta is <0 or >1||!n.DetachedNativeContact||
               !Finite(p)||Vector3.Distance(n.Raw,p)>8||Vector3.Distance(origin,p) is <10 or >500)return false;
            return true;
        }
        // Preserve the actor's exact native selected node if admissible; otherwise
        // choose only an individually re-selected exact authored alternative.
        var candidate=Qualified(initial)?initial:nodes.Where(Qualified)
            .OrderBy(n=>Vector3.DistanceSquared(origin,n.Floor!.Value)).ThenBy(n=>n.Id,StringComparer.Ordinal).FirstOrDefault();
        return candidate is null?null:new(candidate,initial.Index,Vector3.Distance(candidate.Raw,candidate.Floor!.Value),candidate.Index!=initial.Index);
    }
}
