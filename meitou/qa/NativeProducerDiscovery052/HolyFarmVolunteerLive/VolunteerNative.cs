using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

namespace LebProducerDiscovery052;
internal sealed class VolunteerNative(Action<string> log):IDisposable
{
    // Signatures audited against the installed .52 source. No private setters,
    // fields, task handlers or commands; WorkMarker is a read of native model nodes.
    delegate Vector3 MarkerRead(AiSystem ai,World w,TownBuilding b,Vector3 from);
    delegate float RangeRead(AiSystem ai,TownBuilding b);
    static T? Bind<T>(string name,Type result,params Type[] args) where T:Delegate
    {
        var m=typeof(AiSystem).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic,null,args,null);
        if(m is null||m.DeclaringType!=typeof(AiSystem)||m.ReturnType!=result||m.IsStatic)return null;
        try{return m.CreateDelegate<T>();}
        catch(ArgumentException){return null;}
        catch(MethodAccessException){return null;}
    }
    static readonly MarkerRead? marker=Bind<MarkerRead>("WorkMarker",typeof(Vector3),typeof(World),typeof(TownBuilding),typeof(Vector3));
    static readonly RangeRead? range=Bind<RangeRead>("WorkRangeOf",typeof(float),typeof(TownBuilding));
    static Meitou.Simulation.Navigation.NavmeshWalkability? NativeNav(object walk)
    {
        if(walk is Meitou.Simulation.Navigation.NavmeshWalkability direct)return direct;
        var type=walk.GetType();
        if(type.FullName!="Meitou.Simulation.Navigation.NavAdapter"||type.Assembly!=typeof(AiSystem).Assembly)return null;
        var getter=type.GetProperty("Navmesh",BindingFlags.Instance|BindingFlags.NonPublic);
        if(getter?.PropertyType!=typeof(Meitou.Simulation.Navigation.NavmeshWalkability)||getter.SetMethod is not null)return null;
        return getter.GetValue(walk) as Meitou.Simulation.Navigation.NavmeshWalkability;
    }
    PathService? paths;
    CharacterId chosen;
    Vector3 origin,wellStand,farmStand;
    object? walk;
    object? nativeWorld;
    int doors;
    long sent,request;
    int leg;
    Discovery.Pair? previous;
    long nextLog;
    string? why;
    long nextMarkerLog; CharacterId markerActor;
    public void Dispose(){paths?.Dispose();paths=null;}
    internal void Finish(long tick)
    {
        Dispose();
        if(!cancelled)log($"HOLYVOL_ROUTE052_END pass=False tick={tick} reason={why??"candidate-or-path-not-qualified"} readOnly=True");
    }
    internal void Reset(long tick,string reason)
    {
        // Once a path was submitted uncertainty is terminal, no retry.
        if(paths is not null){Dispose();cancelled=true;log($"HOLYVOL_ROUTE052_END pass=False tick={tick} reason={reason} readOnly=True");}
    }
    bool cancelled;
    bool Wait(World w,string reason,int count=-1)
    {
        if(why!=reason||w.Tick>=nextLog){why=reason;nextLog=w.Tick+900;log($"HOLYVOL_ROUTE052_WAIT tick={w.Tick} reason={reason} qualifying={count} readOnly=True");}
        if(paths is not null){Reset(w.Tick,reason);return true;}
        return false;
    }
    static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    static bool Exterior(World w,Vector3 x)
    {
        if(!Finite(x))return false;
        var zone=WorldLayout.ZoneOf(x.X,x.Z);
        return zone.ToString()=="24.25"&&w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
               w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(x.X,x.Z)&&
               string.IsNullOrEmpty(w.Walkability.InteriorNear(x,1));
    }
    static Vector3? StandMarker(World w,AiSystem ai,TownBuilding b,Vector3 from)
    {
        if(marker is null||range is null)return null;
        var raw=marker(ai,w,b,from);float reach=range(ai,b);
        // Native helper returns exact center when no/rejected use nodes: fail closed.
        // A genuine coincident node also refuses; do not infer marker provenance.
        if(!Finite(raw)||Vector3.Distance(raw,b.Position)<.01f||!float.IsFinite(reach)||reach<=0||
           w.Walkability.FloorNear(raw.X,raw.Z,raw.Y,8) is not {} floor||!Exterior(w,floor)||
           Vector3.Distance(raw,floor)>1||!w.Walkability.IsOnSurface(floor.X,floor.Z,floor.Y)||
           !w.Walkability.TryStand(floor.X,floor.Z,floor.Y,out float y)||MathF.Abs(y-floor.Y)>1)return null;
        return floor;
    }
    internal bool Observe(World w,PopulationData p,TownSite t,int owner,TownBuilding well,TownBuilding farm,Discovery.Pair pair)
    {
        if(cancelled)return true;
        if(marker is null||range is null){log("HOLYVOL_ROUTE052_END pass=False reason=exact-native-marker-accessor-unavailable readOnly=True");return true;}
        if(w.SystemOf<AiSystem>() is not {} ai)return Wait(w,"native-ai-unavailable");
        var options=w.Squads.All.Where(s=>s.Town==t.Index&&s.Faction==owner&&s.TemplateId is ("43928-rebirth.mod" or "43930-rebirth.mod")&&s.Shop is null&&s.Ai?.Contract is null&&s.AssignedWork is null&&
                s.HomeBuilding is {} home&&t.Buildings.Any(b=>ReferenceEquals(b,home))&&p.LevelOwnerOf(home,owner)==owner)
            .SelectMany(s=>s.Members.Select(member=>(s,member)))
            .Where(x=>w.Characters.TryResolveNext(x.member,out int ix)&&w.Characters.IsAlive(x.member)&&
               w.Characters.Cold(ix) is {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,
                   InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false},Ai:{}} c&&
               c.RecordId=="43929-rebirth.mod"&&c.NpcClass.ToString()=="Civilian"&&!c.Operating&&c.Faction==owner&&c.SquadId==x.s.Id&&
               c.OrderQueue.Count==0&&c.Jobs.Count==0&&!c.Guarding&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&
               (c.Ai.WorkPost is null&&c.Ai.WorkBuilding is null||ReferenceEquals(c.Ai.WorkPost,well)||ReferenceEquals(c.Ai.WorkPost,farm)||
                ReferenceEquals(c.Ai.WorkBuilding,well)||ReferenceEquals(c.Ai.WorkBuilding,farm))&&
               Exterior(w,w.Characters.Next[ix].Position))
            .Take(65).ToArray();
        if(options.Length is 0 or >64||options.Select(q=>q.member).Distinct().Count()!=options.Length)return Wait(w,"native-authored-free-farmer-absent-or-ambiguous",options.Length);
        var ranked=options.OrderBy(x=>x.member.ToString(),StringComparer.Ordinal).ToArray();
        var eligible=paths is null?ranked[0]:ranked.SingleOrDefault(x=>x.member==chosen);
        if(eligible.s is null||w.Squads.All.Sum(s=>s.Members.Count(m=>m==eligible.member))!=1)return Wait(w,"selected-native-farmer-membership-or-generation-lost",options.Length);
        if(!w.Characters.TryResolveNext(eligible.member,out int i)||w.Characters.Cold(i) is not {} cold)return Wait(w,"actor-generation-lost");
        var at=w.Characters.Next[i].Position;
        if(!w.Walkability.IsOnSurface(at.X,at.Z,at.Y)||
           !w.Walkability.TryStand(at.X,at.Z,at.Y,out var floor)||MathF.Abs(floor-at.Y)>1)return Wait(w,"actor-stand-unconfirmed");
        if(NativeNav(w.Walkability) is not {} nav)
            return Wait(w,"exact-unwrapped-native-navigation-unavailable");
        var a=StandMarker(w,ai,well,at);
        var b=a.HasValue?StandMarker(w,ai,farm,a.Value):null;
        // Explicit diagnostic switch only. Evaluate both endpoints using the exact
        // typed native read, but retain the original strict gate unchanged.
        if(Environment.GetEnvironmentVariable("LEB052_HOLYVOL_MARKER_DETAIL")=="EXACT-ENDPOINT-READ-ONLY"&&
            (eligible.member!=markerActor||w.Tick>=nextMarkerLog))
        {
            markerActor=eligible.member;nextMarkerLog=w.Tick+900;
            log(MarkerDiagnostics.Describe(w,p.Db,ai,well,eligible.member,i,at,marker(ai,w,well,at),range(ai,well),a,true));
            var farmFrom=a??at;
            log(MarkerDiagnostics.Describe(w,p.Db,ai,farm,eligible.member,i,farmFrom,marker(ai,w,farm,farmFrom),range(ai,farm),b,a.HasValue));
        }
        if(!a.HasValue||!b.HasValue)return Wait(w,"native-marker-center-fallback-or-floor-refused");
        if(paths is null)
        {
            chosen=eligible.member;origin=at;wellStand=a.Value;farmStand=b.Value;walk=w.Walkability;nativeWorld=nav.World;doors=nav.Doors.Version;
            previous=pair;sent=w.Tick;
            paths=new PathService(w.Walkability,synchronous:false);
            request=paths.Submit(chosen,PathService.NpcOwner,origin,wellStand,CombatSteering.Radius(cold),WaterCost.Of(cold),cold.RoadPreference);
            log("HOLYVOL_ROUTE052_REQUEST actor="+chosen+" record="+cold.RecordId+" home="+eligible.s.HomeBuilding!.Key+" template="+eligible.s.TemplateId+" qualifying="+options.Length+
                $" wellMarker={wellStand} farmMarker={farmStand} leg=1 readOnly=True");
            return false;
        }
        if(chosen!=eligible.member||Vector3.Distance(origin,at)>1||wellStand!=a.Value||farmStand!=b.Value||
           !ReferenceEquals(walk,w.Walkability)||!ReferenceEquals(nativeWorld,nav.World)||doors!=nav.Doors.Version||
           previous is null||!ReferenceEquals(previous.Source.Identity,pair.Source.Identity)||
           !ReferenceEquals(previous.Recipient.Identity,pair.Recipient.Identity)||
           !ReferenceEquals(previous.Slot.Identity,pair.Slot.Identity)||previous.Slot.Item!=pair.Slot.Item||
           previous.Slot!=pair.Slot||previous.Product!=pair.Product||w.Tick-sent>600)
            return Wait(w,"native-route-scope-moved-or-stale");
        var answers=paths.Drain();
        if(answers.Count==0)return false;
        if(answers.Count!=1||answers[0].Character!=chosen||answers[0].Id!=request)return Wait(w,"nonexact-path-response");
        var r=answers[0].Path;
        var end=leg==0?wellStand:farmStand;var from=leg==0?origin:wellStand;
        var normalized=new VolunteerGate.Leg(chosen.ToString(),doors,from,end,r.Found&&!r.Unreachable,r.IsProvisional,r.Points);
        if(r.Exact<r.Points.Count||!VolunteerGate.Exact(chosen.ToString(),from,end,normalized,doors,q=>Exterior(w,q)))return Wait(w,"incomplete-native-exterior-path");
        if(leg==0)
        {
            leg=1;sent=w.Tick;
            request=paths.Submit(chosen,PathService.NpcOwner,wellStand,farmStand,CombatSteering.Radius(cold),WaterCost.Of(cold),cold.RoadPreference);
            log("HOLYVOL_ROUTE052_REQUEST leg=2 sameActor="+chosen+" readOnly=True");return false;
        }
        Dispose();log("HOLYVOL_ROUTE052_END pass=True actor="+chosen+" nativeTwoLegPlanOnly=True walked=False pickupAuthorized=False readOnly=True");return true;
    }
}
