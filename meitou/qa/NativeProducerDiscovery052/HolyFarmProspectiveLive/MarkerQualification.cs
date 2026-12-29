using System;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;

namespace LebProducerDiscovery052;

// Data-derived work-marker qualification only. No path, permission, actual
// arrival or stock transfer implied. The caller must attest actual native reads.
internal static class MarkerQualification
{
    internal readonly record struct Node(int Index,string Id,Vector3 Position);
    internal sealed record Evidence(Vector3 Center,Vector3 Raw,Vector3 Floor,IReadOnlyList<Node> Nodes,
        bool DecoderVerified,bool RawLoadedExterior,bool RawWalkable,bool RawOnSurface,bool FloorLoadedExterior,bool FloorWalkable,
        bool FloorOnSurface,bool NativeStand,float StandDelta,bool DetachedNativeContact,float NativeReach);
    internal readonly record struct Qualified(Vector3 Point,int Nodes,int? Index,float Snap,string Kind);
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    internal static Qualified? Check(Evidence e)
    {
        if(!e.DecoderVerified||!Finite(e.Center)||!Finite(e.Raw)||!Finite(e.Floor)||
           !e.RawLoadedExterior||!e.RawWalkable||!e.RawOnSurface||!e.FloorLoadedExterior||!e.FloorWalkable||
           !e.FloorOnSurface||!e.NativeStand||!float.IsFinite(e.StandDelta)||e.StandDelta is <0 or >1||
           !e.DetachedNativeContact||!float.IsFinite(e.NativeReach)||e.NativeReach<=0||e.Nodes.Count>64||
           e.Nodes.Any(n=>!Finite(n.Position)||string.IsNullOrEmpty(n.Id))||
           e.Nodes.Select(n=>n.Index).Distinct().Count()!=e.Nodes.Count||e.Nodes.Select(n=>n.Id).Distinct().Count()!=e.Nodes.Count)
            return null;
        bool atCenter=Vector3.Distance(e.Raw,e.Center)<.01f;
        float offset=Vector3.Distance(e.Raw,e.Floor);
        if(!float.IsFinite(offset))return null;
        // A proven authored lack of use nodes is the only permitted center path.
        if(e.Nodes.Count==0)return e.Raw==e.Center&&offset<=1?
            new(e.Floor,0,null,offset,"native-authored-no-node-center"):null;
        // Never allow center when native nodes exist, even if a node coincides.
        if(atCenter||offset>8)return null;
        var matched=e.Nodes.Where(n=>Vector3.Distance(n.Position,e.Raw)<.01f).ToArray();
        return matched is [var one]?new(e.Floor,e.Nodes.Count,one.Index,offset,"exact-native-noncentral-use-node"):null;
    }
    internal static bool StillNativeStamp(object oldWalk,object newWalk,object oldMesh,object newMesh,int oldDoors,int newDoors)=>
        ReferenceEquals(oldWalk,newWalk)&&ReferenceEquals(oldMesh,newMesh)&&oldDoors==newDoors;
}
