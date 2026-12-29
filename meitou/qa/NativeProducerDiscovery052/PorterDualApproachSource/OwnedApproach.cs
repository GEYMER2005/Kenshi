using System;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Navigation;

namespace LebProducerDiscovery052;

// QA-only empty approach. No call to any inventory or production mutation API.
// Exact held native Goal, native complete path, native walking, and donor
// contact are witnessed; recipient path is queried freshly from actual arrival,
// not walked or treated as delivery. All path results are detached certificates.
internal sealed class OwnedApproach(Action<string> log):IDisposable
{
    delegate Vector3 MarkerRead(AiSystem ai,World w,TownBuilding b,Vector3 from);
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? Bind<T>(string name,Type result,params Type[] args) where T:Delegate
    {
        var m=typeof(AiSystem).GetMethod(name,BindingFlags.Instance|BindingFlags.NonPublic,null,args,null);
        if(m is null||m.DeclaringType!=typeof(AiSystem)||m.ReturnType!=result)return null;
        try{return m.CreateDelegate<T>();}
        catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly MarkerRead? marker=Bind<MarkerRead>("WorkMarker",typeof(Vector3),typeof(World),typeof(TownBuilding),typeof(Vector3));
    static readonly AtWork? contact=Bind<AtWork>("AtWorkplace",typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    static Func<PathResult,bool>? BindDeadEnd()
    {
        var getter=typeof(PathResult).GetProperty("IsDeadEnd",BindingFlags.Instance|BindingFlags.NonPublic)?.GetMethod;
        if(getter is null||getter.DeclaringType!=typeof(PathResult)||getter.ReturnType!=typeof(bool)||getter.IsStatic)return null;
        try{return getter.CreateDelegate<Func<PathResult,bool>>();}
        catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly Func<PathResult,bool>? deadEnd=BindDeadEnd();
    static NavmeshWalkability? Nav(IWalkability walk)
    {
        if(walk is NavmeshWalkability direct)return direct;
        var type=walk.GetType();
        if(type.FullName!="Meitou.Simulation.Navigation.NavAdapter"||type.Assembly!=typeof(AiSystem).Assembly)return null;
        var m=type.GetProperty("Navmesh",BindingFlags.Instance|BindingFlags.NonPublic);
        if(m?.PropertyType!=typeof(NavmeshWalkability)||m.SetMethod!=null)return null;
        return m.GetValue(walk) as NavmeshWalkability;
    }
    internal enum Stage { None,AwaitDonor,WalkDonor,AwaitRecipient,Complete,Refused }
    internal Stage State{get;private set;}
    internal string Reason{get;private set;}="not-started";
    PathService? paths;
    CharacterId actor;
    TownBuilding? source,destination;
    IWalkability? walk;
    NavmeshWalkability? nav;
    object? mesh;
    int doors;
    Vector3 origin,target,last,recipientOrigin;
    long sent,request,lastTick;
    int moving;
    public void Dispose(){paths?.Dispose();paths=null;}
    bool Stop(string why){Reason=why;State=Stage.Refused;Dispose();return false;}
    static bool Surface(World w,Vector3 at)
    {
        if(!ApproachGate.Finite(at))return false;
        var z=WorldLayout.ZoneOf(at.X,at.Z);
        return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&
            !w.Walkability.AwaitsMesh(at.X,at.Z)&&string.IsNullOrEmpty(w.Walkability.InteriorNear(at,4))&&
            w.Walkability.IsWalkable(at.X,at.Z)&&w.Walkability.IsOnSurface(at.X,at.Z,at.Y);
    }
    static bool ActualStand(World w,Vector3 p)=>Surface(w,p)&&w.Walkability.TryStand(p.X,p.Z,p.Y,out var y)&&MathF.Abs(y-p.Y)<=1;
    static Vector3? WorkPoint(World w,AiSystem ai,TownBuilding b,CharacterHot actor,Vector3 from)
    {
        if(marker is null||contact is null)return null;
        var raw=marker(ai,w,b,from);
        // Keep the existing dry work-node allowance, never admit an arbitrary center or node-less fallback.
        if(!ApproachGate.Finite(raw)||Vector3.Distance(raw,b.Position)<.01f||
           w.Walkability.FloorNear(raw.X,raw.Z,raw.Y,8) is not {} p||Vector3.Distance(raw,p)>8||
           !ActualStand(w,p)||Vector3.Distance(from,p) is <10 or >500)return null;
        actor.Position=p;actor.Velocity=Vector3.Zero;actor.Task=(byte)CharacterTask.Idle;
        return contact(ai,w,in actor,b)?p:null;
    }
    bool Fresh(World w)=>ReferenceEquals(w.Walkability,walk)&&nav is not null&&ReferenceEquals(Nav(w.Walkability),nav)&&
        ReferenceEquals(nav.World,mesh)&&nav.Doors.Version==doors;
    bool NativePath(World w,Vector3 from,Vector3 to,out bool pending)
    {
        pending=false;
        var answers=paths!.Drain();
        if(answers.Count==0){pending=true;return true;}
        if(answers is not [var answer]||answer.Id!=request||answer.Character!=actor)return false;
        var path=answer.Path;
        return deadEnd is not null&&ApproachGate.Exact(new(path.Found,path.Unreachable,path.IsProvisional,deadEnd(path),path.Exact,path.Points),from,to,p=>Surface(w,p));
    }
    bool Submit(World w,CharacterCold c,Vector3 from,Vector3 to)
    {
        if(paths is null)return false;
        request=paths.Submit(actor,PathService.NpcOwner,from,to,CombatSteering.Radius(c),WaterCost.Of(c),c.RoadPreference);
        sent=w.Tick;return true;
    }
    internal bool Pulse(World w,CharacterId who,int slot,CharacterCold cold,TownBuilding donor,TownBuilding recipient,long expiry)
    {
        if(State is Stage.Complete or Stage.Refused)return State==Stage.Complete;
        if(w.Tick>=expiry||!ModGoals.Holds(w,slot,PorterDualApproach.Goal)||!w.Characters.TryResolveNext(who,out int actual)||actual!=slot||
           w.SystemOf<AiSystem>() is not {} ai||w.SystemOf<LockSystem>() is not {} locks||marker is null||contact is null)return Stop("native-held-scope-or-expiry");
        var at=w.Characters.Next[slot].Position;
        if(State==Stage.None&&Environment.GetEnvironmentVariable("LEB052_PORTERDUAL_APPROACH_DETAIL")=="EXACT-PER-GATE-READ-ONLY")
        {
            var qualified=WorkPoint(w,ai,donor,w.Characters.Next[slot],at);
            var nativeNav=Nav(w.Walkability);
            bool original=ActualStand(w,at)&&w.Characters.Next[slot].Task==(byte)CharacterTask.Idle&&nativeNav is not null&&qualified.HasValue;
            log(ApproachDiagnostics.Describe(w,ai,locks,who,slot,cold,donor,marker(ai,w,donor,at),qualified,nativeNav,original));
            // Diagnostic entrypoint never submits a path and never starts a walk,
            // even if the original route preparation gate would pass.
            return Stop(original?"diagnostic-only-original-gate-qualified":"diagnostic-only-original-gate-refused");
        }
        if(!ActualStand(w,at))return Stop("actual-actor-nav-surface-lost");
        if(State==Stage.None)
        {
            if(w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle||Nav(w.Walkability) is not {} n||
               WorkPoint(w,ai,donor,w.Characters.Next[slot],at) is not {} goal)return Stop("native-donor-marker-or-idle-refused");
            actor=who;source=donor;destination=recipient;origin=last=at;target=goal;walk=w.Walkability;nav=n;mesh=n.World;doors=n.Doors.Version;
            paths=new PathService(w.Walkability,synchronous:false);
            if(!Submit(w,cold,origin,target))return Stop("native-donor-path-submit-refused");
            State=Stage.AwaitDonor;log($"PORTERAPPROACH052_DONOR_REQUEST tick={w.Tick} actor={actor} site={donor.Key} from={origin} to={target}");
            return true;
        }
        if(who!=actor||!ReferenceEquals(source,donor)||!ReferenceEquals(destination,recipient)||!Fresh(w))
            return Stop("exact-actor-site-native-nav-stamp-changed");
        if(State==Stage.AwaitDonor)
        {
            if(w.Tick-sent>30||Vector3.Distance(at,origin)>1||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle||
               !NativePath(w,origin,target,out bool waiting))return Stop("native-donor-path-stale-or-incomplete");
            if(waiting)return true;
            log($"PORTERAPPROACH052_DONOR_PATH tick={w.Tick} actor={actor} site={donor.Key} complete=True exact=True");
            if(!TaskStart.Eligible(w,cold,PorterDualApproach.Goal)||!locks.CanLeave(w,slot,new(target.X,target.Z))||
               !ActualStand(w,target)||TaskStart.Walk(w,slot,target,0,PorterDualApproach.Goal,TaskSource.Goal)!=StartResult.Started)
                return Stop("owned-native-walk-refused");
            State=Stage.WalkDonor;last=at;lastTick=w.Tick;moving=0;
            log($"PORTERAPPROACH052_WALK tick={w.Tick} actor={actor} site={donor.Key} nativeGoal=True empty=True");
            return true;
        }
        if(State==Stage.WalkDonor)
        {
            if(!ApproachGate.ActualMove(last,at,lastTick,w.Tick))return Stop("native-donor-motion-discontinuity");
            if(Vector3.Distance(last,at)>.1f)moving++;
            last=at;lastTick=w.Tick;
            if(TaskStart.OnAiWalk(w.Characters,slot)&&cold.Running is {Source:TaskSource.Goal,Row:PorterDualApproach.Goal})return true;
            var native=w.Characters.Next[slot];
            bool idle=native.Task==(byte)CharacterTask.Idle;
            if(!ApproachGate.Arrived(origin,at,target,moving,idle,ActualStand(w,at),contact(ai,w,in native,donor)))
                return Stop("native-walk-ended-without-exact-donor-contact");
            recipientOrigin=at;
            if(WorkPoint(w,ai,recipient,native,at) is not {} recipientGoal)return Stop("native-recipient-marker-refused-after-donor-contact");
            target=recipientGoal;
            if(!Submit(w,cold,recipientOrigin,target))return Stop("native-recipient-path-submit-refused");
            State=Stage.AwaitRecipient;
            log($"PORTERAPPROACH052_DONOR_ARRIVAL tick={w.Tick} actor={actor} site={donor.Key} movedFrames={moving} from={origin} actual={at} nativeContact=True empty=True");
            return true;
        }
        if(State==Stage.AwaitRecipient)
        {
            if(w.Tick-sent>30||Vector3.Distance(at,recipientOrigin)>1||
               w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle||
               !NativePath(w,recipientOrigin,target,out bool waiting))return Stop("native-recipient-path-stale-or-incomplete");
            if(waiting)return true;
            State=Stage.Complete;Reason="native-donor-contact-recipient-plan-only";Dispose();
            log($"PORTERAPPROACH052_RECIPIENT_PLAN tick={w.Tick} actor={actor} site={recipient.Key} from={recipientOrigin} to={target} complete=True walked=False pickup=False");
            return true;
        }
        return Stop("unknown-phase");
    }
}
