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
internal sealed class NativeCivicProduction052(string save, IReadOnlySet<string> allowed, Action<string> log)
    : ITickSystem, IWorldReady
{
    internal sealed record Config(bool Enabled,string SaveFolder,string[] Towns);
    private static StringComparison Compare=>OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
    private static string? ExactQaSave(string? raw)
    {
        if(string.IsNullOrWhiteSpace(raw)||!Path.IsPathFullyQualified(raw))return null;
        string path=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var root=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(!path.StartsWith(root+Path.DirectorySeparatorChar,Compare)||!Path.GetFileName(path).StartsWith("Bridge-QA-",StringComparison.Ordinal))return null;
        // Do not enroll an ordinary or shared save hidden behind a junction.
        for(string? p=path;!string.Equals(p,root,Compare);p=Path.GetDirectoryName(p))
            if(p is null||!Directory.Exists(p)||(File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return null;
        return File.Exists(Path.Combine(path,"quick.save"))?path:null;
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
            if(ExactQaSave(c.SaveFolder) is not {} scope||c.Towns is not {Length:>0 and <=24}||
               c.Towns.Any(t=>string.IsNullOrWhiteSpace(t)||t.Length>180||t.Any(char.IsControl))||
               c.Towns.Distinct(StringComparer.Ordinal).Count()!=c.Towns.Length)
                throw new InvalidDataException("Specify one exact copied QA save and distinct native town instances.");
            var towns=c.Towns.ToHashSet(StringComparer.Ordinal);
            context.AddSystem("leb052-civic-production",_=>new NativeCivicProduction052(scope,towns,context.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or JsonException or InvalidDataException)
        {context.Log("LEB052 civic production not armed: "+ex.Message);}
    }

    private bool enabled;
    private long next;
    public void Ready(World w,bool fromSave)
    {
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
            if(claimed.Contains(machine.Site)||
               w.Buildings.Find(machine.Site) is not {Complete:true,Destroyed:false,TownBuilt:true,Stowed:false} station||
               !zones.Contains(station.Zone)||staffedTowns.Contains(station.TownSiteIndex)||
               !towns.TryGetValue(station.TownSiteIndex,out var town)||
               station.Owner!=pop.FactionOfSite(town.Index)||station.Owner==w.Player.Faction||
               machine is not {Operators:0,Data:{Unattended:false,IsProducer:true,IsResearch:false,IsFuelGenerator:false},
                    Farm:null,Craft:null,Output:{Count:0}}||machine.Data.MaxOperators<1||
               !machine.Inputs.Any(x=>x.Rate>0)||machine.Inputs.Where(x=>x.Rate>0).Any(x=>x.Count<=0&&x.Level<=0))
                continue;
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
                    var at=chars.Next[i].Position;
                    if(!zones.Contains(WorldLayout.ZoneOf(at.X,at.Z))||Vector3.DistanceSquared(at,station.Position)>250*250||
                       MathF.Abs(at.Y-station.Position.Y)>20||
                       !string.Equals(w.Walkability.InteriorNear(at,8),w.Walkability.InteriorNear(station.Position,8),StringComparison.Ordinal))
                        continue;
                    if(!PermaJobs.Add(worker,TaskType.OperateMachinery,new PermaJob(TaskType.OperateMachinery,machine.Site)))continue;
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
