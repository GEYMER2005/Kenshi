using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;

namespace LebProducerDiscovery052;

// Same exact original native-node and geometric caps; independently report
// matching original index and every candidate's rejection, even when no selection.
// This is prospective geometry and never a real contact or permission.
internal static class NativeNodeSelection
{
    internal sealed record Node(int Index,string Id,Vector3 Raw,Vector3? Floor,Vector3? NativeMarkerFromFloor,
        bool RawExteriorLoaded,bool RawWalkable,bool RawOnSurface,bool FloorExteriorLoaded,bool FloorWalkable,
        bool FloorOnSurface,bool Stand,float StandDelta,bool DetachedNativeContact);
    internal sealed record Selected(Node Node,int OriginalIndex,float Snap,bool Alternative);
    [Flags] internal enum Reject
    {
        None=0,Center=1,AmbiguousRaw=2,NoFloor=4,NativeReselection=8,RawGeometry=16,FloorGeometry=32,
        Stand=64,Contact=128,Snap=256,Origin=512
    }
    internal sealed record Candidate(int Index,string Id,Reject Flags,float? Snap,float? OriginDistance,float? NativeMarkerDelta);
    internal sealed record Inspection(int? OriginalIndex,string? GlobalReject,IReadOnlyList<Candidate> Candidates,Selected? Selected);
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    static bool Near(Vector3 a,Vector3 b)=>Finite(a)&&Finite(b)&&Vector3.Distance(a,b)<.01f;
    static float? Distance(Vector3 a,Vector3? b)=>Finite(a)&&b is {} p&&Finite(p)?Vector3.Distance(a,p):null;

    internal static Inspection Inspect(Vector3 center,Vector3 originalMarker,Vector3 origin,IReadOnlyList<Node> nodes,bool decoderVerified)
    {
        var original=nodes.Where(n=>Near(originalMarker,n.Raw)).Take(2).ToArray();
        int? originalIndex=original.Length==1?original[0].Index:null;
        string? global=!decoderVerified?"native-decoder-unverified":
            !Finite(center)||!Finite(origin)||!Finite(originalMarker)?"nonfinite-scope":
            Near(center,originalMarker)?"native-original-center-refused":
            nodes.Count is <1 or >64?"native-node-count-refused":
            nodes.Any(n=>!Finite(n.Raw)||string.IsNullOrEmpty(n.Id))?"invalid-native-node":
            nodes.Select(n=>n.Index).Distinct().Count()!=nodes.Count||nodes.Select(n=>n.Id).Distinct().Count()!=nodes.Count?"duplicate-native-id":
            original.Length!=1?"native-original-marker-not-unique":null;
        if(nodes.Count>64)return new(originalIndex,global,[],null);
        var candidates=nodes.Select(n=>{
            Reject bits=Reject.None;
            float? snap=Distance(n.Raw,n.Floor),dist=Distance(origin,n.Floor),reselect=Distance(n.Raw,n.NativeMarkerFromFloor);
            if(Near(center,n.Raw))bits|=Reject.Center;
            if(nodes.Count(q=>Near(n.Raw,q.Raw))!=1)bits|=Reject.AmbiguousRaw;
            if(n.Floor is not {} p||!Finite(p))bits|=Reject.NoFloor;
            if(n.NativeMarkerFromFloor is not {} m||!Near(m,n.Raw)||Near(m,center))bits|=Reject.NativeReselection;
            if(!n.RawExteriorLoaded||!n.RawWalkable||!n.RawOnSurface)bits|=Reject.RawGeometry;
            if(!n.FloorExteriorLoaded||!n.FloorWalkable||!n.FloorOnSurface)bits|=Reject.FloorGeometry;
            if(!n.Stand||!float.IsFinite(n.StandDelta)||n.StandDelta is <0 or >1)bits|=Reject.Stand;
            if(!n.DetachedNativeContact)bits|=Reject.Contact;
            if(!snap.HasValue||snap>8)bits|=Reject.Snap;
            if(!dist.HasValue||dist is <10 or >CityRouteGate.EndpointMax)bits|=Reject.Origin;
            return new Candidate(n.Index,n.Id,bits,snap,dist,reselect);
        }).ToArray();
        if(global is not null)return new(originalIndex,global,candidates,null);
        var initial=original[0];
        bool Qualified(Node n)=>candidates.Single(q=>q.Index==n.Index).Flags==Reject.None;
        var chosen=Qualified(initial)?initial:nodes.Where(Qualified).OrderBy(n=>Vector3.DistanceSquared(origin,n.Floor!.Value))
            .ThenBy(n=>n.Id,StringComparer.Ordinal).FirstOrDefault();
        return new(originalIndex,chosen is null?"no-qualified-native-node":null,candidates,
            chosen is null?null:new(chosen,initial.Index,Vector3.Distance(chosen.Raw,chosen.Floor!.Value),chosen.Index!=initial.Index));
    }
    internal static Selected? Choose(Vector3 center,Vector3 originalMarker,Vector3 origin,IReadOnlyList<Node> nodes,bool decoderVerified)=>
        Inspect(center,originalMarker,origin,nodes,decoderVerified).Selected;
}
