#if MEITOU_DRY_QA
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Navigation;
using Meitou.Simulation.Population;

namespace Meitou.Simulation.Production;

public sealed partial class ProductionSystem
{
    // Reserved only in this offline prototype. No FCS/custom goal or registration defines these.
    internal const TaskType DryCarryGoal = (TaskType)37201;
    internal const TaskType DryCarryWalk = (TaskType)37202;
    internal enum DryCarryStep { Waiting, PendingPath, Candidate, Picked, WalkIssued, Travelling, Delivered, Blocked, CustodyUncertain }
    internal readonly record struct DryCarryReport(DryCarryStep Step,string Reason,DryUnitReceipt? Receipt=null);

    // One session per isolated World. Nothing in the regular simulation constructs or advances it.
    internal sealed class DryCarryPlanner(int targetBaseline=0,CharacterId? sameActor=null,bool twoProof=false) : IDisposable
    {
        private DryCarryStep _step;
        private World? _associated;
        private CharacterId _worker=CharacterId.None;
        private bool _empty; private bool _certifiedShortSecond;
        private int _movingFrames;
        private long _born,_requested,_issued,_lastWalkSample;
        private Vector3 _origin,_approach,_lastPosition;
        private IWalkability? _walkability;
        private NavmeshWalkability? _navigation;
        private NavWorld? _mesh;
        private int _doors;
        internal object? StaleTrace { get; private set; }
        private PathService? _forward,_return;
        private long _forwardId,_returnId;
        private PathResult? _forwardResult,_returnResult;
        private ItemInstance? _unit;
        private bool _recertPending;
        private int _recertCount;
        private NavWorld? _initialMesh;
        private NavWorld? _recertMesh;
        private long _recertAt;
        private Vector3 _recertOrigin,_certificateOrigin;

        internal CharacterId BoundActor => _worker;
        internal int WalkFrames => _movingFrames;
        internal CharacterId OfferedActor => _step is DryCarryStep.Candidate or DryCarryStep.Picked or DryCarryStep.WalkIssued or DryCarryStep.Travelling
            ? _worker : CharacterId.None;
        internal DryCarryReport Cancel(string why) => Stop(why);
        internal bool CanStartGoal(World world,CharacterId actor,int slot)
        {
            if(_step!=DryCarryStep.Candidate||actor!=_worker||!ReferenceEquals(world,_associated)||!FreshNavigation(world)||
               world.Tick<_requested||world.Tick-_requested>300||
               !Scope(world,out var cohort,out var donor,out _,out var mine,out var mill)||
               cohort.Who!=actor||cohort.Slot!=slot||mine.Output!.Count!=1||
               mill.Inputs[0].Count!=targetBaseline||mill.Inputs[0].Level!=0||mill.Output!.Count!=0||mill.Operators!=0)
                return false;
            return AtTownWork(world,slot,donor,0)&&MayWalk(world,slot,cohort.Cold,_approach)&&
                Vector3.Distance(world.Characters.Next[slot].Position,_origin)<=1;
        }
        internal DryCarryReport Pulse(World w,ProductionSystem production)
        {
            if(_step is DryCarryStep.Delivered or DryCarryStep.Blocked or DryCarryStep.CustodyUncertain)
                return new(_step,"terminal-no-retry");
            if(w.Characters.Phase!=TablePhase.Commit)return new(_step,"not-serial-commit");
            if(_associated is null){_associated=w;_born=w.Tick;}
            if(!ReferenceEquals(_associated,w)||w.Tick<_born||w.Tick-_born>18000)
                return Stop("world-or-time-bound");
            if(!Scope(w,out var cohort,out var donor,out var target,out var mine,out var mill))
                return _step==DryCarryStep.Waiting?new(_step,"exact-native-scope-not-ready"):Stop("scope-changed");
            var (who,slot,cold,inventory)=cohort;
            if(sameActor is {} required&&required!=who||_worker!=CharacterId.None&&_worker!=who)return Stop("native-actor-replaced");
            var output=mine.Output!;
            var input=mill.Inputs[0];
            var position=w.Characters.Next[slot].Position;
            if(input.Count!=targetBaseline||input.Level!=0||input.StrayCount!=0||mill.Output!.Count!=0||mill.Operators!=0||
               twoProof&&(mill.Output.Progress!=0||input.Rate!=2||_unit is not null&&output.Count!=0))
                return Stop("virgin-refinery-changed");
            if(_step==DryCarryStep.Waiting)
            {
                if(output.Count==0)
                {
                    _empty=true;_worker=who;
                    return new(_step,"observed-virgin-source");
                }
                // Keep the exact existing gate. Report only changes in reject bits and zero/one/many.
                var nav=NativeNav(w.Walkability);
                int reject=QuarryEvidenceBits(_empty,output.Count,mine.Operators,
                    cold.Ai?.WorkOperate?.Key==DryQaDonor,cold.Ai?.Step==TaskType.OperateMachinery,
                    cold.Operating,AtTownWork(w,slot,donor,0),nav is not null);
                if(reject!=0||nav is null)
                    return new(_step,FormattableString.Invariant(
                        $"await-exact-empty-to-one-native-quarry-worker;reject={reject:X2};stockBand={Math.Clamp(output.Count,0,2)};task={(CharacterTask)w.Characters.Next[slot].Task};walk={w.Walkability.GetType().Name}"));
                if(!DrySurface(w,position)||inventory.Searched(carriedBags:false).Any(i=>i.Record==DryQaRaw)||
                   w.SystemOf<AiSystem>() is not {} nativeAi)
                    return Stop("no-strict-outdoor-contact-candidates");
                // The native work marker, not the obstructed building center, defines the approach.
                var marker=nativeAi.WorkMarker(w,target,position);
                Vector3? floor=Finite(marker)?nav.FloorNear(marker.X,marker.Z,marker.Y,8):null;
                bool surface=floor is {} f&&DrySurface(w,f),contact=floor is {} c&&ProspectiveContact(w,slot,nativeAi,target,c);
                var snap=Range(marker,floor);var travel=Range(position,floor);
                // The second adjacent receipt uses the same previously qualified actor, but its
                // native quarry operation point can move slightly. Do not select another marker;
                // only reconcile the fixture's 100-unit prospective minimum with the unchanged
                // actual 95-unit walking-displacement fence. All other native gates stay exact.
                bool shortSecond=SecondLotSpacing(twoProof,targetBaseline,sameActor,who,_worker)&&marker!=target.Position&&travel is >=95 and <100;
                bool valid=floor is {} g&&ValidWorkApproach(position,marker,g,surface,contact,shortSecond);
                if(!valid||shortSecond)
                    StaleTrace=new{kind=valid?"strict-native-marker-qualified-short-second":"strict-native-marker-reject",targetBaseline,twoProof,
                        origin=Point(position),nativeMarker=Point(marker),markerFloor=Point(floor),markerFinite=Finite(marker),floorFound=floor.HasValue,
                        floorSurface=surface,prospectiveContact=contact,snap,travel,originalSpacing=travel is >=100 and <=280,
                        shortSecond,notCenter=marker!=target.Position};
                if(!valid||floor is not {} goal)return Stop("no-strict-native-marker-approach");
                _certifiedShortSecond=shortSecond;
                _origin=position;_certificateOrigin=position;_approach=goal;_walkability=w.Walkability;_navigation=nav;_mesh=nav.World;_initialMesh=_mesh;_doors=nav.Doors.Version;_requested=w.Tick;
                _forward=new(w.Walkability,synchronous:false);_return=new(w.Walkability,synchronous:false);
                float radius=CombatSteering.Radius(cold);
                _forwardId=_forward.Submit(who,PathService.NpcOwner,position,goal,radius,WaterCost.Of(cold),cold.RoadPreference);
                _returnId=_return.Submit(who,PathService.NpcOwner,goal,position,radius,WaterCost.Of(cold),cold.RoadPreference);
                _step=DryCarryStep.PendingPath;
                return new(_step,"independent-native-path-services-only");
            }
            if(twoProof&&(_recertPending||!FreshNavigation(w))&&_step is DryCarryStep.WalkIssued or DryCarryStep.Travelling)
                return RecertifyCarried(w,production,who,slot,cold,inventory,position,target);
            if(!FreshNavigation(w)||(_step is DryCarryStep.PendingPath or DryCarryStep.Candidate or DryCarryStep.Picked&&
               (w.Tick<_requested||w.Tick-_requested>300||Vector3.Distance(position,_origin)>1)))
            {
                StaleTrace=new{wrapper=ReferenceEquals(w.Walkability,_walkability),
                    nav=_navigation is {} n&&ReferenceEquals(NativeNav(w.Walkability),n),
                    mesh=_navigation is {} m&&ReferenceEquals(m.World,_mesh),
                    doors=_navigation?.Doors.Version==_doors,doorVersion=_navigation?.Doors.Version,
                    expectedDoorVersion=_doors,elapsed=w.Tick-_requested,
                    timeInvalid=w.Tick<_requested||w.Tick-_requested>300,
                    originDistance=Range(position,_origin),originMoved=Vector3.Distance(position,_origin)>1,
                    certifiedOrigin=Point(_origin),position=Point(position)};
                return Stop("path-stamp-time-or-origin-drift");
            }

            if(_step==DryCarryStep.PendingPath)
            {
                if(!Collect(_forward!,_forwardId,who,ref _forwardResult)||!Collect(_return!,_returnId,who,ref _returnResult))
                    return Stop("unexpected-path-answer");
                if(_forwardResult is null||_returnResult is null)return new(_step,"await-path-certificate");
                if(!ExactDryRoute(_forwardResult,_origin,_approach,p=>DrySurface(w,p),_certifiedShortSecond)||
                   !ExactDryRoute(_returnResult,_approach,_origin,p=>DrySurface(w,p),_certifiedShortSecond))
                    return Stop("incomplete-or-nonlocal-outdoor-path");
                _step=DryCarryStep.Candidate;
                return new(_step,"two-exact-native-paths-no-action");
            }

            // The actor must independently win and still hold the authored mod goal. Goal 189 never qualifies.
            if(!ModGoals.Holds(w,slot,DryCarryGoal))
                return _step==DryCarryStep.Candidate?new(_step,"await-dedicated-owned-goal"):Stop("goal-lost");
            if(_step==DryCarryStep.Candidate)
            {
                if(!NativeQuarryReleased(cold.Ai,mine.Operators))
                    return new(_step,"await-native-quarry-release");
                if(output.Count!=1||!AtTownWork(w,slot,donor,0)||!MayWalk(w,slot,cold,_approach)||
                   inventory.Searched(carriedBags:false).Any(i=>i.Record==DryQaRaw))return Stop("pickup-precondition-changed");
                var ask=new DryUnitAsk(DryUnitLeg.Take,who,new(w.Tick,w.Machines.Version,output.Count,0,input.Count),null);
                var receipt=production.TryTransferUnit(w,ask);
                if(receipt.Reason!=DryUnitReason.Committed||receipt.Token is not {} token)
                    return Stop("native-pickup-refused");
                _unit=token;_step=DryCarryStep.Picked;
                return new(_step,"native-pickup-receipt",receipt);
            }
            if(_unit is null||inventory.Items.Where(i=>i.Record==DryQaRaw).ToArray() is not [var held]||
               !ReferenceEquals(held,_unit)||held.Quantity!=1||held.Section!="main")
                return Stop("same-native-unit-not-in-custody");
            if(_step==DryCarryStep.Picked)
            {
                if(!AtTownWork(w,slot,donor,0)||!MayWalk(w,slot,cold,_approach)||w.Characters.Next[slot].Task!=(byte)CharacterTask.Idle)
                    return Stop("source-contact-or-idle-lost-before-walk");
                _issued=_lastWalkSample=w.Tick;_lastPosition=position;
                var start=DryQaCarryHost.StartHeldWalk(w,slot,_approach);
                if(start!=StartResult.Started)return Stop("native-walk-refused:"+start);
                _step=DryCarryStep.WalkIssued;
                return new(_step,"one-native-walk-accepted-not-arrival");
            }
            if(w.Tick<=_issued||w.Tick-_issued>900)return Stop("walk-time-bound");
            if(w.Tick<=_lastWalkSample||w.Tick-_lastWalkSample>6||!DrySurface(w,position)||
               Vector3.Distance(position,_lastPosition)>12*(w.Tick-_lastWalkSample))
                return Stop("unwitnessed-or-discontinuous-walk");
            float advanced=Vector3.Distance(position,_lastPosition);
            _lastPosition=position;_lastWalkSample=w.Tick;
            if(TaskStart.OnAiWalk(w.Characters,slot)&&cold.Running is {Row:DryCarryWalk,Source:TaskSource.Goal})
            {
                if(advanced>.1f)_movingFrames++;
                _step=DryCarryStep.Travelling;
                return new(_step,"native-travel-no-deposit");
            }
            if(_movingFrames<2||Vector3.Distance(position,_origin)<95||Vector3.Distance(position,_approach)>4||
               !DrySurface(w,position)||!AtTownWork(w,slot,target,0))return Stop("walk-ended-without-native-arrival");
            var put=new DryUnitAsk(DryUnitLeg.Put,who,new(w.Tick,w.Machines.Version,output.Count,1,input.Count),_unit);
            var delivered=production.TryTransferUnit(w,put);
            if(delivered.Reason!=DryUnitReason.Committed)return Stop("native-deposit-refused");
            _step=DryCarryStep.Delivered;_unit=null;
            return new(_step,"native-deposit-receipt-not-refinery-production",delivered);
        }

        private DryCarryReport RecertifyCarried(World w,ProductionSystem production,CharacterId actor,int slot,
            CharacterCold cold,Inventory inventory,Vector3 position,TownBuilding target)
        {
            // Same carrier, actual token and original native Walk; no replacement movement or inventory change.
            if(!ModGoals.Holds(w,slot,DryCarryGoal)||!TaskStart.OnAiWalk(w.Characters,slot)||
               cold.Running is not {Row:DryCarryWalk,Source:TaskSource.Goal}||
               _unit is null||production._dryQaPending is not {} pending||
               !ReferenceEquals(w,pending.World)||pending.Worker!=actor||!ReferenceEquals(pending.Item,_unit)||
               inventory.Items.Where(i=>i.Record==DryQaRaw).ToArray() is not [var held]||
               !ReferenceEquals(held,_unit)||held.Quantity!=1||held.Section!="main"||!DryPlain(held)||
               !ReferenceEquals(w.Walkability,_walkability)||_navigation is not {} nav||
               !ReferenceEquals(NativeNav(w.Walkability),nav)||nav.Doors.Version!=_doors||
               !DrySurface(w,position)||!DrySurface(w,_approach)||
               w.SystemOf<AiSystem>() is not {} nativeAi||!ProspectiveContact(w,slot,nativeAi,target,_approach)||
               w.Tick<=_issued||w.Tick-_issued>900||w.Tick<=_lastWalkSample||w.Tick-_lastWalkSample>6||
               Vector3.Distance(position,_lastPosition)>12*(w.Tick-_lastWalkSample))
                return Stop("recertification-native-custody-or-walk-refused");
            if(Vector3.Distance(position,_lastPosition)>.1f)_movingFrames++;
            _lastPosition=position;_lastWalkSample=w.Tick;

            if(!_recertPending)
            {
                var currentMesh=nav.World;
                // A native immutable snapshot can change solely because a distant zone leaves.
                // Preserve both exact positively certified routes only if their single local zone mesh
                // and native stamp (which includes all four neighbours and border links) did not change.
                _recertAt=w.Tick;_recertOrigin=position;
                StaleTrace=MeshTrace("recertification-generation-admission",w,currentMesh,position);
                if(LocalStampCompiled&&MayRecertifyGeneration(_recertCount,_initialMesh,_mesh,currentMesh,_forward is not null&&_return is not null)&&
                   _mesh is {} oldMesh&&_forwardResult is {} forward&&_returnResult is {} reverse&&
                   ExactDryRoute(forward,_certificateOrigin,_approach,p=>DrySurface(w,p),_certifiedShortSecond)&&ExactDryRoute(reverse,_approach,_certificateOrigin,p=>DrySurface(w,p),_certifiedShortSecond)&&
                   SameNativeSingleZone(oldMesh,currentMesh,position,[_certificateOrigin,_approach], [forward,reverse])&&
                   NativeHeldSuffix(w,slot,cold,position,_approach,p=>DrySurface(w,p)))
                {
                    _recertCount++;
                    StaleTrace=MeshTrace("recertification-local-native-stamp-certified",w,currentMesh,position);
                    _mesh=currentMesh;
                    return new(_step,"carried-recertification-same-local-native-stamp-no-action");
                }
                if(!MayRecertifyGeneration(_recertCount,_initialMesh,_mesh,currentMesh,_forward is not null&&_return is not null))
                    return Stop("recertification-generation-refused");
                _recertCount++;_recertPending=true;_recertMesh=currentMesh;_recertAt=w.Tick;_recertOrigin=position;
                _forwardResult=_returnResult=null;
                float radius=CombatSteering.Radius(cold);
                _forwardId=_forward!.Submit(actor,PathService.NpcOwner,position,_approach,radius,WaterCost.Of(cold),cold.RoadPreference);
                _returnId=_return!.Submit(actor,PathService.NpcOwner,_approach,position,radius,WaterCost.Of(cold),cold.RoadPreference);
                _step=DryCarryStep.Travelling;
                return new(_step,"carried-recertification-two-native-paths-pending-no-action");
            }

            if(!RecertificationCutFresh(ReferenceEquals(nav.World,_recertMesh),w.Tick-_recertAt,Vector3.Distance(position,_recertOrigin)))
            {
                StaleTrace=MeshTrace("recertification-pending-cut-stale",w,nav.World,position);
                return Stop("recertification-new-mesh-or-current-origin-drift");
            }
            if(!Collect(_forward!,_forwardId,actor,ref _forwardResult)||!Collect(_return!,_returnId,actor,ref _returnResult))
                return Stop("recertification-unexpected-native-path-answer");
            if(_forwardResult is null||_returnResult is null)return new(_step,"carried-recertification-await-path-no-action");
            if(!ExactDryRoute(_forwardResult,_recertOrigin,_approach,p=>DrySurface(w,p))||
               !ExactDryRoute(_returnResult,_approach,_recertOrigin,p=>DrySurface(w,p)))
            {
                StaleTrace=new{kind="recertification-route",generation=MeshTrace("route",w,nav.World,position),elapsed=w.Tick-_recertAt,originMoved=Range(position,_recertOrigin),
                    rawOrigin=Point(_recertOrigin),actualPosition=Point(position),certifiedApproach=Point(_approach),
                    forward=AuditRoute(_forwardResult,_recertOrigin,_approach,p=>DrySurface(w,p)),
                    reverse=AuditRoute(_returnResult,_approach,_recertOrigin,p=>DrySurface(w,p))};
                return Stop("recertification-incomplete-or-nonlocal-outdoor-path");
            }
            // Only replace the mesh certificate after both paths and this tick's live custody/goal/surface pass.
            StaleTrace=MeshTrace("recertification-certified",w,nav.World,position);
            _mesh=_recertMesh;_certificateOrigin=_recertOrigin;_recertPending=false;
            return new(_step,"carried-recertification-two-native-paths-certified-no-action");
        }
#if MEITOU_DRY_LOCAL_STAMP_QA
        internal const bool LocalStampCompiled=true;
#else
        internal const bool LocalStampCompiled=false;
#endif
        internal static bool SameNativeSingleZone(NavWorld oldMesh,NavWorld newMesh,Vector3 position,Vector3[] goals,PathResult[] paths)
        {
            if(!Finite(position)||ReferenceEquals(oldMesh,newMesh)||paths.Length<2||goals.Length<2)return false;
            var zone=WorldLayout.ZoneOf(position.X,position.Z);
            // zone rectangles are convex in XZ; all consecutive endpoint pairs remain inside the same zone.
            bool Local(Vector3 p)=>Finite(p)&&WorldLayout.ZoneOf(p.X,p.Z)==zone;
            long stamp=oldMesh.StampOf(zone);
            return stamp>0&&newMesh.StampOf(zone)==stamp&&oldMesh.Find(zone) is {} mesh&&ReferenceEquals(newMesh.Find(zone),mesh)&&
                goals.All(Local)&&paths.All(path=>path.Found&&!path.Unreachable&&!path.IsProvisional&&!path.IsDeadEnd&&path.Points.Count is >=2 and <=128&&path.Points.All(Local));
        }
        internal static bool ExactNativeSuffix(Vector3 position,Vector3 approach,Vector3[] path,int cursor,int exact,Vector2 recordedGoal,Vector2 rowGoal,bool hasPath,Func<Vector3,bool> safe,Func<Vector3,Vector3,bool> clear)
        {
            if(!hasPath||exact!=int.MaxValue||cursor<0||cursor>=path.Length||path.Length-cursor>128||!Finite(position)||!Finite(approach)||recordedGoal!=rowGoal||rowGoal!=new Vector2(approach.X,approach.Z)||Vector3.Distance(path[^1],approach)>2)return false;
            var zone=WorldLayout.ZoneOf(position.X,position.Z);bool Local(Vector3 p)=>Finite(p)&&WorldLayout.ZoneOf(p.X,p.Z)==zone&&safe(p);
            if(!Local(position)||!Local(approach))return false;
            var prev=position;float length=0;
            for(int i=cursor;i<path.Length;i++)
            {
                var point=path[i];if(!Local(point)||!clear(prev,point))return false;
                float leg=Vector3.Distance(prev,point);length+=leg;if(!float.IsFinite(length)||length>600)return false;
                for(int j=1;j<Math.Ceiling(leg/8);j++)if(!Local(Vector3.Lerp(prev,point,(float)(j*8/leg))))return false;
                prev=point;
            }
            return length>=MathF.Max(0,Vector3.Distance(position,approach)-2);
        }
        internal static bool NativeHeldSuffix(World w,int slot,CharacterCold cold,Vector3 position,Vector3 approach,Func<Vector3,bool> safe)
        {
            var row=w.Characters.Next[slot];
            // Native movement records the actual accepted full path, cursor and XZ goal; no fabricated path or reissue.
            return ExactNativeSuffix(position,approach,cold.Path,row.PathCursor,cold.PathExact,cold.PathGoal,row.Goal,
                (row.Flags&(ushort)MoveFlags.HasPath)!=0,safe,(a,b)=>w.Walkability.LineOfSight(a,b));
        }
        // Two replacements at most. A previously certified object cannot be admitted again.
        internal static bool MayRecertifyGeneration(int count,object? initial,object? certified,object? current,bool services)=>
            count is >=0 and <2&&initial is not null&&certified is not null&&current is not null&&services&&
            !ReferenceEquals(current,initial)&&!ReferenceEquals(current,certified)&&
            (count==0?ReferenceEquals(initial,certified):!ReferenceEquals(initial,certified));
        private object MeshTrace(string kind,World w,NavWorld current,Vector3 position)
        {
            var here=WorldLayout.ZoneOf(position.X,position.Z);
            var goal=WorldLayout.ZoneOf(_approach.X,_approach.Z);
            return new{kind,count=_recertCount,pending=_recertPending,elapsed=w.Tick-_recertAt,
                sameInitial=ReferenceEquals(current,_initialMesh),sameCertified=ReferenceEquals(current,_mesh),
                samePending=ReferenceEquals(current,_recertMesh),currentZones=current.ZoneCount,certifiedZones=_mesh?.ZoneCount,
                currentHereStamp=current.StampOf(here),certifiedHereStamp=_mesh?.StampOf(here),
                currentGoalStamp=current.StampOf(goal),certifiedGoalStamp=_mesh?.StampOf(goal),
                here=here.ToString(),goal=goal.ToString(),services=_forward is not null&&_return is not null,
                currentOriginDistance=Range(position,_recertOrigin),destinationDistance=Range(position,_approach),
                actualPosition=Point(position),certifiedApproach=Point(_approach),walkAge=w.Tick-_issued,
                doors=_navigation?.Doors.Version,expectedDoors=_doors};
        }
        internal static bool RecertificationCutFresh(bool sameMesh,long elapsed,float currentOriginDistance)=>
            sameMesh&&elapsed is >=1 and <=30&&float.IsFinite(currentOriginDistance)&&currentOriginDistance is >=0 and <=1;

        // Bit order is a telemetry contract; zero means precisely the prior conjunction.
        internal static int QuarryEvidenceBits(bool empty,int stock,int operators,bool post,bool row,bool operating,bool contact,bool nav)=>
            (empty?0:1)|(stock==1?0:2)|(operators==1?0:4)|(post?0:8)|(row?0:16)|
            (operating?0:32)|(contact?0:64)|(nav?0:128);

        internal static bool NativeQuarryReleased(AiMind? mind,int operators)=>
            mind is {Behaviour:AiBehaviour.Duty,WorkActive:false}&&operators==0;
        private static bool MayWalk(World world,int slot,CharacterCold c,Vector3 approach)=>
            TaskStart.Eligible(world,c,DryCarryWalk)&&
            world.SystemOf<LockSystem>() is { } locks&&locks.CanLeave(world,slot,new(approach.X,approach.Z))&&
            DrySurface(world,approach);
        internal static NavmeshWalkability? NativeNav(IWalkability walk)=>walk switch
        {
            NavAdapter adapter=>adapter.Navmesh,
            NavmeshWalkability native=>native,
            _=>null
        };
        internal static bool NativeNavIsFresh(IWalkability current,IWalkability? captured,NavmeshWalkability? nav,NavWorld? mesh,int doors)=>
            ReferenceEquals(current,captured)&&nav is not null&&ReferenceEquals(NativeNav(current),nav)&&
            ReferenceEquals(nav.World,mesh)&&nav.Doors.Version==doors;
        private bool FreshNavigation(World w)=>NativeNavIsFresh(w.Walkability,_walkability,_navigation,_mesh,_doors);
        private static bool Collect(PathService service,long id,CharacterId who,ref PathResult? output)
        {
            var results=service.Drain();
            if(results.Count==0)return true;
            if(output is not null||results is not [var answer]||answer.Id!=id||answer.Character!=who)return false;
            output=answer.Path;return true;
        }
        private DryCarryReport Stop(string why)
        {
            _step=_unit is null?DryCarryStep.Blocked:DryCarryStep.CustodyUncertain;
            return new(_step,why);
        }
        // This may join worker threads. The isolated host owns disposal outside any tick.
        public void Dispose(){_forward?.Dispose();_return?.Dispose();}

        internal sealed record RouteAudit(bool Found,bool Unreachable,bool Provisional,bool DeadEnd,int Points,int Exact,
            float? Length,float? Straight,float? StartResidual,float? EndResidual,object? First,object? Last,
            string? SurfaceReject,object? SurfacePoint,bool WholeLengthBelow100,bool RemainingLengthCouldQualify);
        // Diagnostics only. The existing full-route predicate is not changed.
        internal static RouteAudit AuditRoute(PathResult path,Vector3 from,Vector3 to,Func<Vector3,bool> safe)
        {
            float length=0;string? reject=null;Vector3? bad=null;
            for(int i=0;i<Math.Min(path.Points.Count,129);i++)
            {
                var point=path.Points[i];
                if(reject is null&&(!Finite(point)||!safe(point))){reject="vertex:"+i;bad=point;}
                if(i==0)continue;
                var prev=path.Points[i-1];float leg=Vector3.Distance(prev,point);length+=leg;
                if(reject is null&&float.IsFinite(leg)&&leg<=600)
                    for(int j=1;j<Math.Ceiling(leg/8);j++)
                    {
                        var probe=Vector3.Lerp(prev,point,(float)(j*8/leg));
                        if(safe(probe))continue;
                        reject="segment:"+i+":"+j;bad=probe;break;
                    }
            }
            float? total=float.IsFinite(length)&&path.Points.Count<=128?length:null;
            Vector3? first=path.Points.Count>0?path.Points[0]:null,last=path.Points.Count>0?path.Points[^1]:null;
            float? straight=Range(from,to),start=Range(from,first),end=Range(to,last);
            // Counterfactual only: consumed route length is already witnessed by the original walk;
            // two endpoint residuals <=2 account for at most four units of a shorter remainder.
            bool remainder=path.Found&&!path.Unreachable&&!path.IsProvisional&&!path.IsDeadEnd&&path.Points.Count is >=2 and <=128&&
                start is <=2&&end is <=2&&reject is null&&total is >=0 and <=600&&straight.HasValue&&
                total.Value>=MathF.Max(0,straight.Value-4);
            return new(path.Found,path.Unreachable,path.IsProvisional,path.IsDeadEnd,path.Points.Count,path.Exact,total,straight,
                start,end,Point(first),Point(last),reject,Point(bad),total is <100,remainder);
        }

        internal static bool ExactDryRoute(PathResult path,Vector3 from,Vector3 to,Func<Vector3,bool> safe,bool shortSecond=false)
        {
            if(!path.Found||path.Unreachable||path.IsProvisional||path.IsDeadEnd||path.Points.Count is <2 or >128)return false;
            if(!Finite(from)||!Finite(to)||Vector3.Distance(path.Points[0],from)>2||Vector3.Distance(path.Points[^1],to)>2)return false;
            float length=0;
            for(int i=0;i<path.Points.Count;i++)
            {
                var point=path.Points[i];
                if(!Finite(point)||!safe(point))return false;
                if(i==0)continue;
                var prev=path.Points[i-1];
                var leg=Vector3.Distance(prev,point);length+=leg;
                if(!float.IsFinite(length)||length>600)return false;
                for(int j=1;j<Math.Ceiling(leg/8);j++)
                    if(!safe(Vector3.Lerp(prev,point,(float)(j*8/leg))))return false;
            }
            return length>=(shortSecond?MathF.Max(95,Vector3.Distance(from,to)-4):100);
        }
        internal static bool SecondLotSpacing(bool two,int baseline,CharacterId? prior,CharacterId who,CharacterId observed)=>
            two&&baseline==1&&prior is {} expected&&expected==who&&who!=CharacterId.None&&observed==who;

        internal static bool ValidWorkApproach(Vector3 origin,Vector3 marker,Vector3 goal,bool surface,bool contact,bool shortSecond=false)=>
            Finite(origin)&&Finite(marker)&&Finite(goal)&&surface&&contact&&
            Vector3.Distance(marker,goal)<=8&&Vector3.Distance(origin,goal)>=(shortSecond?95:100)&&Vector3.Distance(origin,goal)<=280;

        private static bool ProspectiveContact(World w,int slot,AiSystem ai,TownBuilding target,Vector3 goal)
        {
            if(!Finite(goal))return false;
            var sample=w.Characters.Next[slot];
            sample.Position=goal;sample.Velocity=Vector3.Zero;sample.Task=(byte)CharacterTask.Idle;
            return ai.AtWorkplace(w,in sample,target);
        }

        internal static int GeometryBits(bool origin,bool bagEmpty,bool floorFound,bool floorSurface,bool snap,bool distance)=>
            (origin?0:1)|(bagEmpty?0:2)|(floorFound?0:4)|(floorFound&&!floorSurface?8:0)|
            (floorFound&&!snap?16:0)|(floorFound&&!distance?32:0);

        private static object? Point(Vector3? v)=>v is {} p&&Finite(p)?new{p.X,p.Y,p.Z}:null;
        private static float? Range(Vector3 a,Vector3? b)=>
            b is {} point&&Vector3.Distance(a,point) is var length&&float.IsFinite(length)?length:null;
        internal static object DiagnoseGeometry(World w,int slot,TownBuilding target,bool bagEmpty)
        {
            var native=w.Characters.Next[slot];
            var origin=native.Position;
            var center=target.Position;
            var nav=NativeNav(w.Walkability);
            Vector3? floor=Finite(center)?nav?.FloorNear(center.X,center.Z,center.Y,8):null;
            bool originSurface=DrySurface(w,origin);
            bool floorSurface=floor is {} point&&DrySurface(w,point);
            float? snap=Range(center,floor),distance=Range(origin,floor);
            var ai=w.SystemOf<AiSystem>();
            Vector3? marker=Finite(origin)&&ai is not null?ai.WorkMarker(w,target,origin):null;
            Vector3? markerFloor=marker is {} mark&&Finite(mark)?nav?.FloorNear(mark.X,mark.Z,mark.Y,8):null;
            bool? Contact(Vector3? q)
            {
                if(q is not {} p||!Finite(p)||ai is null)return null;
                // Prospective stopped candidate, not an actual arrival or movement.
                return ProspectiveContact(w,slot,ai,target,p);
            }
            return new{reject=GeometryBits(originSurface,bagEmpty,floor.HasValue,floorSurface,snap is <=8,distance is >=100 and <=280),
                origin=Point(origin),targetCenter=Point(center),floor=Point(floor),originSurface,bagEmpty,floorSurface,
                snap,travel=distance,floorContact=Contact(floor),
                workerInterior=Finite(origin)?w.Walkability.InteriorNear(origin,4):null,
                floorInterior=floor is {} f&&Finite(f)?w.Walkability.InteriorNear(f,4):null,
                marker=Point(marker),markerSurface=marker is {} m&&DrySurface(w,m),markerContact=Contact(marker),
                markerFloor=Point(markerFloor),markerFloorSurface=markerFloor is {} mf&&DrySurface(w,mf),
                markerFloorContact=Contact(markerFloor),markerTravel=Range(origin,marker),markerFloorTravel=Range(origin,markerFloor)};
        }

        private static bool Finite(Vector3 q)=>float.IsFinite(q.X)&&float.IsFinite(q.Y)&&float.IsFinite(q.Z);
        private static bool DrySurface(World w,Vector3 q)
        {
            if(!Finite(q))return false;
            var z=WorldLayout.ZoneOf(q.X,q.Z);
            return z.ToString()=="44.11"&&w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&
                !w.Walkability.AwaitsMesh(q.X,q.Z)&&w.Walkability.InteriorNear(q,4) is null&&w.Walkability.IsOnSurface(q.X,q.Z,q.Y);
        }
        // Exact fixture initially has one voluntary adult. A second operator identity needs a separately authored fixture.
        internal static bool ObserveExactRefinery(World w,ProductionSystem production,out CharacterId actor,out int count,out float level,
            out float progress,out int output,out bool operates)
        {
            actor=CharacterId.None;count=output=0;level=progress=0;operates=false;
            if(!Scope(w,out var cohort,out _,out var target,out _,out var mill)||
               mill.Inputs[0].Rate!=2||mill.Inputs[0].StrayCount!=0)return false;
            var (who,slot,cold,_)=cohort;
            actor=who;count=mill.Inputs[0].Count;level=mill.Inputs[0].Level;
            progress=mill.Output!.Progress;output=mill.Output.Count;
            operates=mill.Operators==1&&w.Characters.Next[slot].Alive&&Able(cold)&&cold.Operating&&
                cold.Ai is {Behaviour:AiBehaviour.Work, Step:TaskType.OperateMachinery,WorkOperate:{} post} mind&&
                post.Key==target.Key&&mind.WorkOwner==cold.Faction&&mind.FillTo is null&&mind.CollectFrom is null&&
                AtTownWork(w,slot,target,mind.WorkRange)&&production.Live(w,mill)&&production.MachinePowered(w,mill);
            return true;
        }

        internal static bool SameLoadedDiagnosticMine(World w,TownBuilding donor,Machine mine)=>
            !w.Fixtures.IsDestroyed(donor)&&ReferenceEquals(TownWorkOf(w,donor),mine)&&DryLoaded(w,mine);
        internal static bool ExactQuarryContact(World w,int slot,TownBuilding b)=>AtTownWork(w,slot,b,0);
        internal static bool Scope(World w,
            out (CharacterId Who,int Slot,CharacterCold Cold,Inventory Inv) cohort,
            out TownBuilding donor,out TownBuilding target,out Machine mine,out Machine mill)
        {
            cohort=default;donor=target=null!;mine=mill=null!;
            if(w.Settings.Server is not null||!string.IsNullOrEmpty(w.Start.SaveFolder)||w.Players.Seats.Count!=1||
               w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==DryQaTown&&t.Town.Id==DryQaTownRecord).Take(2).ToArray() is not [var town]||
               p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=DryQaOwner||owner==w.Player.Faction||
               town.Buildings.Where(x=>x.Key==DryQaDonor).Take(2).ToArray() is not [var a]||
               town.Buildings.Where(x=>x.Key==DryQaTarget).Take(2).ToArray() is not [var b]||
               a.IsShop||b.IsShop||w.Fixtures.IsDestroyed(a)||w.Fixtures.IsDestroyed(b)||
               p.LevelOwnerOf(a,owner)!=owner||p.LevelOwnerOf(b,owner)!=owner||
               TownWorkOf(w,a) is not {Site:"townwork:"+DryQaDonor,Data.Id:"2073-gamedata.base",Output:{Recipe.Item:DryQaRaw}} src||
               TownWorkOf(w,b) is not {Site:"townwork:"+DryQaTarget,Data.Id:"1863-gamedata.base",
                   Data.PowerOutput:0,Inputs:[{Item:DryQaRaw}],Output:{Recipe.Item:"580-gamedata.base"}} dst||
               !DryLoaded(w,src)||!DryLoaded(w,dst)||
               w.Squads.All.Where(s=>s.TemplateId==DryQaSquad&&s.Town==town.Index&&s.Faction==owner&&s.Shop is null&&s.Ai?.Contract is null)
                   .Take(2).ToArray() is not [var team]||team.Members.Take(2).ToArray() is not [var who]||
               !w.Characters.IsAlive(who)||!w.Characters.TryResolveNext(who,out var slot)||
               w.Characters.Cold(slot) is not {IsPlayer:false,RecordId:DryQaWorker,Age:>=.9f,SlaveState:0,SlaveOwner:<0,
                   IsImprisoned:false,InCombat:false,Fleeing:false,Inventory:{} inv,Medical:{Dead:false,Incapacitated:false}} c||
               c.NpcClass.ToString()!="Civilian"||c.Faction!=owner||c.SquadId!=team.Id||c.OrderQueue.Count!=0||
               c.Guarding||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
               DryQaWarehouseFixture&&!DryQaCarryHost.WarehouseRole(w,who,c,false))return false;
            cohort=(who,slot,c,inv);donor=a;target=b;mine=src;mill=dst;return true;
        }
    }
}
#endif
