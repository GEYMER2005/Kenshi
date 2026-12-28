using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed partial class NativeHolyFarm052
{
    sealed partial class Offscreen(Action<string> log,bool remote,FocusRelay? focusRelay,bool waitForRain,SouthRoad? south,PostCombatTicket? continuation,bool observeArm):ITickSystem,IWorldReady
    {
        const string Key="24.25:2745-Newwworld-INGAME", Native="townwork:"+Key;
        const int Cadence=30, Gap=90, FullWindow=16000;
        const float Near=1500, MaxDistancePerTick=15;
        sealed record Worker(CharacterId Actor,int Squad,int Platoon,string Record,ulong Lasting);
        sealed record Frame(long Tick,long Wheat,long Harvested,bool Strong,Worker[] Strict);
        bool enabled, closed, nativeOffscreenFlag;
        int sourceTown=-1;
        long next, nextLog, deadline, absenceStarted, playerTick;
        CharacterId observer=CharacterId.None;
        Vector3 playerPrevious;
        Machine? boundMachine, candidateMachine;
        TownBuilding? boundField;
        Worker[] witnesses=[];
        Frame? activePrevious, offscreenPrevious;
        const float ObservedWetness = 0.4f;
        readonly Dictionary<string,int> armCounts = [];
        long armFirst=-1, armLastReport=-1;
        float? highestReadyWetness;
        void ObserveArm(World w,string condition,bool? active=null,bool? loaded=null,bool? requested=null,
            float? distance=null,Machine? machine=null, float? wetness=null,int strict=0,
            bool ready=false,bool increase=false,bool witnessed=false)
        {
            if(!observeArm)return;
            if(armFirst<0)armFirst=w.Tick;
            armCounts.TryGetValue(condition,out int count);
            armCounts[condition]=count+1;
            if(ready&&wetness is { } wet)
                highestReadyWetness=Math.Max(highestReadyWetness??wet,wet);
            if(count!=0&&!witnessed&&w.Tick-armLastReport<1800)return;
            armLastReport=w.Tick;
            Row("ACTIVE_ARM_OBSERVATION",new{tick=w.Tick,firstTick=armFirst,localHour=w.GameHours%24d,sampleCadenceTicks=Cadence,
                condition,field=Key,active,loaded,requested,distance,ready,
                wetness,threshold=ObservedWetness,highestReadyWetness,strict,sameMachinePairedPhysicalIncrease=increase,
                phaseFarm=machine?.Farm?.Status.ToString(),growth=machine?.Farm?.Growth,harvested=machine?.Farm?.Harvested,wheat=machine?.Output?.Count,
                operators=machine?.Operators,lastOperators=machine?.LastOperators,nativeNeedsInputs=machine?.HasEmptyInputs,
                water=machine?.Inputs.Where(input=>input.Takes(Water)).Select(input=>new{input.Count,input.Level,input.Rate}).ToArray(),
                counts=armCounts,witnessed,writes=false});
        }

        static object Pt(Vector3 v)=>new{x=v.X,y=v.Y,z=v.Z};
        static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
        static bool Exact(TownBuilding? b)=>b is not null&&(b.Key==Key||b.RuntimeKey==Key||b.RuntimeKey==Native);
        static float Distance(Vector3 a,Vector3 b)=>Vector2.Distance(new(a.X,a.Z),new(b.X,b.Z));
        void Row<T>(string phase,T data)=>log((remote?"HOLY_FARM052_REMOTE_":"HOLY_FARM052_OFFSCREEN_")+phase+" "+Json(data));
        void End(string reason,long tick,bool physical=false,bool staffed=false)
        {
            closed=true;
            focusRelay?.CancelUnsent();
            if(remote)
            {
                Row("END",new{reason,tick,field=Key,armed=boundMachine is not null,absenceStarted,
                    remoteActiveHarvest=remoteHarvest,remoteActive,focusTick,returnRequested,writes=false});
                return;
            }
            Row("END",new{reason,tick,field=Key,armed=boundMachine is not null,absenceStarted,
                physicalIncrease=physical,staffedNativeIncrease=staffed,writes=false});
        }
        public void Ready(World w,bool fromSave)
        {
            enabled=!fromSave&&w.Start.SaveFolder is null;
            deadline=w.Tick+240000;
        }
        public void SlowWorld(World w)
        {
            if(!enabled)return;
            if(focusRelay is not null)DispatchFocusReturn(w);
            if(closed||w.Tick<next)return;
            next=w.Tick+Cadence;
            bool armed=boundMachine is not null;
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder is not null)
            {End("scope changed",w.Tick);return;}
            if(w.Characters.Phase!=TablePhase.SlowWorld)return;
            if(w.Tick>=deadline)
            {End(!armed?"no genuine exact active harvest before deadline":
                 absenceStarted==0?"source did not reach fully unrequested native unload":"deadline without qualified increase",w.Tick);return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               town.Record.Id!=TownRecord||p.FactionId(p.FactionOfSite(town.Index))!=Faction||
               town.Buildings.Where(b=>Exact(b)&&b.BuildingId==WheatFarm&&b.OwnerFactionId==Faction&&
                   !b.Destroyed&&!b.LevelDestroyed&&b.Zone.ToString()=="24.25").Take(2).ToArray() is not [{ } field]||
               !Finite(field.Position)||field.Position.X!=-36326.484f||field.Position.Z!=-29869.574f)
            {
                activePrevious=null;
                if(armed)End("exact authored field no longer resolvable",w.Tick);
                else ObserveArm(w,"field-unresolved");
                return;
            }
            var owner=p.FactionOfSite(town.Index);
            var active=w.ActiveZones?.Contains(field.Zone);
            var loaded=w.LoadedZones?.Contains(field.Zone);
            var requested=w.RequestedZones?.Contains(field.Zone);
            var c=w.Characters;
            var players=Enumerable.Range(0,c.HighWater)
                .Where(i=>c.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
            if(players is not [int i]||!Finite(c.Next[i].Position)||c.IdOf(i).IsNone)
            {
                activePrevious=null;
                if(armed)End("sole player observer no longer identifiable",w.Tick);
                else ObserveArm(w,"observer-unresolved",active,loaded,requested);
                return;
            }
            var player=c.Next[i].Position;
            var playerId=c.IdOf(i);
            float distance=Distance(player,field.Position);
            if(armed)
            {
                if(playerTick==0||w.Tick-playerTick>Gap||playerId!=observer||
                   Vector3.Distance(player,playerPrevious)>MaxDistancePerTick*(w.Tick-playerTick))
                {End("observer sample gap, identity swap or discontinuous movement",w.Tick);return;}
                playerPrevious=player;
                playerTick=w.Tick;
                south?.Tick(w,playerId,player,field.Zone);
            }

            var matched=w.Machines.All.Where(m=>m.Site==Native).Take(2).ToArray();
            var machine=matched.Length==1?matched[0]:null;
            var prod=w.SystemOf<ProductionSystem>();
            if(machine is not {Farm:{} farm,Output:{} output}||machine.Data.Id!=WheatFarm||
               output.Recipe.Item!=Wheat||!Finite(machine.Position)||Distance(machine.Position,field.Position)>1f||
               prod is null)
            {
                activePrevious=null;
                if(armed)
                {
                    Row("MISSING",new{tick=w.Tick,active,loaded,requested,player=Pt(player),distance,machines=matched.Length});
                    End("exact native machine lost or ambiguous",w.Tick);
                }
                else ObserveArm(w,"machine-unresolved",active,loaded,requested,distance);
                return;
            }
            if(armed&&(!ReferenceEquals(machine,boundMachine)||!ReferenceEquals(field,boundField)||
               sourceTown!=town.Index||active is null||loaded is null||requested is null||
               nativeOffscreenFlag!=prod.UnloadedProduction))
            {End("same field/machine identity, zone sets or unchanged native setting not maintained",w.Tick);return;}

            bool IsStrict(CharacterId actor,int slot,int squad)=>!actor.IsNone&&c.IsAlive(actor)&&
               c.Cold(slot) is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},Operating:true,
                    InCombat:false,Fleeing:false,IsImprisoned:false,Running:{Row:TaskType.AutoLabouringMines}} npc&&
               npc.Faction==owner&&npc.SquadId==squad&&npc.Carrying.IsNone&&npc.CarriedBy.IsNone&&
               !CarrySystem.Asleep(c,slot)&&npc.Ai is {WorkActive:true} mind&&Exact(mind.WorkOperate)&&
               Vector3.DistanceSquared(c.Next[slot].Position,field.Position)<=85*85;
            bool Strong()=>machine.Active&&(machine.Operators>0||machine.LastOperators>0);
            if(!armed)
            {
                if(active!=true||loaded!=true||requested!=true||distance>Near)
                {
                    activePrevious=null;
                    ObserveArm(w,distance>Near?"observer-not-near":"source-not-tri-ready",active,loaded,requested,distance);
                    return;
                }
                if(!Strong()&&!observeArm){activePrevious=null;return;}
                if(!ReferenceEquals(machine,candidateMachine)){activePrevious=null;candidateMachine=machine;}
                var workers=new List<Worker>();
                foreach(var group in w.Squads.All.Where(s=>s.Faction==owner&&
                    s.TemplateId is ("43928-rebirth.mod" or "43930-rebirth.mod")))
                    foreach(var actor in group.Members)
                        if(c.TryResolveNext(actor,out int slot)&&IsStrict(actor,slot,group.Id)&&c.Cold(slot) is {} npc)
                            workers.Add(new(actor,group.Id,group.PlatoonId,npc.RecordId,npc.LastingId.Value));
                bool strong=Strong();
                var current=new Frame(w.Tick,output.Count,farm.Harvested,strong,workers.Distinct().ToArray());
                var prior=activePrevious;
                activePrevious=strong?current:null;
                bool increase=strong&&prior is not null&&w.Tick-prior.Tick<=Gap&&
                    output.Count>prior.Wheat&&farm.Harvested>prior.Harvested;
                var shared=increase?prior!.Strict.Intersect(current.Strict).ToArray():[];
                if(observeArm)
                {
                    var wet=w.Weather?.At(field.Position.X,field.Position.Z)?.Wetness;
                    string condition=shared.Length>0?"strict-harvest-witness":
                        wet is null?"ready-weather-unavailable":
                        wet<ObservedWetness?"ready-below-wetness-threshold":
                        current.Strict.Length==0?"wet-no-exact-awake-operator":
                        !strong?"wet-exact-awake-worker-machine-not-working":
                        increase?"wet-physical-increase-without-shared-strict-worker":
                        "wet-staffed-no-paired-harvest";
                    ObserveArm(w,condition,active,loaded,requested,distance,machine,wet,current.Strict.Length,true,increase,shared.Length>0);
                }
                if(shared.Length==0)return;
                witnesses=shared;
                boundMachine=machine;
                boundField=field;
                sourceTown=town.Index;
                nativeOffscreenFlag=prod.UnloadedProduction;
                observer=playerId;
                playerPrevious=player;playerTick=w.Tick;
                Row("ARM",new{tick0=prior!.Tick,tick=w.Tick,field=Key,machine=machine.Site,wheatBefore=prior.Wheat,
                    wheat=output.Count,harvestedBefore=prior.Harvested,harvested=farm.Harvested,
                    actors=witnesses.Select(a=>a.Actor.ToString()),nativeOffscreenFlag,player=Pt(player)});
                return;
            }

            Worker[] RemoteWorkers()
            {
                var workers=new List<Worker>();
                if(!Strong())return [];
                foreach(var group in w.Squads.All.Where(s=>s.Faction==owner&&
                    s.TemplateId is ("43928-rebirth.mod" or "43930-rebirth.mod")))
                    foreach(var actor in group.Members)
                        if(c.TryResolveNext(actor,out int slot)&&IsStrict(actor,slot,group.Id)&&c.Cold(slot) is {} npc)
                            workers.Add(new(actor,group.Id,group.PlatoonId,npc.RecordId,npc.LastingId.Value));
                return workers.Distinct().ToArray();
            }

            if(continuation is not null&&south is {Interrupted:not null})
            {
                continuation.Tick(w,south,playerId,player,field,machine,active,loaded,requested);
                return;
            }
            if(remote)
            {
                RemoteTick(w,field,machine,player,distance,active!.Value,loaded!.Value,requested!.Value,
                    new Frame(w.Tick,output.Count,farm.Harvested,Strong(),RemoteWorkers()),farm.Status.ToString());
                return;
            }

            var actors=witnesses.Select(a=>{
                var group=w.Squads.Find(a.Squad);
                bool sameGroup=group is not null&&group.PlatoonId==a.Platoon&&group.Faction==owner&&
                    group.TemplateId is ("43928-rebirth.mod" or "43930-rebirth.mod")&&group.Members.Contains(a.Actor);
                int slot=-1;
                bool resolves=c.TryResolveNext(a.Actor,out slot)&&c.IsAlive(a.Actor);
                bool live=resolves&&sameGroup&&c.Cold(slot) is {} actor&&
                    actor.RecordId==a.Record&&actor.LastingId.Value==a.Lasting;
                var platoon=a.Platoon>=0?w.Platoons.Find(a.Platoon):null;
                var archived=platoon is {Stored:{} stored}&&platoon.State.ToString()=="Unloaded"?stored:null;
                int archiveCount=archived?.Members.Count??0;
                bool archivedActor=a.Lasting!=0&&archived?.Members.Count(m=>
                    m.Cold.LastingId.Value==a.Lasting&&m.Cold.RecordId==a.Record)==1;
                return new{witness=a,actor=a.Actor.ToString(),a.Squad,a.Platoon,live,resolves,archiveCount,archivedActor,
                    platoonState=platoon?.State.ToString(),strict=live&&IsStrict(a.Actor,slot,a.Squad)};
            }).ToArray();
            if(actors.Any(x=>x.resolves&&!x.live))
            {End("a still-live original work handle no longer matches attested identity",w.Tick);return;}
            bool far=active==false&&loaded==false&&requested==false&&distance>Near;
            var now=new Frame(w.Tick,output.Count,farm.Harvested,Strong(),actors.Where(x=>x.strict).Select(x=>x.witness).ToArray());
            void Sample(string phase)=>Row(phase,new{tick=w.Tick,active,loaded,requested,far,player=Pt(player),distance,
                wheat=now.Wheat,harvested=now.Harvested,phaseFarm=farm.Status.ToString(),
                machine.Operators,machine.LastOperators,nativeOffscreenFlag,wet=w.Weather?.At(field.Position.X,field.Position.Z)?.Wetness,
                actors=actors.Select(x=>new{x.actor,x.Squad,x.Platoon,x.live,x.archiveCount,x.archivedActor,x.platoonState,x.strict})});
            if(!far&&absenceStarted!=0)
            {Sample("INTERRUPTED");End("continuous unrequested native unload interrupted",w.Tick);return;}
            if(far&&absenceStarted==0)
            {
                absenceStarted=w.Tick;offscreenPrevious=now;Sample("BASELINE");
                return;
            }
            if(w.Tick>=nextLog){nextLog=w.Tick+300;Sample("SAMPLE");}
            if(!far)return;
            var previous=offscreenPrevious!;
            offscreenPrevious=now;
            if(now.Wheat>previous.Wheat)
            {
                bool proved=now.Harvested>previous.Harvested&&now.Strong&&previous.Strong&&now.Strict.Intersect(previous.Strict).Any();
                Sample("DELTA");
                Row("INTERVAL",new{from=previous.Tick,to=now.Tick,wheatBefore=previous.Wheat,wheatAfter=now.Wheat,
                    harvestedBefore=previous.Harvested,harvestedAfter=now.Harvested});
                End(proved?"physical increase with same verified real workers during full absence":
                    "physical increase not attributable to original strict workers",w.Tick,true,proved);
            }
            else if(w.Tick-absenceStarted>=FullWindow)
                End("continuous fully-unloaded window had no observed physical output increase",w.Tick);
        }
    }
}
