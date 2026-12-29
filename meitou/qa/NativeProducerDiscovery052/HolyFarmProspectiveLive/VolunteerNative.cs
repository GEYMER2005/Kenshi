using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
using Meitou.Data.World;
using Meitou.Data;
using Meitou.Simulation.Locks;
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
    CharacterId stillCandidate=CharacterId.None;
    Vector3 stillAnchor;
    long stillTick;
    int stillFrames;
    internal bool FastPoll=>!cancelled&&(paths is not null||!stillCandidate.IsNone);
    void ClearStill(){stillCandidate=CharacterId.None;stillFrames=0;}
    Vector3 origin,wellStand,farmStand;
    object? walk;
    object? nativeWorld;
    int doors;
    float originWaterRate,originTickSeconds;
    long sent,request;
    int leg;
    Discovery.Pair? previous;
    long nextLog;
    string? why;

    public void Dispose(){paths?.Dispose();paths=null;}
    internal void Finish(long tick)
    {
        Dispose();
        if(!cancelled)log($"HOLYPROS_ROUTE052_END pass=False tick={tick} reason={why??"candidate-or-path-not-qualified"} readOnly=True");
    }
    internal void Reset(long tick,string reason)
    {
        // Once a path was submitted uncertainty is terminal, no retry.
        ClearStill();
        if(paths is not null){Dispose();cancelled=true;log($"HOLYPROS_ROUTE052_END pass=False tick={tick} reason={reason} readOnly=True");}
    }
    bool cancelled;
    bool Wait(World w,string reason,int count=-1)
    {
        if(why!=reason||w.Tick>=nextLog){why=reason;nextLog=w.Tick+900;log($"HOLYPROS_ROUTE052_WAIT tick={w.Tick} reason={reason} qualifying={count} readOnly=True");}
        if(paths is not null){Reset(w.Tick,reason);return true;}
        if(reason!="natural-stationary-origin-accumulating") ClearStill();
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
    delegate bool AtWork(AiSystem ai,World w,in CharacterHot actor,TownBuilding b);
    static T? BindStatic<T>(string name,Type result) where T:Delegate
    {
        var m=typeof(FixtureRegistry).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic,null,[typeof(GameDatabase),typeof(GameRecord)],null);
        if(m is null||m.DeclaringType!=typeof(FixtureRegistry)||m.ReturnType!=result)return null;
        try{return m.CreateDelegate<T>();}
        catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly Func<GameDatabase,GameRecord,UseNode[]?>? nodes=BindStatic<Func<GameDatabase,GameRecord,UseNode[]?>>("UseNodes",typeof(UseNode[]));
    static readonly Func<GameDatabase,GameRecord,string[]?>? ids=BindStatic<Func<GameDatabase,GameRecord,string[]?>>("UseNodeIds",typeof(string[]));
    static readonly AtWork? contact=Bind<AtWork>("AtWorkplace",typeof(bool),typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(TownBuilding));
    static Func<PathResult,bool>? BindDeadEnd()
    {
        var m=typeof(PathResult).GetProperty("IsDeadEnd",BindingFlags.Instance|BindingFlags.NonPublic)?.GetMethod;
        if(m is null||m.DeclaringType!=typeof(PathResult)||m.ReturnType!=typeof(bool)||m.IsStatic)return null;
        try{return m.CreateDelegate<Func<PathResult,bool>>();}catch(ArgumentException){return null;}catch(MethodAccessException){return null;}
    }
    static readonly Func<PathResult,bool>? deadEnd=BindDeadEnd();
    static MarkerQualification.Qualified? StandMarker(World w,GameDatabase db,AiSystem ai,TownBuilding b,CharacterHot actor,Vector3 from)
    {
        if(marker is null||range is null||nodes is null||ids is null||contact is null||db.Find(b.BuildingId) is not {} record)return null;
        var authored=nodes(db,record)??[];var names=ids(db,record)??[];
        if(authored.Length!=names.Length||authored.Length>64)return null;
        var turn=SimRotation.AroundY(b.Yaw);
        var transformed=authored.Select((n,i)=>new MarkerQualification.Node(i,names[i],b.Position+Vector3.Transform(n.At,turn))).ToArray();
        var raw=marker(ai,w,b,from);float reach=range(ai,b);
        if(!Finite(raw)||w.Walkability.FloorNear(raw.X,raw.Z,raw.Y,8) is not {} floor||!Finite(floor))return null;
        bool stand=w.Walkability.TryStand(floor.X,floor.Z,floor.Y,out float y);
        // Detach one value copy only, never modify an actual native character.
        actor.Position=floor;actor.Velocity=Vector3.Zero;actor.Task=(byte)CharacterTask.Idle;
        return MarkerQualification.Check(new(b.Position,raw,floor,transformed,true,
            Exterior(w,raw),w.Walkability.IsWalkable(raw.X,raw.Z),w.Walkability.IsOnSurface(raw.X,raw.Z,raw.Y),
            Exterior(w,floor),w.Walkability.IsWalkable(floor.X,floor.Z),
            w.Walkability.IsOnSurface(floor.X,floor.Z,floor.Y),stand,MathF.Abs(y-floor.Y),contact(ai,w,in actor,b),reach));
    }
    internal bool Observe(World w,PopulationData p,TownSite t,int owner,TownBuilding well,TownBuilding farm,Discovery.Pair pair)
    {
        if(cancelled)return true;
        if(marker is null||range is null){log("HOLYPROS_ROUTE052_END pass=False reason=exact-native-marker-accessor-unavailable readOnly=True");return true;}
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
        bool NaturallyIdle(CharacterId id)
        {
            if(!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot) is not {} c)return false;
            var hot=w.Characters.Next[slot];
            return c.AmIdle&&MarkerQualification.NativeStill(hot.Position,hot.Velocity,hot.Task==(byte)CharacterTask.Idle);
        }
        var eligible=paths is null?(stillCandidate.IsNone?
            ranked.FirstOrDefault(x=>NaturallyIdle(x.member)):
            ranked.SingleOrDefault(x=>x.member==stillCandidate)):ranked.SingleOrDefault(x=>x.member==chosen);
        if(paths is null&&eligible.s is null)return Wait(w,"no-natural-stationary-eligible-farmer",options.Length);
        if(eligible.s is null||w.Squads.All.Sum(s=>s.Members.Count(m=>m==eligible.member))!=1)return Wait(w,"selected-native-farmer-membership-or-generation-lost",options.Length);
        if(!w.Characters.TryResolveNext(eligible.member,out int i)||w.Characters.Cold(i) is not {} cold)return Wait(w,"actor-generation-lost");
        var at=w.Characters.Next[i].Position;
        if(paths is null)
        {
            if(!NaturallyIdle(eligible.member))return Wait(w,"natural-stationary-origin-lost-before-request");
            if(stillCandidate.IsNone)
            {stillCandidate=eligible.member;stillAnchor=at;stillTick=w.Tick;stillFrames=1;}
            else if(stillCandidate!=eligible.member||!MarkerQualification.SameStationaryFrame(stillAnchor,stillTick,at,w.Tick))
                return Wait(w,"natural-stationary-origin-lost-before-request");
            else{stillFrames++;stillTick=w.Tick;}
            if(stillFrames<3)return Wait(w,"natural-stationary-origin-accumulating",stillFrames);
            log(FormattableString.Invariant($"HOLYPROS_ROUTE052_STILL tick={w.Tick} actor={eligible.member} firstTick={w.Tick-stillFrames+1} count={stillFrames} origin={at} readOnly=True"));
        }
        if(!w.Walkability.IsOnSurface(at.X,at.Z,at.Y)||
           !w.Walkability.TryStand(at.X,at.Z,at.Y,out var floor)||MathF.Abs(floor-at.Y)>1)return Wait(w,"actor-stand-unconfirmed");
        if(NativeNav(w.Walkability) is not {} nav)
            return Wait(w,"exact-unwrapped-native-navigation-unavailable");
        var aq=StandMarker(w,p.Db,ai,well,w.Characters.Next[i],at);
        var bq=aq.HasValue?StandMarker(w,p.Db,ai,farm,w.Characters.Next[i],aq.Value.Point):null;
        if(!aq.HasValue||!bq.HasValue)return Wait(w,"decoded-native-marker-or-floor-refused");
        if(pair.Recipient.Identity is not Meitou.Simulation.Production.Machine crop||crop.Farm is null||crop.Roofed||
           !float.IsFinite(crop.WaterRate)||crop.WaterRate<=0||!float.IsFinite(w.TickSeconds)||w.TickSeconds<=0)
            return Wait(w,"native-rain-progress-bound-unavailable");
        var a=(Vector3?)aq.Value.Point;var b=(Vector3?)bq.Value.Point;
        if(paths is null)
        {
            log(FormattableString.Invariant($"HOLYPROS_MARKER052_ACCEPT tick={w.Tick} actor={eligible.member} site={well.Key} kind={aq.Value.Kind} nodes={aq.Value.Nodes} index={aq.Value.Index?.ToString()??"none"} snap={aq.Value.Snap:R} strictSurface=True detachedContact=True"));
            log(FormattableString.Invariant($"HOLYPROS_MARKER052_ACCEPT tick={w.Tick} actor={eligible.member} site={farm.Key} kind={bq.Value.Kind} nodes={bq.Value.Nodes} index={bq.Value.Index?.ToString()??"none"} snap={bq.Value.Snap:R} strictSurface=True detachedContact=True"));
            chosen=eligible.member;origin=at;ClearStill();wellStand=a.Value;farmStand=b.Value;walk=w.Walkability;nativeWorld=nav.World;doors=nav.Doors.Version;
            previous=pair;sent=w.Tick;originWaterRate=crop.WaterRate;originTickSeconds=w.TickSeconds;
            paths=new PathService(w.Walkability,synchronous:false);
            request=paths.Submit(chosen,PathService.NpcOwner,origin,wellStand,CombatSteering.Radius(cold),WaterCost.Of(cold),cold.RoadPreference);
            log("HOLYPROS_ROUTE052_REQUEST actor="+chosen+" record="+cold.RecordId+" home="+eligible.s.HomeBuilding!.Key+" template="+eligible.s.TemplateId+" qualifying="+options.Length+
                $" wellMarker={wellStand} farmMarker={farmStand} leg=1 readOnly=True");
            return false;
        }
        bool sameTopologySlot=previous is not null&&MarkerQualification.ProspectiveRainSlot(previous.Slot,pair.Slot,
            originWaterRate,crop.WaterRate,originTickSeconds,w.TickSeconds,w.Tick-previous.Tick);
        if(chosen!=eligible.member||Vector3.Distance(origin,at)>1||wellStand!=a.Value||farmStand!=b.Value||
           walk is null||nativeWorld is null||!MarkerQualification.StillNativeStamp(walk,w.Walkability,nativeWorld,nav.World,doors,nav.Doors.Version)||
           previous is null||!ReferenceEquals(previous.Source.Identity,pair.Source.Identity)||
           !ReferenceEquals(previous.Recipient.Identity,pair.Recipient.Identity)||
           !ReferenceEquals(previous.Slot.Identity,pair.Slot.Identity)||previous.Slot.Item!=pair.Slot.Item||
           !sameTopologySlot||previous.Product!=pair.Product||w.Tick-sent>600)
        {
            // Terminal diagnostics only. Retain every original fail-closed
            // predicate and never resubmit a path after any uncertainty.
            var slot=previous?.Slot;
            log("HOLYPROS_ROUTE052_STALE "+System.Text.Json.JsonSerializer.Serialize(new{
                tick=w.Tick,requestTick=sent,elapsed=w.Tick-sent,leg=leg+1,actor=eligible.member.ToString(),
                actorSame=chosen==eligible.member,originDistance=Vector3.Distance(origin,at),
                wellPointSame=wellStand==a.Value,wellPointDistance=Vector3.Distance(wellStand,a.Value),
                farmPointSame=farmStand==b.Value,farmPointDistance=Vector3.Distance(farmStand,b.Value),
                walkSame=ReferenceEquals(walk,w.Walkability),meshWorldSame=ReferenceEquals(nativeWorld,nav.World),
                doorsBefore=doors,doorsNow=nav.Doors.Version,
                sourceSame=previous is not null&&ReferenceEquals(previous.Source.Identity,pair.Source.Identity),
                recipientSame=previous is not null&&ReferenceEquals(previous.Recipient.Identity,pair.Recipient.Identity),
                slotSame=previous is not null&&ReferenceEquals(previous.Slot.Identity,pair.Slot.Identity),
                slotItemSame=slot.HasValue&&slot.Value.Item==pair.Slot.Item,
                slotSnapshotSame=slot.HasValue&&slot.Value==pair.Slot,sameTopologySlot,
                originWaterRate,currentWaterRate=crop.WaterRate,originTickSeconds,currentTickSeconds=w.TickSeconds,
                snapshotBefore=slot.HasValue?new{slot.Value.Index,slot.Value.Item,slot.Value.Rate,slot.Value.Capacity,
                    slot.Value.Count,slot.Value.Stray,slot.Value.Level,slot.Value.Room,slot.Value.InFillOrder,slot.Value.Takes}:null,
                snapshotAfter=new{pair.Slot.Index,pair.Slot.Item,pair.Slot.Rate,pair.Slot.Capacity,
                    pair.Slot.Count,pair.Slot.Stray,pair.Slot.Level,pair.Slot.Room,pair.Slot.InFillOrder,pair.Slot.Takes},
                outputSame=previous is not null&&previous.Product==pair.Product,outputBefore=previous?.Product,
                outputAfter=pair.Product,readOnly=true,resubmit=false}));
            return Wait(w,"native-route-scope-moved-or-stale");
        }

        var answers=paths.Drain();
        if(answers.Count==0)return false;
        if(answers.Count!=1||answers[0].Character!=chosen||answers[0].Id!=request)return Wait(w,"nonexact-path-response");
        var r=answers[0].Path;
        var end=leg==0?wellStand:farmStand;var from=leg==0?origin:wellStand;
        var normalized=new VolunteerGate.Leg(chosen.ToString(),doors,from,end,r.Found&&!r.Unreachable,r.IsProvisional,r.Points);
        if(deadEnd is null||deadEnd(r)||r.Exact<r.Points.Count||!VolunteerGate.Exact(chosen.ToString(),from,end,normalized,doors,q=>Exterior(w,q)&&w.Walkability.IsWalkable(q.X,q.Z)&&w.Walkability.IsOnSurface(q.X,q.Z,q.Y)))return Wait(w,"incomplete-native-exterior-path");
        log($"HOLYPROS_ROUTE052_LEG tick={w.Tick} actor={chosen} leg={leg+1} complete=True exact=True provisional=False walked=False");
        if(leg==0)
        {
            leg=1;sent=w.Tick;
            request=paths.Submit(chosen,PathService.NpcOwner,wellStand,farmStand,CombatSteering.Radius(cold),WaterCost.Of(cold),cold.RoadPreference);
            log("HOLYPROS_ROUTE052_REQUEST leg=2 sameActor="+chosen+" readOnly=True");return false;
        }
        Dispose();log("HOLYPROS_ROUTE052_END pass=True actor="+chosen+" nativeTwoLegPlanOnly=True walked=False pickupAuthorized=False readOnly=True");return true;
    }
}
