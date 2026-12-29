using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Experimental, exact QA-save opt-in. Assigns real native jobs to existing
// civilian NPCs and loaded town processors only. Never starts plants, spawns
// people/goods, pays wages, changes contracts, or advances work itself.
internal sealed class NativeCivicProduction052(string save, IReadOnlySet<string> allowed, IReadOnlySet<string>? allowedSites, Action<string> log, string? flourGate=null)
    : ITickSystem, IWorldReady
{
    internal sealed record Config(bool Enabled,string SaveFolder,string[] Towns,string[]? Sites=null,bool PaidFlourActiveQa=false,bool AuthoredContactQa=false,string? AuthoredSaveSha256=null);
    private static StringComparison Compare=>OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    private static string? ExactQaSave(string? raw,string modFolder,bool authoredContact=false)
    {
        if(string.IsNullOrWhiteSpace(raw)||!Path.IsPathFullyQualified(raw))return null;
        string path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var root=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(!Path.GetFileName(path).StartsWith("Bridge-QA-",StringComparison.Ordinal))return null;
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,Compare))
        {
            if(Environment.GetEnvironmentVariable("LEB052_CIVIC_LAB_ROOT") is not {} rawLab||
               !Path.IsPathFullyQualified(rawLab)||!Path.IsPathFullyQualified(modFolder))return null;
            var lab=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawLab));
            var runs=lab;
            var run=Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(path)));
            var checkpoint=Path.Combine(lab,"checkpoint","test-file-fingerprints.json");
            if(Path.GetFileName(lab)!="Kenshi-LEB-Test"||Path.GetFileName(path)!=(authoredContact?"Bridge-QA-CivicAuthored052":"Bridge-QA-FlourInput052")||run is null||
               !Path.GetFileName(run).StartsWith(authoredContact?"CivicAuthored052-Run-":"Flour052-Run-",StringComparison.Ordinal)||
               !string.Equals(Path.GetDirectoryName(run),runs,Compare)||
               !string.Equals(Path.GetDirectoryName(path),Path.Combine(run,"profile","save"),Compare)||
               !string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(modFolder)),Path.Combine(run,"game","mods","LivingEconomyBridge"),Compare)||
               !File.Exists(checkpoint)||
               new[]{lab,Path.GetDirectoryName(checkpoint)!,checkpoint}.Any(p=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0))return null;
            root=runs;
        }
        // Do not enroll an ordinary or shared save hidden behind a junction.
        for(string? p=path;!string.Equals(p,root,Compare);p=Path.GetDirectoryName(p))
            if(p is null||!Directory.Exists(p)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return null;
        var file=Path.Combine(path,"quick.save");
        return File.Exists(file)&&(File.GetAttributes(file)&FileAttributes.ReparsePoint)==0?path:null;
    }

    internal static void Register(ModContext context)
    {
        string file=Path.Combine(context.Folder,"civic-production052.json");
        if(!File.Exists(file))return;
        try
        {
            if(new FileInfo(file).Length is <=0 or >8192)throw new InvalidDataException("Config must be 1..8192 bytes.");
            var c=JsonSerializer.Deserialize<Config>(File.ReadAllText(file),new JsonSerializerOptions {
                RespectRequiredConstructorParameters=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
            });
            if(c is null||!c.Enabled)return;
            if(ExactQaSave(c.SaveFolder,context.Folder,c.AuthoredContactQa) is not {} scope||c.Towns is not {Length:>0 and <=24}||
               c.Towns.Any(t=>string.IsNullOrWhiteSpace(t)||t.Length>180||t.Any(char.IsControl))||
               c.Towns.Distinct(StringComparer.Ordinal).Count()!=c.Towns.Length)
                throw new InvalidDataException("Specify one exact copied QA save and distinct native town instances.");
            if(c.Sites is {} sites&&(sites.Length is <1 or >64||sites.Any(static k=>string.IsNullOrWhiteSpace(k)||k.Length>200||k.Any(char.IsControl))||sites.Distinct(StringComparer.Ordinal).Count()!=sites.Length))
                throw new InvalidDataException("Sites must be exact distinct native producer identities.");
            if(Path.GetFileName(scope)=="Bridge-QA-FlourInput052"&&c.Sites is not {Length:1})
                throw new InvalidDataException("A flour lane must name the one authorized fed silo, never the control twin.");
            if(c.AuthoredContactQa)
            {
#if CIVIC_AUTHORED_CONTACT_QA
                if(c.PaidFlourActiveQa||c.Towns.Length!=1||c.Sites is {Length:not 1}||
                   !NativeCivicAuthoredContact052.ExactScope(scope,context.Folder,c.AuthoredSaveSha256))throw new InvalidDataException("Exact authored contact QA scope required.");
                context.AddSystem("leb052-authored-contact-qa",_=>new NativeCivicAuthoredContact052(scope,c.Towns[0],c.Sites?.Single(),context.Log),SystemAnchor.End);
                return;
#else
                throw new InvalidDataException("Authored contact QA is not compiled into this package.");
#endif
            }
            string? flourGate=null;
            if(c.PaidFlourActiveQa)
            {
#if CIVIC_PAID_FLOUR_QA
                if(!PaidFlourScope(scope,context.Folder,c))throw new InvalidDataException("Exact paid flour QA scope/proof is absent.");
                flourGate=Path.Combine(context.Folder,"flour-active-paid.ack");
#else
                throw new InvalidDataException("Paid flour acceptance is not compiled into this package.");
#endif
            }
            var towns=c.Towns.ToHashSet(StringComparer.Ordinal);
            var allowedSites=c.Sites?.ToHashSet(StringComparer.Ordinal);
            context.AddSystem("leb052-civic-production",_=>new NativeCivicProduction052(scope,towns,allowedSites,context.Log,flourGate),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
        {context.Log("LEB052 civic production not armed: "+ex.Message);}
    }

#if CIVIC_PAID_FLOUR_QA
    private const string FlourSeed="2DB8202482059E4C2CD780F0B25AB11007869F3BA9108A9078BD40E79C99FB91";
    private const string FlourControl="D0DD5D8F475AF2790625CC9E5B352167D3529E1573750B8765092499E2EB8897";
    private const string FlourFed="1-zone43.11-INGAME", FlourTwin="2-zone43.11-INGAME";
    private static bool HashExact(string file,string expected)
    {
        if(!File.Exists(file)||(File.GetAttributes(file)&FileAttributes.ReparsePoint)!=0)return false;
        using var stream=File.OpenRead(file);
        return Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(stream))==expected;
    }
    private static bool PaidFlourScope(string scope,string folder,Config c)
    {
        const string lab=@"D:\Kenshi-LEB-Test";
        var run=Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(scope)));
        return run is not null&&string.Equals(Path.GetDirectoryName(run),lab,Compare)&&
            Path.GetFileName(run).StartsWith("Flour052-Run-",StringComparison.Ordinal)&&Path.GetFileName(run).EndsWith("-active",StringComparison.Ordinal)&&
            string.Equals(scope,Path.Combine(run,"profile","save","Bridge-QA-FlourInput052"),Compare)&&
            string.Equals(folder,Path.Combine(run,"game","mods","LivingEconomyBridge"),Compare)&&
            (File.GetAttributes(folder)&FileAttributes.ReparsePoint)==0&&
            c.Towns is ["155-rebirth-INGAME"]&&c.Sites is [FlourFed]&&
            HashExact(Path.Combine(scope,"quick.save"),FlourSeed)&&
            HashExact(Path.Combine(folder,"flour-control-proof.json"),FlourControl)&&
            !File.Exists(Path.Combine(folder,"flour-active-paid.ack"));
    }
    private static bool SecurityTask(TaskType t)=>t is TaskType.PatrolTown or TaskType.Patrol or TaskType.ManTheGate
        or TaskType.StandAtGuardNodeHomebuilding or TaskType.StandAtGuardNodeHometownOutside
        or TaskType.StandAtGuardNodeHomebuildingIndoorsOnly or TaskType.StandAtBuildingGuardNode
        or TaskType.StandAtBuildingDefensiveNode or TaskType.ArrestTarget or TaskType.ArrestTargetsCarriedPerson
        or TaskType.ManATurret or TaskType.ManATurretOnBuilding or TaskType.RaidTown or TaskType.AttackTown;
    private static bool FlourCivilian(CharacterCold npc,global::Meitou.Simulation.Factions.Squad squad)=>
        npc.NpcClass==FundamentalType.Civilian&&squad is {Shop:null,HomeBuilding:{}}&&
        squad.Ai?.Contract is null&&(npc.Ai?.Duty is not {} duty||!SecurityTask(duty.Task.Type))&&
        (squad.Ai is not {} ai||!ai.Packages.SelectMany(p=>p.Package.Roles).SelectMany(r=>r)
                        .Any(g=>SecurityTask(g.Task.Type)));
    private bool receiptAccepted, flourPosted;
    private bool PaidReceipt(World w, Machine machine,int town,int owner)
    {
        if(flourGate is null||flourPosted||w.GameHours>59.15||machine.Site!=FlourFed||machine.Data.Id!="1930-gamedata.base"||
           machine.Inputs is not [{Count:10,Level:0,Rate:10} grain]||!grain.Takes("1913-gamedata.base")||
           !machine.HasPower||machine.Output is not {Count:0,Progress:0,Recipe.Item:"1932-gamedata.base"}||
           w.Buildings.Find(FlourTwin) is not {Complete:true,Destroyed:false,TownBuilt:true,Record:"1930-gamedata.base"} twin||
           twin.TownSiteIndex!=town||twin.Owner!=owner||
           w.Machines.Find(FlourTwin) is not {Operators:0,Inputs:[{Count:0,Level:0}],Output:{Count:0,Progress:0}})return false;
        if(receiptAccepted)return true;
        try
        {
            if(!File.Exists(flourGate)||(File.GetAttributes(flourGate)&FileAttributes.ReparsePoint)!=0||
               new FileInfo(flourGate).Length is <=0 or >512)return false;
            var rows=File.ReadAllLines(flourGate);
            if(rows is not ["LEB052-QA-FLOUR-PAID-V1",FlourSeed,FlourControl,FlourFed,FlourTwin,"400",var tick]||
               !long.TryParse(tick,System.Globalization.NumberStyles.None,System.Globalization.CultureInfo.InvariantCulture,out long t)||
               t<1||t>20000||w.Tick<t||w.Tick-t>900)return false;
            receiptAccepted=true;
            log($"LEB052 civic production QA: paid flour receipt accepted; fed={FlourFed}; cost=400; input=10; observerTick={t}; tick={w.Tick}");
            return true;
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException){return false;}
    }
#endif

    private bool enabled;
    private long next;
    public void Ready(World w,bool fromSave)
    {
#if !CIVIC_PAID_FLOUR_QA
        if(flourGate is not null)return;
#endif
        enabled=fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&
            string.Equals(w.Start.SaveFolder,save,Compare);
        if(enabled)log("LEB052 civic production QA: exact scope armed; native jobs only, no supply or payment.");
    }

    public void SlowWorld(World w)
    {
        if(!enabled||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
           w.ActiveZones is not {} zones||w.SystemOf<PopulationSystem>()?.Data is not {} pop||
           !string.Equals(w.Start.SaveFolder,save,Compare))return;
        next=w.Tick+300;
        var chars=w.Characters;

        // Native job rows survive cold load; look at both live and archived
        // rows so a worker outside the active area does not cause a replacement.
        var claimed=new HashSet<string>(StringComparer.Ordinal);
        void Seen(CharacterCold c)
        {
            foreach(var job in c.Jobs)
                if(!string.IsNullOrEmpty(job.Site))claimed.Add(job.Site);
        }
        for(int i=0;i<chars.HighWater;i++)
            if(chars.Cold(i) is {} c)Seen(c);
        foreach(var group in w.Platoons.All)
            if(group.Stored is {} archive)
                foreach(var member in archive.Members)Seen(member.Cold);

        var towns=pop.Sites.Where(t=>t.InstanceId is {} id&&allowed.Contains(id))
            .GroupBy(t=>t.InstanceId,StringComparer.Ordinal).Where(g=>g.Count()==1)
            .Select(g=>g.Single()).OrderBy(t=>t.Index).ToDictionary(t=>t.Index);
        if(towns.Count==0)return;
        var staffedTowns=new HashSet<int>();
        foreach(var siteId in claimed)
            if(w.Buildings.Find(siteId) is {TownBuilt:true} existing&&towns.ContainsKey(existing.TownSiteIndex)&&
               w.Machines.Find(siteId) is {Data:{IsProducer:true,Unattended:false}})
                staffedTowns.Add(existing.TownSiteIndex);

        // At most one new station assignment per enrolled town; exclude
        // farms, crafting, storage and automatic machines until qualified separately.
        foreach(var machine in w.Machines.All.OrderBy(m=>m.Site,StringComparer.Ordinal))
        {
            if(claimed.Contains(machine.Site)||(allowedSites is not null&&!allowedSites.Contains(machine.Site))||
               w.Buildings.Find(machine.Site) is not {Complete:true,Destroyed:false,TownBuilt:true,Stowed:false} station||
               !zones.Contains(station.Zone)||staffedTowns.Contains(station.TownSiteIndex)||
               !towns.TryGetValue(station.TownSiteIndex,out var town)||
               station.Owner!=pop.FactionOfSite(town.Index)||station.Owner==w.Player.Faction||
               machine is not {Operators:0,Data:{Unattended:false,IsProducer:true,IsResearch:false,IsFuelGenerator:false},
                    Farm:null,Craft:null,Output:{Count:0}}||machine.Data.MaxOperators<1||
               !CivicInputGate052.Ready(machine.Inputs.Select(x=>new CivicInputGate052.Input(x.Rate,x.Count,x.Level))))
                continue;
#if CIVIC_PAID_FLOUR_QA
            if(flourGate is not null&&!PaidReceipt(w,machine,town.Index,station.Owner))continue;
#endif
            bool posted=false;
            foreach(var team in w.Squads.All.Where(s=>s.Faction==station.Owner&&s.Shop is null&&s.Ai?.Contract is null).OrderBy(s=>s.Id))
            {
                foreach(var who in team.Members)
                {
                    if(!chars.TryResolveNext(who,out int i)||!chars.IsAlive(who)||
                       chars.Cold(i) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                            Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} worker||
                       worker.Faction!=station.Owner||worker.Age<0.9f||worker.OrderQueue.Count!=0||worker.Operating||
                       worker.Running?.Row.ToString() is not ("RelaxInTownPackage" or "StayInHome" or "Shopping")||
                       !worker.Carrying.IsNone||!worker.CarriedBy.IsNone||CarrySystem.Asleep(chars,i))continue;
#if CIVIC_PAID_FLOUR_QA
                    if(flourGate is not null&&!FlourCivilian(worker,team))continue;
#endif
                    var at=chars.Next[i].Position;
                    if(!zones.Contains(WorldLayout.ZoneOf(at.X,at.Z))||Vector3.DistanceSquared(at,station.Position)>250*250||
                       MathF.Abs(at.Y-station.Position.Y)>20||
                       !string.Equals(w.Walkability.InteriorNear(at,8),w.Walkability.InteriorNear(station.Position,8),StringComparison.Ordinal))
                        continue;
                    if(!PermaJobs.Add(worker,TaskType.OperateMachinery,new PermaJob(TaskType.OperateMachinery,machine.Site)))continue;
#if CIVIC_PAID_FLOUR_QA
                    if(flourGate is not null)
                    {
                        flourPosted=true;
                        log(FormattableString.Invariant($"LEB052 civic production QA: screened paid civilian; station={machine.Site}; worker={who}; class={worker.NpcClass}; tick={w.Tick}; gameHours={w.GameHours:F4}"));
                    }
#endif
                    staffedTowns.Add(town.Index);
                    log($"LEB052 civic production QA: native job assigned in town={town.InstanceId}; station={machine.Site}; worker={who}; tick={w.Tick}");
                    posted=true;
                    break;
                }
                if(posted)break;
            }
        }
    }
}
