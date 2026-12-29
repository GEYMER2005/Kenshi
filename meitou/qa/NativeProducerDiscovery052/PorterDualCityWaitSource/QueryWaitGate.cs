using System;
namespace LebProducerDiscovery052;
internal static class QueryWaitGate
{
    internal const int TickCap=180, WallMsCap=8000;
    [Flags] internal enum Reject { None=0, Actor=1, Source=2, Destination=4, Walk=8, Nav=16, Mesh=32, Doors=64, Origin=128, Tick=256, Wall=512, Query=1024 }
    internal static Reject Check(bool actor,bool source,bool dest,bool walk,bool nav,bool mesh,bool doors,float drift,long age,double wall,long request,long submitted,long skipped,int pending)
    {
        Reject bits=0;if(!actor)bits|=Reject.Actor;if(!source)bits|=Reject.Source;if(!dest)bits|=Reject.Destination;
        if(!walk)bits|=Reject.Walk;if(!nav)bits|=Reject.Nav;if(!mesh)bits|=Reject.Mesh;if(!doors)bits|=Reject.Doors;
        if(!float.IsFinite(drift)||drift<0||drift>1)bits|=Reject.Origin;
        if(age<1||age>TickCap)bits|=Reject.Tick;
        if(!double.IsFinite(wall)||wall<0||wall>WallMsCap)bits|=Reject.Wall;
        if(request<=0||submitted!=request||skipped!=0||pending is <0 or >1)bits|=Reject.Query;
        return bits;
    }
}
