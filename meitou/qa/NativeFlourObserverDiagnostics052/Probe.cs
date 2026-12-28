using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa;

/// Isolated cold-boot observer of a warm input/production sequence. No supply,
/// job, actor, stock, simulation setting or save changes.
public sealed class NativeFlourObserver052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052";
    const string Town="155-rebirth-INGAME", TownRecord="55651-rebirth.mod", Owner="defaultEmpireFactionSID";
    const string Mill="1930-gamedata.base", Wheat="1913-gamedata.base", Flour="1932-gamedata.base";
    const float Epsilon=0.031f;
    static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Id(string? id)=>id is {Length:>0 and <=180}&&id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.' or ':');
    static bool Same(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    public void Initialize(ModContext ctx)
    {
        var mode=Environment.GetEnvironmentVariable("LEB052_FLOUR_OBSERVE");
        var censusMode=Environment.GetEnvironmentVariable("LEB052_FLOUR_CENSUS_ONLY");
        bool censusDay=censusMode=="exact-native-day"||censusMode=="exact-security-day";
        bool paidDay=Environment.GetEnvironmentVariable("LEB052_FLOUR_PAID_DAY")=="exact-near-disabled";
        bool paidActive=Environment.GetEnvironmentVariable("LEB052_FLOUR_PAID_DAY")=="exact-near-active";
        bool screen=censusMode=="exact-security-day"||paidDay||paidActive;
        bool censusOnly=censusMode=="exact-cold-cohort"||censusDay;
        if(mode is not ("control" or "active")||((censusOnly||paidDay)&&mode!="control")||(censusOnly&&(paidDay||paidActive))||(paidActive&&mode!="active")||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||!Path.IsPathFullyQualified(raw)||
           Environment.GetEnvironmentVariable("LEB052_FLOUR_INPUT_FED") is not {} fed||!Id(fed)||
           Environment.GetEnvironmentVariable("LEB052_FLOUR_INPUT_EMPTY") is not {} empty||!Id(empty)||fed==empty)return;
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            var parent=Path.GetDirectoryName(profile);
            var saveRoot=Path.Combine(profile,"save");
            var save=Path.Combine(saveRoot,Slot);
            var quick=Path.Combine(save,"quick.save");
            if(parent is null||!Same(Path.GetDirectoryName(parent),Lab)||Path.GetFileName(profile)!="profile"||
               !Path.GetFileName(parent).StartsWith("Flour052-Run-",StringComparison.Ordinal)||
               !Plain(Lab)||!Plain(parent)||!Plain(profile)||!Plain(saveRoot)||!Plain(save)||
               !File.Exists(quick)||(File.GetAttributes(quick)&FileAttributes.ReparsePoint)!=0)return;
            ctx.AddSystem("leb-native-flour-observer-052",_=>new Probe(ctx.Log,mode,save,fed,empty,censusOnly,censusDay,screen,paidDay,paidActive),SystemAnchor.End);
        }
        catch(Exception e)when(e is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.Log("FLOUR_OBS052_REFUSED exact independent QA profile unavailable");}
    }

    sealed class Probe(Action<string> log,string mode,string save,string fedId,string emptyId,bool censusOnly,bool censusDay,bool screen,bool paidDay,bool paidActive):ITickSystem,IWorldReady
    {
        bool enabled, terminal;
        long deadline,next,nextSample,emptyTick,fedTick,jobTick,outputTick,workSamples,eligibleSamples;
        Machine? firstFed,firstEmpty;
        BuildSite? fedSite,emptySite;
        CharacterId worker=CharacterId.None;
        int workerSquad;
        string? workerRecord;
        float previousRaw;
        public void Ready(World w,bool fromSave)
        {
            enabled=Local(w)&&fromSave&&Same(w.Start.SaveFolder,save);
            deadline=w.Tick+135000;
            if(paidDay){dayStart=w.GameHours;dayTick=w.Tick;}
            if(enabled)log($"FLOUR_OBS052_ARM mode={mode} town={Town} fed={fedId} empty={emptyId} readsOnly=True");
        }
        void End(string why,long tick,bool pass=false)
        {
            terminal=true;
            log($"FLOUR_OBS052_END pass={pass} mode={mode} tick={tick} fed={fedId} empty={emptyId} emptyTick={emptyTick} "+
                $"fedTick={fedTick} jobTick={jobTick} outputTick={outputTick} worker={worker} workSamples={workSamples} "+
                $"eligibleSamples={eligibleSamples} writes=False requiresIndependentPaidInputWitness=True reason={why}");
        }
        static bool Recipe(Machine? m)=>m is {Data:{Id:Mill,Unattended:false,IsProducer:true,IsConsumer:false,
            IsResearch:false,IsFuelGenerator:false,MaxOperators:1,PowerOutput:0},Farm:null,Craft:null,Inputs.Length:1,
            Output:{} output}&&output.Recipe.Item==Flour&&output.Recipe.Capacity==5&&
            m.Inputs[0].Takes(Wheat)&&m.Inputs[0].Rate==10&&m.Inputs[0].Recipe.Capacity==25&&m.HasPower;
        static bool Site(World w,BuildSite? b,string id,int town,int owner)=>
            b is {Complete:true,Destroyed:false,TownBuilt:true,Stowed:false}&&b.Id==id&&b.Record==Mill&&
            b.TownSiteIndex==town&&b.Owner==owner&&w.ActiveZones?.Contains(b.Zone)==true&&
            w.LoadedZones?.Contains(b.Zone)==true;
        static float Raw(Machine m)=>m.Inputs[0].Count+m.Inputs[0].Level;
        [Flags]
        enum Reject { None=0, Unresolved=1, Faction=2, Status=4, Inventory=8, Busy=16, Behavior=32,
            CarryOrSleep=64, Squad=128, Zone=256, Distance=512, Height=1024, Interior=2048, AuthoredDuty=4096 }
        static bool SecurityTask(TaskType t)=>t is TaskType.PatrolTown or TaskType.Patrol or TaskType.ManTheGate
            or TaskType.StandAtGuardNodeHomebuilding or TaskType.StandAtGuardNodeHometownOutside
            or TaskType.StandAtGuardNodeHomebuildingIndoorsOnly or TaskType.StandAtBuildingGuardNode
            or TaskType.StandAtBuildingDefensiveNode or TaskType.ArrestTarget or TaskType.ArrestTargetsCarriedPerson
            or TaskType.ManATurret or TaskType.ManATurretOnBuilding or TaskType.RaidTown or TaskType.AttackTown;

        static IEnumerable<TaskType> DutyRows(CharacterCold npc,Meitou.Simulation.Factions.Squad? squad)
        {
            if(npc.Ai?.Duty is {} individual)yield return individual.Task.Type;
            if(squad?.Ai is not {} ai)yield break;
            foreach(var package in ai.Packages)
                foreach(var role in package.Package.Roles)
                    foreach(var goal in role)
                        yield return goal.Task.Type;
        }

        static bool CivilianDuty(CharacterCold npc,Meitou.Simulation.Factions.Squad? squad)=>
            npc.NpcClass.ToString()=="Civilian"&&squad is {Shop:null,HomeBuilding:{}}
            &&squad.Ai?.Contract is null&&!DutyRows(npc,squad).Any(SecurityTask);

        Reject Reasons(World w,int i,int owner,Vector3 position)
        {
            var c=w.Characters;
            if(c.Cold(i) is not {} npc)return Reject.Unresolved;
            var id=c.IdOf(i);
            Reject r=Reject.None;
            if(!c.TryResolveNext(id,out var nextSlot)||nextSlot!=i||!c.IsAlive(id))r|=Reject.Unresolved;
            if(npc.Faction!=owner)r|=Reject.Faction;
            if(npc is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false}}||npc.Age<0.9f)r|=Reject.Status;
            if(npc.Inventory is null)r|=Reject.Inventory;
            if(npc.Jobs.Count!=0||npc.OrderQueue.Count!=0||npc.Operating)r|=Reject.Busy;
            if(npc.Running?.Row.ToString() is not ("RelaxInTownPackage" or "StayInHome" or "Shopping"))
                r|=Reject.Behavior;
            if(!npc.Carrying.IsNone||!npc.CarriedBy.IsNone||CarrySystem.Asleep(c,i))r|=Reject.CarryOrSleep;
            if(w.Squads.Find(npc.SquadId) is not {Shop:null} team||team.Ai?.Contract is not null||
                   team.Faction!=owner||!team.Members.Contains(id))r|=Reject.Squad;
            if(screen&&!CivilianDuty(npc,w.Squads.Find(npc.SquadId)))r|=Reject.AuthoredDuty;
            var at=c.Next[i].Position;
            if(w.ActiveZones?.Contains(WorldLayout.ZoneOf(at.X,at.Z))!=true)r|=Reject.Zone;
            if(Vector3.DistanceSquared(at,position)>250*250)r|=Reject.Distance;
            if(MathF.Abs(at.Y-position.Y)>20)r|=Reject.Height;
            if(!string.Equals(w.Walkability.InteriorNear(at,8),w.Walkability.InteriorNear(position,8),
                    StringComparison.Ordinal))r|=Reject.Interior;
            return r;
        }

        long nextCensus;
        void Census(World w,int owner,BuildSite site,string view,string checkpoint="cold",float raw=-1,bool force=false)
        {
            if(!force&&w.Tick<nextCensus)return;
            nextCensus=w.Tick+3000;
            var c=w.Characters;
            var rows=Enumerable.Range(0,c.HighWater)
                .Where(i=>c.Cold(i) is {IsPlayer:false} npc&&npc.Faction==owner&&c.IsAlive(c.IdOf(i)))
                .Select(i=>(I:i,D:Vector3.Distance(c.Next[i].Position,site.Position),R:Reasons(w,i,owner,site.Position)))
                .Where(x=>x.D<=1500||c.Cold(x.I)?.RecordId=="54021-rebirth.mod"&&x.D<=4000).OrderBy(x=>x.D).ThenBy(x=>x.I).ToArray();
            const Reject spatial=Reject.Zone|Reject.Distance|Reject.Height|Reject.Interior;
            var counts=string.Join(",",Enum.GetValues<Reject>().Where(x=>x!=Reject.None)
                .Select(x=>$"{x}:{rows.Count(r=>(r.R&x)!=0)}"));
            log(FormattableString.Invariant($"FLOUR_OBS052_COHORT tick={w.Tick} gameHours={w.GameHours:F4} station={site.Id} owner={owner} nativeMachineView={view} censusOnly={censusOnly} checkpoint={checkpoint} raw={raw:F2} x={site.Position.X:F2} y={site.Position.Y:F2} z={site.Position.Z:F2} factionLivingWithin1500={rows.Count(x=>x.D<=1500)} tracked54021Within4000={rows.Count(x=>c.Cold(x.I)?.RecordId=="54021-rebirth.mod")} exact={rows.Count(x=>x.R==Reject.None)} securityScreen={screen} onlySpatial={rows.Count(x=>(x.R&~spatial)==0)} rejectCounts={counts} writes=False"));
            foreach(var x in rows.Take(5).Concat(rows.Where(x=>(x.R&~spatial)==0).Take(5)).Concat(rows.Where(x=>c.Cold(x.I)?.RecordId=="54021-rebirth.mod").Take(4)).Distinct())
            {
                var npc=c.Cold(x.I)!;
                var team=w.Squads.Find(npc.SquadId);
                var duties=screen?string.Join(",",DutyRows(npc,team).Where(SecurityTask).Distinct().Take(12)):"-";
                var at=c.Next[x.I].Position;
                log(FormattableString.Invariant($"FLOUR_OBS052_CANDIDATE tick={w.Tick} id={c.IdOf(x.I)} record={npc.RecordId} squad={npc.SquadId} nativeClass={npc.NpcClass} template={team?.TemplateId??"-"} home={team?.HomeBuilding?.Key??"-"} securityTasks={duties} checkpoint={checkpoint} row={npc.Running?.Row.ToString()??"-"} d={x.D:F1} x={at.X:F2} y={at.Y:F2} z={at.Z:F2} interior={w.Walkability.InteriorNear(at,8)??"-"} reasons={x.R} writes=False"));
            }
        }
        double? dayStart;
        long dayTick,runStart,lastEligible;
        CharacterId runActor=CharacterId.None;
        int cadenceWindows;
        bool reportedWindow, reported60;
        bool ObserveDay(World w,int owner,BuildSite site)
        {
            if(dayStart is not double start){dayStart=w.GameHours;dayTick=w.Tick;start=w.GameHours;}
            var c=w.Characters;
            var actor=Enumerable.Range(0,c.HighWater)
                .Where(i=>c.Cold(i)?.Faction==owner&&Reasons(w,i,owner,site.Position)==Reject.None)
                .Select(c.IdOf).DefaultIfEmpty(CharacterId.None).First();
            if(actor.IsNone||actor!=runActor||w.Tick-lastEligible>15)
            {
                if(!runActor.IsNone)
                    log(FormattableString.Invariant($"FLOUR_OBS052_WINDOW_END tick={w.Tick} last={lastEligible} gameHours={w.GameHours:F4} actor={runActor} sampledTicks={lastEligible-runStart} writes=False"));
                runActor=actor;runStart=w.Tick;reportedWindow=false;reported60=false;
                if(!actor.IsNone)
                    log(FormattableString.Invariant($"FLOUR_OBS052_WINDOW_START tick={w.Tick} gameHours={w.GameHours:F4} actor={actor} writes=False"));
            }
            if(!actor.IsNone)
            {
                lastEligible=w.Tick;
                if(!reported60&&w.Tick-runStart>=60)
                {
                    reported60=true;
                    log(FormattableString.Invariant($"FLOUR_OBS052_WINDOW_60 tick={w.Tick} startTick={runStart} gameHours={w.GameHours:F4} actor={actor} samplesOnly=True writes=False"));
                }
                if(!reportedWindow&&w.Tick-runStart>=300)
                {
                    cadenceWindows++;reportedWindow=true;
                    log(FormattableString.Invariant($"FLOUR_OBS052_WINDOW_300 tick={w.Tick} startTick={runStart} gameHours={w.GameHours:F4} actor={actor} samplesOnly=True writes=False"));
                }
            }
            if(w.GameHours-start>=24)
            {
                log(FormattableString.Invariant($"FLOUR_OBS052_DAY_END observed=True tick={w.Tick} startTick={dayTick} gameHours={w.GameHours:F4} elapsedHours={w.GameHours-start:F4} sampledCadenceWindows={cadenceWindows} writes=False"));
                return true;
            }
            return false;
        }
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||w.Tick<next)return;
            next=w.Tick+15;
            if(!Local(w)||!Same(w.Start.SaveFolder,save)){End("scope changed",w.Tick);return;}
            if(w.Characters.Phase!=TablePhase.SlowWorld)return;
            if(w.Tick>=deadline){End("qualification deadline",w.Tick);return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               town.Record.Id!=TownRecord||p.FactionId(p.FactionOfSite(town.Index))!=Owner)
            {if(emptyTick!=0)End("exact town/owner lost",w.Tick);return;}
            int owner=p.FactionOfSite(town.Index);
            var a=w.Buildings.Find(fedId);
            var b=w.Buildings.Find(emptyId);
            var fed=w.Machines.Find(fedId);
            var empty=w.Machines.Find(emptyId);
            if(censusOnly)
            {
                if(owner!=w.Player.Faction&&Site(w,a,fedId,town.Index,owner)&&
                   Site(w,b,emptyId,town.Index,owner)&&a!.Zone==b!.Zone&&!ReferenceEquals(a,b))
                {
                    Census(w,owner,a,fed is null||empty is null?"absent":Recipe(fed)&&Recipe(empty)?"exact":"unverified");
                    if(censusDay&&ObserveDay(w,owner,a))terminal=true;
                }
                return;
            }
            if(owner==w.Player.Faction||!Site(w,a,fedId,town.Index,owner)||!Site(w,b,emptyId,town.Index,owner)||
               a!.Zone!=b!.Zone||ReferenceEquals(a,b)||!Recipe(fed)||!Recipe(empty)||ReferenceEquals(fed,empty))
            {if(emptyTick!=0)End("registered exact pair lost, changed, or not natively powered",w.Tick);return;}
            if(emptyTick!=0&&(!ReferenceEquals(fed,firstFed)||!ReferenceEquals(empty,firstEmpty)||
               !ReferenceEquals(a,fedSite)||!ReferenceEquals(b,emptySite)))
            {End("same native station identities not retained",w.Tick);return;}
            var c=w.Characters;
            int armJobs=0,blankJobs=0,liveWorkerSlot=-1;
            for(int i=0;i<c.HighWater;i++)
                if(c.Cold(i) is {} npc)
                {
                    int n=npc.Jobs.Count(j=>j.Site==fedId);
                    if(n!=0){armJobs+=n;liveWorkerSlot=i;}
                    blankJobs+=npc.Jobs.Count(j=>j.Site==emptyId);
                }
            foreach(var group in w.Platoons.All)
                if(group.State.ToString()=="Unloaded"&&group.Stored is {} archived)
                    foreach(var member in archived.Members)
                    {
                        armJobs+=member.Cold.Jobs.Count(j=>j.Site==fedId);
                        blankJobs+=member.Cold.Jobs.Count(j=>j.Site==emptyId);
                    }
            float raw=Raw(fed!), blankRaw=Raw(empty!);
            var product=fed!.Output!;
            var blankProduct=empty!.Output!;
            if(!float.IsFinite(raw)||raw<0||raw>10+Epsilon||blankRaw!=0||product.Count is <0 or >1||
               blankProduct.Count!=0||blankProduct.Progress!=0||blankJobs!=0||empty.Operators!=0||
               armJobs>1||fed.Operators>1)
            {End("inventory, output, or claim invariant broke",w.Tick);return;}

            if(emptyTick==0)
            {
                if(raw!=0||armJobs!=0||fed.Operators!=0||product.Count!=0||product.Progress!=0)
                {End("missed virgin pair before input/work",w.Tick);return;}
                Census(w,owner,a,"exact","empty",raw,true);
                emptyTick=w.Tick;
                firstFed=fed;firstEmpty=empty;fedSite=a;emptySite=b;
                log($"FLOUR_OBS052_EMPTY tick={emptyTick} fed={fedId} empty={emptyId} raw=0/0 output=0/0 claims=0/0");
                return;
            }
            if(fedTick==0)
            {
                if(armJobs!=0||fed.Operators!=0||product.Count!=0||product.Progress!=0)
                {End("job/work preceded a clean ten-unit input frame",w.Tick);return;}
                if(MathF.Abs(raw-10)>Epsilon||fed.Inputs[0].Count!=10)
                {
                    Census(w,owner,a,"exact","loading",raw);
                    return;
                }
                Census(w,owner,a,"exact","first-ten",raw,true);
                fedTick=w.Tick;
                previousRaw=raw;
                log($"FLOUR_OBS052_INPUT tick={fedTick} raw=10/0 claims=0/0 wheat={Wheat} externalPaidSourceMustBeReadSeparately=True");
                return;
            }
            if(raw>previousRaw+0.001f){End("additional wheat arrived after the exact receipt frame",w.Tick);return;}
            previousRaw=raw;
            if(mode=="control")
            {
                if(armJobs!=0||fed.Operators!=0||product.Count!=0||product.Progress!=0||
                   MathF.Abs(raw-10)>0.001f)
                {End("disabled control produced, worked, or lost real input",w.Tick);return;}

                if(Enumerable.Range(0,c.HighWater).Any(i=>Reasons(w,i,owner,a.Position)==Reject.None))eligibleSamples++;
                if(paidDay)
                {
                    if(ObserveDay(w,owner,a))
                    {
                        Census(w,owner,a,"exact","paid-day-terminal",raw,true);
                        End(cadenceWindows>0&&eligibleSamples>=2?"paid-day control held through screened civilian window":
                            "paid-day control had no sustained screened civilian window",w.Tick,cadenceWindows>0&&eligibleSamples>=2);
                    }
                    else Census(w,owner,a,"exact","paid-day-hold",raw);
                    return;
                }
                if(w.Tick-fedTick>=18000)
                {
                    Census(w,owner,a,"exact","control-terminal",raw,true);
                    End(eligibleSamples>=2?"paid-input control held with eligible civilian":"no eligible civilian control",
                        w.Tick,eligibleSamples>=2);
                }
                else Census(w,owner,a,"exact","control-hold",raw);
                return;
            }
            if(armJobs==1)
            {
                if(liveWorkerSlot<0||c.Cold(liveWorkerSlot) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} npc||
                   !c.IsAlive(c.IdOf(liveWorkerSlot))||npc.Faction!=owner||npc.IsImprisoned||
                   w.Squads.Find(npc.SquadId) is not {Shop:null} squad||squad.Faction!=owner||
                   squad.Ai?.Contract is not null||!squad.Members.Contains(c.IdOf(liveWorkerSlot))||(paidActive&&!CivilianDuty(npc,squad)))
                {End("exact eligible native assignment not resolved live",w.Tick);return;}
                var candidate=c.IdOf(liveWorkerSlot);
                if(jobTick==0)
                {
                    worker=candidate;workerSquad=npc.SquadId;workerRecord=npc.RecordId;jobTick=w.Tick;
                    log($"FLOUR_OBS052_ASSIGN tick={jobTick} fed={fedId} actor={worker} squad={workerSquad} record={workerRecord}");
                }
                else if(candidate!=worker||npc.SquadId!=workerSquad||npc.RecordId!=workerRecord)
                {End("native job actor identity changed",w.Tick);return;}
                if(npc.Operating&&!CarrySystem.Asleep(c,liveWorkerSlot)&&
                   npc.Running is {Row:TaskType.OperateMachinery,Site:var chosen}&&chosen==fedId&&
                   npc.Running.Source.ToString()=="Job"&&fed.Operators==1)
                    workSamples++;
            }
            else if(jobTick!=0){End("native job lost",w.Tick);return;}
            if(product.Count==1)
            {
                if(workSamples<2||armJobs!=1||raw>=Epsilon)
                {End("flour appeared without verified exact native work and input exhaustion",w.Tick);return;}
                if(outputTick==0)
                {
                    outputTick=w.Tick;
                    log(FormattableString.Invariant($"FLOUR_OBS052_OUTPUT tick={outputTick} fed={fedId} worker={worker} wheat={raw:R} flour=1 sku={Flour} controlFlour=0"));
                }
                if(w.Tick-outputTick>=1800)End("one native flour and no duplicate in guarded window",w.Tick,true);
            }
            else if(outputTick!=0){End("observed product disappeared",w.Tick);return;}
            if(w.Tick>=nextSample)
            {
                nextSample=w.Tick+900;
                log(FormattableString.Invariant($"FLOUR_OBS052_SAMPLE tick={w.Tick} wheat={raw:R} flour={product.Count} claims={armJobs} workSamples={workSamples}"));
            }
            if((jobTick==0&&(paidActive?w.GameHours>59.15:w.Tick-fedTick>=15000))||(jobTick!=0&&w.Tick-jobTick>=50000))
                End("native assignment/output timed out",w.Tick);
        }
    }
}
