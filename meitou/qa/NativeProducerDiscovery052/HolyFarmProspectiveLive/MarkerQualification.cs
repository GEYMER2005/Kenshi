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
    // Native FarmTick: clamped rain addition wetness * WaterRate * input.Rate *
    // TickSeconds * 3, with optional DrawWater only subtracting when Count
    // remains unchanged. This bounded comparison is geometry-only, not a
    // custody quote or same-cut settlement witness.
    internal static bool ProspectiveRainSlot(Discovery.Input before,Discovery.Input after,
        float oldWaterRate,float newWaterRate,float oldTickSeconds,float newTickSeconds,long elapsed)
    {
        if(!ReferenceEquals(before.Identity,after.Identity)||before with{Level=after.Level}!=after||
           before.Item!="1914-gamedata.base"||before.Index!=0||before.Rate<=0||before.Room<1||!before.InFillOrder||!before.Takes||
           !float.IsFinite(before.Level)||!float.IsFinite(after.Level)||before.Level<0||after.Level<before.Level||after.Level>1||
           !float.IsFinite(before.Rate)||!float.IsFinite(oldWaterRate)||oldWaterRate<=0||oldWaterRate!=newWaterRate||
           !float.IsFinite(oldTickSeconds)||oldTickSeconds<=0||oldTickSeconds!=newTickSeconds||elapsed is <0 or >1200)
           return false;
        // Wetness is normalized; use its worst-case upper bound 1, not a
        // sampled weather equality. Tiny fixed allowance covers float rounding
        // near one over up to 1200 additions, not extra whole units.
        double max=3d*oldWaterRate*before.Rate*oldTickSeconds*elapsed+0.00002;
        return (double)after.Level-before.Level<=max;
    }
    internal static bool NativeStill(Vector3 position,Vector3 velocity,bool idle)=>
        idle&&Finite(position)&&Finite(velocity)&&velocity.LengthSquared()<=.01f;
    internal static bool SameStationaryFrame(Vector3 anchor,long previousTick,Vector3 current,long tick)=>
        Finite(anchor)&&Finite(current)&&tick==previousTick+1&&Vector3.DistanceSquared(anchor,current)<=.25f*.25f;
}
