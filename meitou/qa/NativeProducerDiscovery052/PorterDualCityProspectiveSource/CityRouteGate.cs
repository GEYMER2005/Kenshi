using System;
using System.Numerics;
using System.Collections.Generic;
namespace LebProducerDiscovery052;
// Explicit separate city QA approach limits. Neither is an actual contact radius.
internal static class CityRouteGate
{
    internal const float EndpointMax=1000, RouteMax=1200;
    internal static bool Exact(ApproachGate.PathCut p,Vector3 start,Vector3 destination,Func<Vector3,bool> safe, out float length)
    {
        length=0;
        if(!ApproachGate.Finite(start)||!ApproachGate.Finite(destination)||!p.Found||p.Unreachable||p.Provisional||p.DeadEnd||
           p.Points.Count is <2 or >128||p.Exact<p.Points.Count||Vector3.Distance(start,destination)>EndpointMax||
           Vector3.Distance(start,p.Points[0])>2||Vector3.Distance(destination,p.Points[^1])>2||!safe(start)||!safe(destination))return false;
        for(int i=0;i<p.Points.Count;i++)
        {
            var n=p.Points[i];if(!ApproachGate.Finite(n)||!safe(n))return false;
            if(i==0)continue;
            var from=p.Points[i-1];float span=Vector3.Distance(from,n);length+=span;
            if(!float.IsFinite(length)||length>RouteMax)return false;
            for(int j=1;j<Math.Ceiling(span/8);j++)if(!safe(Vector3.Lerp(from,n,j*8/span)))return false;
        }
        return length>=10;
    }
}
