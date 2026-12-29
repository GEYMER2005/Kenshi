using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace LebProducerDiscovery052;
internal static class VolunteerGate
{
    internal const string Town="158-rebirth-INGAME", Owner="1084-gamedata.base";
    internal const string Well="43.29:2175-Newwworld-INGAME", Farm="43.29:2299-rebirth-INGAME";
    internal readonly record struct Resident(string Generation,string TownId,string OwnerId,string Home,string HomeOwner,
        string Role,string WorkSite,bool NativeUnassigned,bool AdultFree,bool AliveAble,bool ExclusiveRoster,bool OnExterior);
    internal readonly record struct Marker(string Site,Vector3 Position,bool ExactNativeWorkMarker,bool TrueStand);
    internal sealed record Leg(string Generation,long MeshVersion,Vector3 Start,Vector3 End,
        bool Complete,bool Provisional,IReadOnlyList<Vector3> Points);
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    static bool Near(Vector3 a,Vector3 b)=>Finite(a)&&Finite(b)&&Vector3.Distance(a,b)<=1f;

    // Candidate evidence only. Never claim authority from owner/home or the absence of an assigned job.
    internal static Resident? UniqueVolunteer(IEnumerable<Resident> scope)
    {
        var match=scope.Where(r=>!string.IsNullOrEmpty(r.Generation)&&r.TownId==Town&&r.OwnerId==Owner&&
            !string.IsNullOrEmpty(r.Home)&&r.HomeOwner==Owner&&r.Role=="Civilian"&&r.NativeUnassigned&&
            r.AdultFree&&r.AliveAble&&r.ExclusiveRoster&&r.OnExterior&&r.WorkSite is Well or Farm).Take(2).ToArray();
        return match is [var one]?one:null;
    }

    // Only real native use-node/stand witnesses qualify; a public geometry fallback must never set those fields.
    internal static bool PlanOnly(Resident worker,Vector3 actual,Marker well,Marker farm,Leg approach,Leg carry,
        long meshVersion,Func<Vector3,bool> exterior)
    {
        if(UniqueVolunteer([worker]) is null||well.Site!=Well||farm.Site!=Farm||!well.ExactNativeWorkMarker||!farm.ExactNativeWorkMarker||
           !well.TrueStand||!farm.TrueStand||Near(well.Position,farm.Position))return false;
        return Exact(worker.Generation,actual,well.Position,approach,meshVersion,exterior)&&
               Exact(worker.Generation,well.Position,farm.Position,carry,meshVersion,exterior);
    }

    internal static bool Exact(string generation,Vector3 from,Vector3 to,Leg leg,long version,Func<Vector3,bool> exterior)
    {
        if(leg.Generation!=generation||leg.MeshVersion!=version||!leg.Complete||leg.Provisional||
           !Near(from,leg.Start)||!Near(to,leg.End)||leg.Points.Count is <1 or >192||!Near(leg.Points[^1],to)||
           !Finite(from)||!exterior(from))return false;
        var last=from;float length=0;
        foreach(var p in leg.Points)
        {
            if(!Finite(p)||!exterior(p))return false;
            float span=Vector3.Distance(last,p);
            if(!float.IsFinite(span)||length+span>2200)return false;
            int samples=(int)MathF.Ceiling(span/12);
            for(int j=1;j<samples;j++)if(!exterior(Vector3.Lerp(last,p,(float)j/samples)))return false;
            length+=span;last=p;
        }
        return true;
    }
}
