using System.Numerics;
namespace LebNpcFreightCold052;
internal static class CustodyGate
{
    internal static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static float Horizontal(Vector3 a,Vector3 b)=>Vector2.Distance(new(a.X,a.Z),new(b.X,b.Z));
    internal static bool Cut(Vector3 origin,Vector3 previous,Vector3 now,bool idle)=>
        idle&&Finite(origin)&&Finite(previous)&&Finite(now)&&Horizontal(origin,now)>25&&
        Horizontal(origin,previous)>25&&Vector3.Distance(previous,now)<=1;
    internal static bool ColdAnchor(Vector3 disk,Vector3 actual)=>Finite(disk)&&Finite(actual)&&Vector3.Distance(disk,actual)<=3;
}
