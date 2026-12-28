using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed partial class NativeHolyFarm052 : IMod
{
    const string Town="7-Newwworld-INGAME", TownRecord="18024-Newwworld.mod", Faction="1083-gamedata.base";
    const string Slot="Bridge-QA-HolyFarm052", WheatFarm="40548-small_changes_otto.mod", Wheat="1913-gamedata.base", Water="1914-gamedata.base";
    const string WellKey="24.25:2948-Newwworld-INGAME", WellRecord="1921-gamedata.base";
    static readonly JsonSerializerOptions TraceJson=new(){NumberHandling=JsonNumberHandling.AllowNamedFloatingPointLiterals};
    static string Json<T>(T value)=>JsonSerializer.Serialize(value,TraceJson);
    static readonly string[] Fields=["24.25:2742-Newwworld-INGAME","24.25:2745-Newwworld-INGAME","24.25:2748-Newwworld-INGAME"];

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_MODE") is not {} mode ||
           mode is not ("fresh" or "copy" or "cold-archive" or "offscreen" or "remote-focus") ||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw ||
           !Path.IsPathFullyQualified(raw))return;
        try
        {
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
            string? parent=Path.GetDirectoryName(profile);
            string top=Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if(mode=="remote-focus"&&(parent is null||!string.Equals(
                Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_LAB_ROOT"),@"D:\Kenshi-LEB-Test",StringComparison.OrdinalIgnoreCase)))return;
            if((mode is "offscreen" or "remote-focus")&&parent is not null&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_LAB_ROOT") is {} rawLab)
            {
                if(!Path.IsPathFullyQualified(rawLab)||Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||
                   !Path.IsPathFullyQualified(rawGame))return;
                var lab=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawLab));
                var runs=Path.Combine(lab,"runs");
                var ownedGame=Path.Combine(parent,"game");
                var sentinel=Path.Combine(lab,"checkpoint","test-file-fingerprints.json");
                if(Path.GetFileName(lab)!="Kenshi-LEB-Test"||!File.Exists(sentinel)||
                   !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame)),ownedGame,StringComparison.OrdinalIgnoreCase)||
                   !string.Equals(Path.GetDirectoryName(parent),runs,StringComparison.OrdinalIgnoreCase)||
                   !new[]{lab,runs,ownedGame,Path.GetDirectoryName(sentinel)!,sentinel}.All(x=>
                      (File.GetAttributes(x)&FileAttributes.ReparsePoint)==0))return;
                top=runs;
            }
            if(string.IsNullOrEmpty(top)||parent is null||Path.GetFileName(profile)!="profile"||
               !Path.GetFileName(parent).StartsWith("Kenshi-HolyFarm052-Run-",StringComparison.Ordinal)||
               !string.Equals(Path.GetDirectoryName(parent),top,StringComparison.OrdinalIgnoreCase)||
               (File.GetAttributes(parent)&FileAttributes.ReparsePoint)!=0||
               (File.GetAttributes(profile)&FileAttributes.ReparsePoint)!=0)return;
            var slot=Path.Combine(profile,"save",Slot);
            if(mode is "copy" or "cold-archive")
            {
                string save=Path.Combine(slot,"quick.save");
                if(!File.Exists(save)||new[]{Path.Combine(profile,"save"),slot,save}.Any(
                   x=>(File.GetAttributes(x)&FileAttributes.ReparsePoint)!=0))return;
            }
            if(mode=="cold-archive")
            {
                if(!int.TryParse(Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_EXPECTED_WHEAT"),
                    System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out int expected)
                    ||expected is <1 or >4096)return;
                ctx.AddSystem("leb-native-holy-farm-cold-052",_=>new ColdArchive(ctx.Log,slot,expected),SystemAnchor.End);
                return;
            }
            if(mode=="remote-focus"&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_NAV_PRIME")=="1")
            {
                ctx.AddSystem("leb-native-holy-farm-nav-prime-052",_=>new RoadCachePrime(ctx.Log),SystemAnchor.End);
                return;
            }
            if(mode is "offscreen" or "remote-focus")
            {
                FocusRelay? relay=null;
                if(mode=="remote-focus"&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_NATIVE_FOCUS")=="1")
                {
                    relay=new();
                    ctx.AddConsoleCommand("leb-holy-farm-sector","leb-holy-farm-sector <farm|return>",
                        "Exact isolated QA native focus command; phase-gated, not an arbitrary camera target.",relay.Request);
                }
                bool waitForRain=mode=="remote-focus"&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_WAIT_RAIN")=="1";
                if(waitForRain&&relay is null)return;
                if(mode=="remote-focus"&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_NAV_DIAG")=="1")
                {
                    FocusRelay? roadRelay=null;
                    if(Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_ROAD_PREWARM")=="1")
                    {
                        roadRelay=new("prewarm","road prewarm");
                        ctx.AddConsoleCommand("leb-holy-road-focus","leb-holy-road-focus <prewarm|return>",
                            "Single exact isolated QA adjacent native sector focus/return pair.",roadRelay.Request);
                    }
                    ctx.AddSystem("leb-native-holy-farm-road-nav-052",_=>new RoadNavDiagnostic(ctx.Log,roadRelay),SystemAnchor.End);
                }
                SouthRoad? south=null;
                if(mode=="remote-focus"&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_SOUTH_ROAD")=="1")
                {
                    var game=Environment.GetEnvironmentVariable("KENSHI_PATH");
                    if(game is null||SouthRoad.Open(ctx.Log,game) is not {} road)return;
                    south=road;
                }
                PostCombatTicket? continuation=null;
                if(south is not null&&relay is null&&!waitForRain&&
                   Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_POST_COMBAT")=="1")
                {
                    continuation=new(ctx.Log);
                    south.CaptureCombat=true;
                    ctx.AddConsoleCommand("leb-holy-farm-post-combat","leb-holy-farm-post-combat begin",
                        "Read-only one-shot exact southern continuation ticket.",continuation.Request);
                }
                ctx.AddSystem("leb-native-holy-farm-offscreen-052",_=>new Offscreen(ctx.Log,mode=="remote-focus",relay,waitForRain,south,continuation,
                    south is not null&&Environment.GetEnvironmentVariable("LEB052_HOLY_FARM_OBSERVE_ARM")=="1"),SystemAnchor.End);
                return;
            }
            ctx.AddSystem("leb-native-holy-farm-observe-052",_=>new Probe(ctx.Log,mode,slot),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        { ctx.Log("LEB_HOLY_FARM052 refused "+ex.GetType().Name); }
    }

    sealed class Sample
    {
        internal Machine? Machine;
        internal long PriorTick;
        internal long Harvested;
        internal long Output;
        internal bool LastStrictAssigned;
        internal CharacterId[] LastFarmers=[];
        internal int Witnesses;
    }

    sealed class Probe(Action<string> log,string mode,string slot) : ITickSystem,IWorldReady
    {
        const int Visits=300, ActorLimit=256;
        readonly Dictionary<string,Sample> samples=new(StringComparer.Ordinal);
        long next=180;
        long nearTick;
        int visits;
        bool permitted, announced, emittedWitness;
        public void Ready(World w,bool fromSave) => permitted = mode=="fresh"
            ? !fromSave && w.Start.SaveFolder is null
            : fromSave && string.Equals(w.Start.SaveFolder,slot,StringComparison.OrdinalIgnoreCase);
        static object Pt(Vector3 a)=>new{x=a.X,y=a.Y,z=a.Z};
        static Vector2 Flat(Vector3 a)=>new(a.X,a.Z);
        static bool WorkKey(TownBuilding? b,string key) =>
            b is {} && (b.Key==key || b.RuntimeKey==key || b.RuntimeKey=="townwork:"+key);
        static bool MachineKey(Machine m,string key)=>m.Site=="townwork:"+key;

        public void SlowWorld(World w)
        {
            if(!permitted||visits>=Visits||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
               w.Characters.Phase!=TablePhase.SlowWorld||
               w.SystemOf<PopulationSystem>()?.Data is not {} pop||w.ActiveZones is not {} active)return;
            next=w.Tick+300;
            var registry=pop.Sites.Where(s=>s.InstanceId==Town).Take(2).ToArray();
            if(registry is not [var site]||site.Record.Id!=TownRecord||pop.FactionId(pop.FactionOfSite(site.Index))!=Faction)
            {
                if(!announced){announced=true;log("LEB_HOLY_FARM052 blocked exact town or owner not registered");}
                return;
            }
            var owner=pop.FactionOfSite(site.Index);
            var chars=w.Characters;
            if(!Enumerable.Range(0,chars.HighWater).Any(i=>chars.Cold(i) is {IsPlayer:true}&&
                Vector2.DistanceSquared(Flat(chars.Next[i].Position),Flat(site.Position))<1500*1500))
            {
                if(!announced){announced=true;log("LEB_HOLY_FARM052 waiting for real player observer near XZ -36080 -30347");}
                return;
            }
            visits++;
            if(nearTick==0)nearTick=w.Tick;
            var actors=w.Squads.All.Where(s=>s.Faction==owner&&s.TemplateId is ("43928-rebirth.mod" or "43930-rebirth.mod"))
                .OrderBy(x=>x.Id).SelectMany(s=>s.Members.Select(a=>(s,a))).Take(ActorLimit).ToArray();
            var clocks=new{gameHours=w.GameHours,localHour=w.GameHours%24d,dawnSleepGate="leader sleep template 23–08; no change"};
            foreach(string key in Fields)
            {
                var layout=site.Buildings.Where(b=>WorkKey(b,key)&&b.BuildingId==WheatFarm&&b.OwnerFactionId==Faction&&!b.Destroyed&&!b.LevelDestroyed).Take(2).ToArray();
                if(layout is not [var field])
                {
                    samples.Remove(key);
                    log("LEB_HOLY_FARM052 missing "+Json(new{tick=w.Tick,key,reasons="native field identity/owner absent or ambiguous",actors=actors.Length}));
                    continue;
                }
                var matched=w.Machines.All.Where(m=>MachineKey(m,key)&&m.Data.Id==WheatFarm&&m.Farm is not null).Take(2).ToArray();
                var machine=matched.Length==1?matched[0]:null;
                var fieldActive=active.Contains(field.Zone);
                var fieldLoaded=w.LoadedZones?.Contains(field.Zone);
                var weather=w.Weather?.At(field.Position.X,field.Position.Z);
                var wet=weather?.Wetness;
                int assigned=0,awakeAssigned=0,strict=0,seen=0;
                var people=new List<object>();
                var actualFarmers=new List<CharacterId>();
                foreach(var (group,actor) in actors)
                {
                    if(!chars.TryResolveNext(actor,out var i)||!chars.IsAlive(actor)||
                       chars.Cold(i) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} c||
                       c.Faction!=owner||c.SquadId!=group.Id)continue;
                    var pos=chars.Next[i].Position;
                    if(Vector2.DistanceSquared(Flat(pos),Flat(site.Position))>=1500*1500)continue;
                    seen++;
                    var mind=c.Ai;
                    bool exact=WorkKey(mind?.WorkOperate,key);
                    bool post=WorkKey(mind?.WorkPost,key);
                    bool awake=!CarrySystem.Asleep(chars,i);
                    bool near=Vector3.DistanceSquared(pos,field.Position)<=85*85;
                    bool current=exact && mind is {WorkActive:true} && awake && near &&
                        c.Running?.Row!=TaskType.AutoLabouringMinesPretend &&
                        !c.InCombat&&!c.Fleeing&&!c.IsImprisoned&&c.Carrying.IsNone&&c.CarriedBy.IsNone;
                    if(exact)assigned++;
                    if(exact&&awake)awakeAssigned++;
                    if(current){strict++;actualFarmers.Add(actor);}
                    if((exact||post||current)&&people.Count<12)people.Add(new{
                        actor=actor.ToString(),group=group.Id,group.TemplateId,leader=group.Leader==actor,
                        awake,c.InCombat,c.Operating,task=c.Running?.Row.ToString(),mind?.WorkActive,
                        operate=mind?.WorkOperate?.Key,post=mind?.WorkPost?.Key,position=Pt(pos),near,
                        hunger=c.Medical?.Hunger,exact,current
                    });
                }
                var output=machine?.Output;
                bool exactOutput=output?.Recipe.Item==Wheat;
                long? units=exactOutput?output!.Count:null;
                var irrig=machine?.Inputs.Where(i=>i.Takes(Water)).Select(i=>new{i.Count,i.Level,i.Rate}).ToArray();
                var farm=machine?.Farm;
                if(machine is null || farm is null || !fieldActive || !exactOutput || !units.HasValue)
                    samples.Remove(key);
                else
                {
                    bool strong=strict>0 && machine.Active && (machine.Operators>0 || machine.LastOperators>0);
                    if(!samples.TryGetValue(key,out var prior)||!ReferenceEquals(prior.Machine,machine))
                    { prior=new(){Machine=machine};samples[key]=prior; }
                    var same=prior.LastFarmers.Intersect(actualFarmers).ToArray();
                    if(prior.PriorTick>0&&prior.LastStrictAssigned&&strong&&same.Length>0&&
                       farm.Harvested>prior.Harvested&&units.Value>prior.Output&&!emittedWitness)
                    {
                        emittedWitness=true;
                        prior.Witnesses++;
                        log("LEB_HOLY_FARM052 HARVEST_WITNESS "+Json(new{
                            tick0=prior.PriorTick,tick1=w.Tick,field=key,machine=machine.Site,awakeWorking=strict,overlappingActors=same.Select(id=>id.ToString()),
                            harvestedBefore=prior.Harvested,harvestedAfter=farm.Harvested,outputBefore=prior.Output,
                            outputAfter=units.Value,record=Wheat,clock=clocks,nativeOnly=true
                        }));
                    }
                    prior.PriorTick=w.Tick;prior.LastStrictAssigned=strong;prior.Harvested=farm.Harvested;prior.Output=units.Value;
                    prior.LastFarmers=actualFarmers.Distinct().ToArray();
                }
                log("LEB_HOLY_FARM052 field "+Json(new{
                    tick=w.Tick,nearTick,visit=visits,clock=clocks,key,fieldRecord=WheatFarm,fieldPosition=Pt(field.Position),
                    owner=Faction,fieldActive,fieldLoaded,machine=machine?.Site,machineMatches=matched.Length,
                    possibleAliases=machine is null?w.Machines.All.Where(m=>m.Data.Id==WheatFarm&&
                       Vector2.DistanceSquared(Flat(m.Position),Flat(field.Position))<30*30).Select(m=>m.Site).Take(4).ToArray():[],
                    phase=farm?.Status.ToString(),growth=farm?.Growth,harvested=farm?.Harvested,
                    harvestProgress=farm?.HarvestProgress,plants=farm?.Plants.Length,cropMatch=machine?.CropMatch,
                    yield=machine?.Yield,waterRate=machine?.WaterRate,wet,inputs=irrig,needsWater=machine?.HasEmptyInputs,
                    powered=machine?.HasPower,outputBlocked=machine?.OutputBlocked,outputRecord=output?.Recipe.Item,
                    units,operators=machine?.Operators,lastOperators=machine?.LastOperators,
                    rosterCandidates=actors.Length,seen,assigned,awakeAssigned,strict,workers=people
                }));
            }
            var well=site.Buildings.Where(b=>WorkKey(b,WellKey)&&b.BuildingId==WellRecord&&b.OwnerFactionId==Faction&&!b.Destroyed&&!b.LevelDestroyed).Take(2).ToArray();
            var wells=w.Machines.All.Where(m=>MachineKey(m,WellKey)&&m.Data.Id==WellRecord).Take(2).ToArray();
            var wellMachine=wells.Length==1?wells[0]:null;
            log("LEB_HOLY_FARM052 sources "+Json(new{
                tick=w.Tick,key=WellKey,nativeWellLayout=well.Length,machine=wellMachine?.Site,
                outputRecord=wellMachine?.Output?.Recipe.Item,water=wellMachine?.Output?.Recipe.Item==Water?wellMachine.Output.Count:(int?)null,
                witnessedHarvest=emittedWitness
            }));
        }
    }
}
