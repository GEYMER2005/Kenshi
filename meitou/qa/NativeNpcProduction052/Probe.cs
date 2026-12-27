using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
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

public sealed class NativeNpcProduction052 : IMod
{
    const string TownKey = "155-rebirth-INGAME", Processor = "1863-gamedata.base";
    const string RawStone = "1515-gamedata.base", BuildingMaterials = "580-gamedata.base";
    const string Slot = "Bridge-QA-NpcProduction052";

    public void Initialize(ModContext ctx)
    {
        var phase=Environment.GetEnvironmentVariable("LEB052_NPC_PRODUCTION");
        if(phase is not ("warm" or "cold") ||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} explicitProfile ||
           !Path.IsPathFullyQualified(explicitProfile)) return;
        var profile = Path.TrimEndingDirectorySeparator(Path.GetFullPath(explicitProfile));
        var parent = Path.GetDirectoryName(profile);
        var local = Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null || !string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase) ||
           !Path.GetFileName(parent).StartsWith("Kenshi-NpcProduction052-Run-",StringComparison.Ordinal) ||
           Path.GetFileName(profile)!="profile" ||
           !IsOrdinaryDirectory(parent) || !IsOrdinaryDirectory(profile)) return;
        var save = Path.Combine(profile,"save",Slot);
        string? proofSite=null;
        ulong proofActor=0;
        if(phase=="cold")
        {
            proofSite=Environment.GetEnvironmentVariable("LEB052_NPC_SITE");
            if(proofSite is null || proofSite.Length is <1 or >180 || proofSite.Any(ch=>!char.IsAsciiLetterOrDigit(ch)&&ch!='-'&&ch!='.'&&ch!=':') ||
                !ulong.TryParse(Environment.GetEnvironmentVariable("LEB052_NPC_ACTOR"),NumberStyles.None,CultureInfo.InvariantCulture,out proofActor) ||
                proofActor==0 || !IsOrdinaryDirectory(Path.Combine(profile,"save")) || !IsOrdinaryDirectory(save)) return;
        }
        else if(Directory.Exists(save)) return;
        ctx.AddSystem("leb052-npc-production-qa", _=>new Probe(ctx.Log,phase=="cold",save,proofSite,proofActor),SystemAnchor.End);
    }

    static bool IsOrdinaryDirectory(string p) => Directory.Exists(p) && (File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;

    sealed class Probe(Action<string> log,bool cold,string save,string? proofSite,ulong proofActor):ITickSystem,IWorldReady
    {
        bool enabled, terminal;
        string? site;
        ulong worker;
        long next, nextLog, nextCensus, assigned, sampleCount;
        int previousRaw=2;
        int? coldDiskOutput;
        string? lastColdEvidence;
        long bossFunds, workerFunds;
        CharacterId boss;
        void End(string text){terminal=true;log("NPCPROD052_END "+text);}
        public void Ready(World w,bool fromSave) =>
            enabled=w.Settings.Server is null && w.Players.Seats.Count==1 &&
                (cold ? fromSave && string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)
                      : !fromSave && w.Start.SaveFolder is null);

        public void SlowWorld(World w)
        {
            if(!enabled || terminal || w.Tick<next) return;
            next=w.Tick+30;
            if(w.SystemOf<PopulationSystem>()?.Data is not {} pd ||
               pd.Sites.Where(t=>t.InstanceId==TownKey).Take(2).ToArray() is not [{ } town]) return;
            int owner=pd.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction) return;
            if(!HasLocalPlayer(w,town.Position)) {if(w.Tick>6200)End("pass=False exact town has no nearby player observer");return;}
            if(cold) { CheckCold(w, town.Index, owner);return; }
            if(site is {} actual){ Observe(w,actual,town.Index,owner);return; }
            if(w.Tick is <1200) return;
            if(w.Tick>10500){End("pass=False no admissible local employer, civic worker or flat QA plot");return;}
            if(w.SystemOf<ConstructionSystem>() is not {} c || c.Data(Processor) is null ||
               w.SystemOf<ProductionSystem>() is not {} production) return;
            var townShops=w.Squads.All.Where(s=>s.Faction==owner&&s.Shop?.Building is {} shop &&
                s.Shop.Terms.Site==town.Index && town.Buildings.Any(b=>b.RuntimeKey==shop||b.Key==shop))
                .OrderBy(x=>x.Id).ToArray();
            // Native placed buildings use the town's FCS registry, not necessarily the
            // runtime TownSiteIndex used by town-owned constructed structures.
            BuildSite? FindNativeShop(string key)
            {
                var declarations=town.Buildings.Where(b=>b.RuntimeKey==key||b.Key==key).Take(2).ToArray();
                if(declarations.Length!=1)return null;
                string? runtime=declarations[0].RuntimeKey;
                var byOffer=w.Buildings.Find(key);
                var byRuntime=runtime is null ? null : w.Buildings.Find(runtime);
                return byOffer is not null && byRuntime is not null && !ReferenceEquals(byOffer,byRuntime) ? null : byRuntime??byOffer;
            }
            var physical=townShops.Select(s=>(Squad:s,Building:FindNativeShop(s.Shop!.Building!))).ToArray();
            // Employment here is not a payment or a warehouse claim. The immutable
            // station registry, exact shop terms, native faction and live actor in the
            // active town attest the test employer even if no dynamic BuildSite exists.
            var employers=physical.Where(e=>w.Characters.TryResolveNext(e.Squad.Leader,out var i) && w.Characters.IsAlive(e.Squad.Leader) &&
                w.Characters.Cold(i) is {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} &&
                Vector3.DistanceSquared(w.Characters.Next[i].Position,town.Position)<=1600*1600 &&
                w.ActiveZones?.Contains(WorldLayout.ZoneOf(w.Characters.Next[i].Position.X,w.Characters.Next[i].Position.Z))==true)
                .Select(e=>e.Squad).ToArray();
            bool census=w.Tick>=nextCensus;
            if(census)nextCensus=w.Tick+1200;
            if(employers.Length==0){if(census)log($"NPCPROD052_GATE tick={w.Tick} exactTownShops={townShops.Length} usableEmployers=0 physical={physical.Count(e=>e.Building is not null)} active={physical.Count(e=>e.Building is {} b && w.ActiveZones?.Contains(b.Zone)==true)} alive={townShops.Count(e=>w.Characters.IsAlive(e.Leader))}");return;}
            var payer=employers[0];
            int ready=0, civic=0, outdoors=0;
            var tasks=new System.Collections.Generic.Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var group in w.Squads.All.Where(s=>s.Faction==owner&&s.Id!=payer.Id&&s.Shop is null&&s.Ai?.Contract is null).OrderBy(s=>s.Id))
            foreach(var id in group.Members)
            {
                if(!w.Characters.TryResolveNext(id,out var i)||!w.Characters.IsAlive(id) ||
                    w.Characters.Cold(i) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                       Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} npc ||
                    npc.Faction!=owner || npc.Age<0.9f || npc.OrderQueue.Count!=0 || npc.Operating || !npc.Carrying.IsNone ||
                    !npc.CarriedBy.IsNone || CarrySystem.Asleep(w.Characters,i)) continue;
                ready++;
                string row=npc.Running?.Row.ToString()??"none";
                if(census){tasks.TryGetValue(row,out int n);tasks[row]=n+1;}
                if(row is not ("RelaxInTownPackage" or "StayInHome" or "Shopping")) continue;
                civic++;
                var origin=w.Characters.Next[i].Position;
                if(Vector3.DistanceSquared(origin,town.Position)>600*600 || w.Walkability.InteriorNear(origin,8) is not null) continue;
                outdoors++;
                if(
                   FindPlot(w,origin,town.Position) is not {} at) continue;
                // QA stages one completed station and one work batch. The fixture never advances work,
                // moves the NPC, modifies skills, writes output, or settles a payment.
                var before=w.Buildings.All.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
                c.Inputs(w,[new DebugPlacePlayerBuildings([
                    new PlannedBuilding(Processor,at,Quaternion.Identity){TownOwned=true}
                ]) {Tick=w.Tick}]);
                // The engine, not the fixture, fills site ownership and save metadata.
                // Do not repair a misclassified station or spawn another after failure.
                if(w.Buildings.All.Where(x=>!before.Contains(x.Id)&&x.Record==Processor&&
                        Vector3.DistanceSquared(x.Position,at)<=25).Take(2).ToArray() is not [{ } b] ||
                    !b.TownBuilt||!b.Complete||b.Destroyed||b.TownSiteIndex!=town.Index||b.Owner!=owner)
                {End("pass=False native debug station did not manifest in the exact town ownership");return;}
                var machine=production.Ensure(w,b);
                if(!ExactRecipe(machine) || machine!.Output!.Count!=0 || machine.Inputs[0].Count!=0 ||
                   machine.Inputs[0].Level>0 || machine.Operators!=0)
                {End("pass=False QA machine failed native recipe and empty-stock checks");return;}
                ulong lasting=w.LastingIds.GetOrGive(id).Value;
                if(lasting==0 || !PermaJobs.Add(npc,TaskType.OperateMachinery,new PermaJob(TaskType.OperateMachinery,b.Id)))
                {End("pass=False exact permanent job not admitted");return;}
                machine.Inputs[0].Count=2;
                site=b.Id;worker=lasting;assigned=w.Tick;boss=payer.Leader;
                bossFunds=payer.Money;workerFunds=group.Money;
                log($"NPCPROD052_ARM tick={assigned} town={TownKey} site={site} worker={worker} raw=2 output=0 stage=debug-input-no-supply");
                return;
            }
            if(census)log($"NPCPROD052_GATE tick={w.Tick} exactTownShops={townShops.Length} usableEmployers={employers.Length} ready={ready} civic={civic} outdoors={outdoors} tasks={string.Join(',',tasks.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>$"{x.Key}:{x.Value}"))}");
        }

        static bool HasLocalPlayer(World w,Vector3 position)=>
            Enumerable.Range(0,w.Characters.HighWater).Any(i=>w.Characters.Cold(i) is {IsPlayer:true}&&
              Vector2.DistanceSquared(Flat(w.Characters.Next[i].Position),Flat(position))<1100*1100);
        static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
        static bool ExactRecipe(Machine? m)=>m is {Data.Unattended:false,Data.IsProducer:true,Data.IsResearch:false,
              Data.IsFuelGenerator:false,Farm:null,Craft:null,Output:{} output,Inputs.Length:1} &&
              m.Inputs[0].Rate==2 && m.Inputs[0].Takes(RawStone) && output.Recipe.Item==BuildingMaterials;
        static Vector3? FindPlot(World w,Vector3 origin,Vector3 town)
        {
            var a=Flat(origin);
            foreach(float dist in new[]{86f,110f,140f,165f,194f,218f})
            for(int j=0;j<12;j++)
            {
                float angle=j*MathF.PI/6;
                if(!WalkableSpots.Nearest(w.Walkability,a+dist*new Vector2(MathF.Cos(angle),MathF.Sin(angle)),out var p,14) ||
                   WalkableSpots.GroundLevel(w.Walkability,p) is not {} y || MathF.Abs(y-origin.Y)>8 ||
                   Vector2.DistanceSquared(p,Flat(town))>620*620 ||
                   w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Y))!=true ||
                   w.Walkability.InteriorNear(new(p.X,y,p.Y),8) is not null ||
                   w.Buildings.All.Any(b=>Vector2.DistanceSquared(Flat(b.Position),p)<58*58)) continue;
                bool clear=true;
                for(int i=1;i<=8;i++)
                {
                    var q=Vector2.Lerp(a,p,i/8f);
                    if(!w.Walkability.TryStand(q.X,q.Y,y,out float h)||MathF.Abs(h-y)>8 ||
                       w.Walkability.InteriorNear(new(q.X,h,q.Y),8) is not null ||
                       w.Buildings.All.Any(b=>Vector2.DistanceSquared(Flat(b.Position),q)<20*20))
                    {clear=false;break;}
                }
                if(clear)return new(p.X,y,p.Y);
            }
            return null;
        }

        void Observe(World w,string key,int town,int owner)
        {
            if(w.Tick-assigned>42000){End($"pass=False elapsed={w.Tick-assigned} workSamples={sampleCount}");return;}
            if(w.Buildings.Find(key) is not {TownBuilt:true,Complete:true,Destroyed:false} b ||
               b.Owner!=owner || b.TownSiteIndex!=town || b.Record!=Processor || w.ActiveZones?.Contains(b.Zone)!=true ||
               w.Machines.Find(key) is not {} m || !ExactRecipe(m))
            {End("pass=False changed or inactive exact town machine");return;}
            var who=w.LastingIds.Find(new(worker));
            if(who.IsNone||!w.Characters.TryResolveNext(who,out int i)||!w.Characters.IsAlive(who)||
               w.Characters.Cold(i) is not {IsPlayer:false} npc || npc.Faction!=owner ||
               !w.Characters.TryResolveNext(boss,out int bslot) || w.Characters.Cold(bslot) is not {} payer ||
               w.Squads.Find(payer.SquadId)?.Money!=bossFunds || w.Squads.Find(npc.SquadId)?.Money!=workerFunds)
            {End("pass=False identity or native purse changed");return;}
            if(npc.Operating && npc.Running is {Row:TaskType.OperateMachinery,Site:var chosen} && chosen==key &&
               npc.Running.Source.ToString()=="Job" && m.Operators==1) sampleCount++;
            var input=m.Inputs[0];
            float remaining=input.Count+input.Level;
            if(input.Count>previousRaw || remaining>2.001f || m.Output!.Count>1 || m.Operators>1)
            {End("pass=False unexpected stock or additional operator");return;}
            previousRaw=input.Count;
            if(m.Output.Count==1)
            {
                End(FormattableString.Invariant($"pass={sampleCount>0&&remaining<0.031f} warm=True town={TownKey} site={key} worker={worker} workSamples={sampleCount} raw={remaining:R} output=1 tick={w.Tick}"));
                return;
            }
            if(w.Tick>=nextLog)
            {
                nextLog=w.Tick+900;
                log(FormattableString.Invariant($"NPCPROD052_SAMPLE tick={w.Tick} samples={sampleCount} raw={remaining:R} output=0 operators={m.Operators} task={npc.Running?.Row}"));
            }
        }

        void CheckCold(World w,int town,int owner)
        {
            if(w.Tick<200)return;
            var who=w.LastingIds.Find(new(proofActor));
            if(proofSite is not {} key || w.Buildings.Find(key) is not {TownBuilt:true,Complete:true,Destroyed:false} b ||
               b.Owner!=owner || b.TownSiteIndex!=town || b.Record!=Processor ||
               w.Machines.Find(key) is not {} m || !ExactRecipe(m) || who.IsNone ||
               !w.Characters.TryResolveNext(who,out int i) || w.Characters.Cold(i) is not {IsPlayer:false} npc || npc.Faction!=owner)
            {if(w.Tick>=6200)End("pass=False cold scope, output machine or native identity did not resolve");return;}
            if(coldDiskOutput is null)
            {
                try
                {
                    var native=SaveGame.Load(save);
                    if(!native.Zones.TryGetValue(b.Zone,out var z)||
                       z.BuildingList?.Instances.Where(e=>e.Id==key&&e.Target==Processor).Take(2).ToArray() is not [{ } row])
                    {End("pass=False no exact persisted town-built machine");return;}
                    coldDiskOutput=z.File.Records.Where(x=>row.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
                        .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(x=>x.Section=="out"&&x.BaseId==BuildingMaterials).Sum(x=>x.Quantity);
                }
                catch(Exception e) when(e is IOException or ArgumentException or InvalidOperationException)
                {End("pass=False disk witness unavailable: "+e.GetType().Name);return;}
            }
            var assignments=npc.Jobs.Count(job=>job.Site==key);
            float remaining=m.Inputs[0].Count+m.Inputs[0].Level;
            int workerOutput=npc.Inventory?.All().Where(x=>x.Record==BuildingMaterials).Sum(x=>x.Quantity)??0;
            var state=FormattableString.Invariant($"site={key} worker={proofActor} exactAssignments={assignments} raw={remaining:R} output={m.Output?.Count} diskOutput={coldDiskOutput} workerOutput={workerOutput}");
            if(state!=lastColdEvidence){log($"NPCPROD052_COLD_WITNESS tick={w.Tick} {state}");lastColdEvidence=state;}
            bool pass=assignments==1&&m.Output!.Count==1&&remaining<0.031f&&coldDiskOutput==1;
            if(pass||w.Tick>=6200||coldDiskOutput!=1)
                End($"pass={pass} cold=True {state} writes=False");
        }
    }
}
