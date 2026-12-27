using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Qa;

public sealed class CivicProductionFixture052 : IMod
{
    const string Town="155-rebirth-INGAME", Processor="1863-gamedata.base";
    const string Stone="1515-gamedata.base", Materials="580-gamedata.base";
    const string Slot="Bridge-QA-CivicProduction052";

    public void Initialize(ModContext ctx)
    {
        string? mode=Environment.GetEnvironmentVariable("LEB052_CIVIC_QA");
        if(mode is not ("seed" or "control" or "active") ||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw ||
           !Path.IsPathFullyQualified(raw))return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        string local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null || !string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(parent).StartsWith("Kenshi-CivicProduction052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(parent)||!Plain(profile))return;
        string folder=Path.Combine(profile,"save");
        string save=Path.Combine(folder,Slot);
        bool postLoad=Environment.GetEnvironmentVariable("LEB052_CIVIC_POSTLOAD")=="fixture";
        if(mode=="seed")
        {
            if(Directory.Exists(save))return;
            ctx.AddSystem("leb052-civic-qa-seed",_=>new Seed(ctx.Log,save,mode,postLoad),SystemAnchor.End);
            return;
        }
        if(!Plain(folder)||!Plain(save)||!OrdinaryFile(Path.Combine(save,"quick.save")))return;
        if(postLoad){ctx.AddSystem("leb052-civic-qa-postload",_=>new Seed(ctx.Log,save,mode,true),SystemAnchor.End);return;}
        if(
           !Id("LEB052_CIVIC_FED",out string fed)||!Id("LEB052_CIVIC_EMPTY",out string empty)||fed==empty)return;
        ctx.AddSystem("leb052-civic-qa-observe",_=>new Observe(ctx.Log,save,mode,fed,empty),SystemAnchor.End);
    }

    private static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    private static bool OrdinaryFile(string p)=>File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    private static bool Id(string key,out string id)
    {
        id=Environment.GetEnvironmentVariable(key)??"";
        return id.Length is >0 and <=180&&id.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.' or ':');
    }
    private static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;
    private static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
    private static bool NearbyPlayer(World w,Vector3 city)=>Enumerable.Range(0,w.Characters.HighWater).Any(i=>
        w.Characters.Cold(i) is {IsPlayer:true} && Vector2.DistanceSquared(Flat(w.Characters.Next[i].Position),Flat(city))<1100*1100);
    private static bool Recipe(Machine? m)=>m is {Data:{Unattended:false,IsProducer:true,IsResearch:false,IsFuelGenerator:false},
           Farm:null,Craft:null,Output:{} output,Inputs.Length:1}&&m.Inputs[0].Rate==2&&
           m.Inputs[0].Takes(Stone)&&output.Recipe.Item==Materials;
    private static bool Exact(World w,BuildSite? b,int town,int owner)=>
        b is {TownBuilt:true,Complete:true,Destroyed:false,Stowed:false}&&b.Record==Processor&&
        b.TownSiteIndex==town&&b.Owner==owner&&w.ActiveZones?.Contains(b.Zone)==true;
    private static float Input(Machine m)=>m.Inputs[0].Count+m.Inputs[0].Level;
    private static int Claims(World w,string key)
    {
        int n=0;
        for(int i=0;i<w.Characters.HighWater;i++)
            if(w.Characters.Cold(i) is {} c)n+=c.Jobs.Count(j=>j.Site==key);
        foreach(var group in w.Platoons.All)
            if(group.State.ToString()=="Unloaded"&&group.Stored is {} archived)
                foreach(var member in archived.Members)n+=member.Cold.Jobs.Count(j=>j.Site==key);
        return n;
    }

    // Mirror the production system's read-only physical eligibility gates. Never appoint.
    private static bool Eligible(World w,CharacterId who,int owner,out Vector3 at)
    {
        at=default;
        if(!w.Characters.TryResolveNext(who,out int i)||!w.Characters.IsAlive(who)||
           w.Characters.Cold(i) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
               Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} worker||
           worker.Faction!=owner||worker.Age<0.9f||worker.OrderQueue.Count!=0||worker.Operating||
           worker.Running?.Row.ToString() is not ("RelaxInTownPackage" or "StayInHome" or "Shopping")||
           !worker.Carrying.IsNone||!worker.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,i))return false;
        at=w.Characters.Next[i].Position;
        return w.ActiveZones?.Contains(WorldLayout.ZoneOf(at.X,at.Z))==true;
    }
    private static bool CanReachGate(World w,Vector3 from,Vector3 target)=>
        Vector3.DistanceSquared(from,target)<=250*250&&MathF.Abs(from.Y-target.Y)<=20&&
        string.Equals(w.Walkability.InteriorNear(from,8),w.Walkability.InteriorNear(target,8),StringComparison.Ordinal);
    private static CharacterId[] Civilians(World w,int owner)=>
        w.Squads.All.Where(s=>s.Faction==owner&&s.Shop is null&&s.Ai?.Contract is null)
         .OrderBy(s=>s.Id).SelectMany(s=>s.Members).Distinct().ToArray();

    sealed class Seed(Action<string> log,string save,string mode,bool postLoad):ITickSystem,IWorldReady
    {
        bool enabled,terminal;
        long next;
        Observe? observation;
        public void Ready(World w,bool fromSave)=>enabled=Local(w)&&
            (mode=="seed" ? !fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&!Directory.Exists(save) :
             postLoad&&fromSave&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase));
        void Fail(string reason){terminal=true;log((mode=="seed"?"CIVICQA052_SEED_END":"CIVICQA052_OBSERVE_END")+" pass=False "+reason);}
        public void SlowWorld(World w)
        {
            if(observation is {} live){live.SlowWorld(w);return;}
            if(!enabled||terminal||!Local(w)||w.Tick<1200||w.Tick<next)return;
            next=w.Tick+90;
            if(w.Tick>10500){Fail("no eligible town civilian and paired flat plots");return;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               w.SystemOf<ConstructionSystem>() is not {} c||c.Data(Processor) is not {} data||
               w.SystemOf<ProductionSystem>() is not {} system||!NearbyPlayer(w,town.Position))return;
            int owner=p.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction)return;
            int eligible=0;
            foreach(var who in Civilians(w,owner))
            {
                if(!Eligible(w,who,owner,out var from)||Vector3.DistanceSquared(from,town.Position)>600*600||
                   !string.IsNullOrEmpty(w.Walkability.InteriorNear(from,8)))continue;
                eligible++;
                var plots=Plots(w,from,town.Position);
                if(plots.Length!=2)continue;
                if(mode=="seed"&&postLoad){terminal=true;log($"CIVICQA052_SEED_END pass=True town={Town} eligibleNative={who} sites=0 input=0 noAssignment=True postLoadFixture=True tick={w.Tick}");return;}
                BuildSite Place(Vector3 at)
                {
                    var zone=WorldLayout.ZoneOf(at.X,at.Z);
                    var b=new BuildSite{Id=w.Buildings.NewId(zone,p.LevelBuildingIds),Record=data.Id,Name=data.Name,
                        Position=at,Rotation=Quaternion.Identity,Owner=owner,TownBuilt=true,TownSiteIndex=town.Index,
                        Town=-1,InNoTown=false,LevelTown=town.Town,Complete=true,Target=data.Target,Rate=data.Rate,Progress=data.Target,
                        Materials=data.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
                    w.Buildings.Add(b);
                    return b;
                }
                var a=Place(plots[0]);var b=Place(plots[1]);
                var fed=system.Ensure(w,a);var empty=system.Ensure(w,b);
                if(!Exact(w,a,town.Index,owner)||!Exact(w,b,town.Index,owner)||
                   !Recipe(fed)||!Recipe(empty)||Input(fed!)!=0||Input(empty!)!=0||
                   Claims(w,a.Id)!=0||Claims(w,b.Id)!=0||
                   fed!.Output!.Count!=0||empty!.Output!.Count!=0||fed.Operators!=0||empty.Operators!=0)
                {Fail("new test stations did not satisfy recipe, empty or no-job gates");return;}
                fed.Inputs[0].Count=2;  // Fixture-only initial supply; no receipt or real supply claim.
                terminal=true;
                if(mode!="seed")
                {
                    log($"CIVICQA052_POSTLOAD pass=True mode={mode} fed={a.Id} empty={b.Id} input=2/0 output=0/0 jobs=0/0 staging=debug-input-no-supply");
                    observation=new Observe(log,save,mode,a.Id,b.Id);
                    observation.Ready(w,true);
                    return;
                }
                log(FormattableString.Invariant($"CIVICQA052_SEED_END pass=True town={Town} fed={a.Id} empty={b.Id} eligibleNative={who} input=2/0 output=0/0 jobs=0/0 staging=debug-stations-and-input noAssignment=True tick={w.Tick}"));
                return;
            }
            if(w.Tick%900<90)log($"CIVICQA052_SEED_CENSUS tick={w.Tick} eligibleOutdoor={eligible}");
        }
    }

    private static Vector3[] Plots(World w,Vector3 from,Vector3 town)
    {
        var a=Flat(from);var result=new System.Collections.Generic.List<Vector3>(2);
        foreach(float dist in new[]{86f,110f,140f,165f,194f,218f})
        for(int j=0;j<12;j++)
        {
            float angle=j*MathF.PI/6;
            if(!WalkableSpots.Nearest(w.Walkability,a+dist*new Vector2(MathF.Cos(angle),MathF.Sin(angle)),out var p,14)||
               WalkableSpots.GroundLevel(w.Walkability,p) is not {} y||MathF.Abs(y-from.Y)>8||
               Vector2.DistanceSquared(p,Flat(town))>620*620||
               w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Y))!=true||
               !CanReachGate(w,from,new(p.X,y,p.Y))||
               w.Buildings.All.Any(b=>Vector2.DistanceSquared(Flat(b.Position),p)<58*58)||
               result.Any(b=>Vector2.DistanceSquared(Flat(b),p)<80*80))continue;
            bool clear=true;
            for(int i=1;i<=8;i++)
            {
                var q=Vector2.Lerp(a,p,i/8f);
                if(!w.Walkability.TryStand(q.X,q.Y,y,out float h)||MathF.Abs(h-y)>8||
                   !string.IsNullOrEmpty(w.Walkability.InteriorNear(new(q.X,h,q.Y),8))||
                   w.Buildings.All.Any(b=>Vector2.DistanceSquared(Flat(b.Position),q)<20*20))
                {clear=false;break;}
            }
            if(clear)result.Add(new(p.X,y,p.Y));
            if(result.Count==2)return result.ToArray();
        }
        return [];
    }

    sealed class Observe(Action<string> log,string save,string mode,string fedKey,string emptyKey):ITickSystem,IWorldReady
    {
        bool enabled,terminal;
        long next, nextSample, first, born, outputTick, samples;
        CharacterId worker=CharacterId.None;
        public void Ready(World w,bool fromSave)=>enabled=Local(w)&&fromSave&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        void End(string s){terminal=true;log("CIVICQA052_OBSERVE_END "+s);}
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<next)return;
            next=w.Tick+30;
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
               p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               !NearbyPlayer(w,town.Position))return;
            int owner=p.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction||
               !Exact(w,w.Buildings.Find(fedKey),town.Index,owner)||!Exact(w,w.Buildings.Find(emptyKey),town.Index,owner)||
               w.Machines.Find(fedKey) is not {} fed||w.Machines.Find(emptyKey) is not {} empty||
               !Recipe(fed)||!Recipe(empty))
            {if(w.Tick>=6200)End($"pass=False mode={mode} exact machines not loaded");return;}

            if(first==0)first=Math.Max(1,w.Tick);
            int jobs=Claims(w,fedKey),emptyJobs=Claims(w,emptyKey);
            float input=Input(fed),noInput=Input(empty);
            int output=fed.Output!.Count;
            if(jobs>1||emptyJobs!=0||!float.IsFinite(input)||input>2.001f||
              fed.Operators>1||output>1||noInput!=0||empty.Output!.Count!=0||empty.Operators!=0)
            {End(FormattableString.Invariant($"pass=False mode={mode} duplicate/refusal/stock mismatch jobs={jobs}/{emptyJobs} input={input:R}/{noInput:R} output={output}/{empty.Output?.Count}"));return;}
            if(mode=="control")
            {
                if(jobs!=0||fed.Operators!=0||output!=0||input<1.999f)
                {End(FormattableString.Invariant($"pass=False mode=control virgin cold baseline mismatch jobs={jobs} input={input:R} output={output}"));return;}
                bool eligible=Civilians(w,owner).Any(id=>Eligible(w,id,owner,out var at)&&CanReachGate(w,at,fed.Position));
                if(eligible&&born==0)born=w.Tick;
                if(born!=0&&w.Tick-born>=1800)
                    End($"pass=True mode=control fed={fedKey} empty={emptyKey} input=2/0 output=0/0 jobs=0/0 eligibleObserved=True writes=False");
                else if(w.Tick-first>=8400)End("pass=False mode=control no eligible native civilian witnessed");
                return;
            }

            var found=Civilians(w,owner).Where(who=>w.Characters.TryResolveNext(who,out int slot)&&w.Characters.IsAlive(who)&&
                 w.Characters.Cold(slot) is {IsPlayer:false} npc&&npc.Faction==owner&&npc.Jobs.Count(j=>j.Site==fedKey)==1).Take(2).ToArray();
            if(jobs==1&&found is [var admitted])
            {
                if(worker.IsNone)
                {
                    worker=admitted;born=w.Tick;
                    log($"CIVICQA052_ASSIGN_WITNESS tick={born} fed={fedKey} worker={worker} jobs=1/0 observerWrites=False");
                }
                else if(worker!=admitted)
                {End("pass=False mode=active changed native job holder");return;}
                if(w.Characters.TryResolveNext(worker,out int i)&&w.Characters.Cold(i) is {} live&&
                   live.Operating&&live.Running is {Row:TaskType.OperateMachinery,Site:var chosen}&&chosen==fedKey&&
                   live.Running.Source.ToString()=="Job"&&fed.Operators==1)samples++;
            }
            else if(!worker.IsNone)
            {End("pass=False mode=active exact assignment lost before no-duplicate window");return;}
            if(output==1)
            {
                if(samples==0||input>=0.031f||jobs!=1)
                {End("pass=False mode=active output without witnessed NPC work, input exhaustion and exact job");return;}
                if(outputTick==0)outputTick=w.Tick;
                if(w.Tick-outputTick>=1800)
                {
                    End(FormattableString.Invariant($"pass=True mode=active fed={fedKey} empty={emptyKey} worker={worker} jobs=1/0 input={input:R}/0 output=1/0 workSamples={samples} noDuplicateTicks={w.Tick-outputTick} writes=False"));
                    return;
                }
            }
            else if(outputTick!=0)
            {End("pass=False mode=active physical output disappeared during observation");return;}
            if(w.Tick>=nextSample)
            {
                nextSample=w.Tick+1800;
                log(FormattableString.Invariant($"CIVICQA052_SAMPLE mode=active tick={w.Tick} jobs={jobs}/0 raw={input:R}/0 output={output}/0 workSamples={samples}"));
            }
            if((worker.IsNone&&w.Tick-first>=10500)||(!worker.IsNone&&w.Tick-born>=45000))
                End($"pass=False mode=active qualification deadline jobs={jobs} workSamples={samples}");
        }
    }
}