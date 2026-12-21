using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

public sealed class M17PassiveFarm : IMod
{
    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB_M17_FARM_CENSUS")!="observe")return;
        var save=Environment.GetEnvironmentVariable("LEB_M17_FARM_SAVE");
        var sha=Environment.GetEnvironmentVariable("LEB_M17_FARM_QA_SHA");
        if(save is null||!ExactQaSave(save,sha)||!Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)
            ||!Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal))return;
        var focus=Environment.GetEnvironmentVariable("LEB_M17_FARM_SITE");
        ctx.AddSystem("m17-passive-farm-census",_=>new Census(save,focus,ctx.Log),SystemAnchor.End);
    }

    static bool ExactQaSave(string save,string? sha)
    {
        if(sha is not {Length:64}||sha.Any(c=>c is not (>= '0' and <= '9' or >= 'A' and <= 'F'))||
            !Path.IsPathFullyQualified(save)||!string.Equals(save,Path.TrimEndingDirectorySeparator(Path.GetFullPath(save)),StringComparison.Ordinal)
            ||Path.GetFileName(save)!="Bridge-QA-Limits")return false;
        try{
            var slots=Directory.GetParent(save);
            var profile=slots?.Parent;
            var run=profile?.Parent;
            var root=run?.Parent;
            if(slots?.Name!="save"||profile?.Name!="profile"||run is null||root is null||
                !run.Name.StartsWith("tz06-m17-",StringComparison.Ordinal)||root.Name!="Kenshi-Dot-QA-Market036-1219")return false;
            static bool Plain(string path){
                for(string? p=path;p is not null;p=Path.GetDirectoryName(p))
                    if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
                return true;
            }
            var marker=Path.Combine(root.FullName,".bridge-market-qa");
            var quick=Path.Combine(save,"quick.save");
            if(!Plain(marker)||!Plain(quick)||new FileInfo(marker).Length is <1 or >64||
                File.ReadAllText(marker).Trim()!="BRIDGE-MARKET-QA/1")return false;
            using var input=File.Open(quick,FileMode.Open,FileAccess.Read,FileShare.Read);
            return input.Length is >0 and <=16777216&&Convert.ToHexString(SHA256.HashData(input))==sha;
        }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){return false;}
    }
    sealed class Census(string save,string? focus,Action<string> log):ITickSystem
    {
        sealed record Sample(float Growth,string Status,string? Product,int? Output,int Owner,object Site,object Machine);
        readonly Dictionary<string,Sample> last=new(StringComparer.Ordinal);
        long nextTick;
        string? lastEmpty;
        public void SlowWorld(World w)
        {
            if(w.Tick<300||w.Tick<nextTick||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.PerPlayerVendorCats||w.Start.Kind!=WorldStartKind.Load||
                !string.Equals(w.Start.SaveFolder,save,OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)||
                w.ActiveZones is not {} active||w.LoadedZones is not {} loaded||
                w.SystemOf<PopulationSystem>()?.Data is not {} population)return;
            nextTick=w.Tick+300;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            int overflow=0;
            foreach(var b in w.Buildings.All)
            {
                if(focus is not null&&!string.Equals(b.Id,focus,StringComparison.Ordinal))continue;
                if(!b.Complete||b.Destroyed||b.Stowed||!active.Contains(b.Zone)||!loaded.Contains(b.Zone)||
                    !ReferenceEquals(w.Buildings.Find(b.Id),b)||w.Machines.Find(b.Id) is not {Farm:{} f} m||
                    m.Site!=b.Id||m.Data.Farm is null||m.Data.Id!=b.Record)continue;
                if(seen.Count>=48){overflow++;continue;}
                if(!seen.Add(b.Id))continue;
                var output=m.Output;
                string status=f.Status.ToString();
                bool comparable=last.TryGetValue(b.Id,out var prior)&&ReferenceEquals(prior.Site,b)&&
                    ReferenceEquals(prior.Machine,m)&&prior.Owner==b.Owner&&prior.Product==output?.Recipe.Item;
                string transition=comparable
                    ? FormattableString.Invariant($"priorGrowth={prior!.Growth:R} priorStatus={prior.Status} priorOutput={prior.Output?.ToString()??"unknown"}")
                    : "priorGrowth=unknown priorStatus=unknown priorOutput=unknown";
                if(!float.IsFinite(f.Growth)){last.Remove(b.Id);continue;}
                var water=m.Inputs.Select((x,i)=>FormattableString.Invariant($"{i}:{x.Item}:{x.Count}+{x.Level:R}")).ToArray();
                var wetness=w.Weather?.At(m.Position.X,m.Position.Z)?.Wetness;
                string wet=wetness is { } v ? FormattableString.Invariant($"{v:R}"):"unknown";
                var owner=population.FactionId(b.Owner);
                var site=new Sample(f.Growth,status,output?.Recipe.Item,output?.Count,b.Owner,b,m);
                log(FormattableString.Invariant($"M17_NATIVE_FARM tick={w.Tick} site={b.Id} nativeRecord={b.Record} ownerIndex={b.Owner} ownerRecord={owner??"unknown"} town={b.TownSiteIndex} nativeFarm=True active=True loaded=True growth={f.Growth:R} status={status} inputs=[{string.Join(",",water)}] waterProvenance=unknown weatherWetness={wet} rainEvent=unknown outputRecord={site.Product??"unknown"} outputUnits={site.Output?.ToString()??"unknown"} {transition} harvestCause=unknown passive=True"));
                last[b.Id]=site;
            }
            foreach(var vanished in last.Keys.Where(k=>!seen.Contains(k)).ToArray())last.Remove(vanished);
            string? empty=seen.Count==0?"no-exact-active-loaded-farm":overflow>0?"census-capped":null;
            if(empty!=null&&empty!=lastEmpty)log($"M17_NATIVE_FARM_UNKNOWN reason={empty} omitted={overflow} passive=True");
            lastEmpty=empty;
        }
    }
}
