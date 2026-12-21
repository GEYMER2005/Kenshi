using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population; using Meitou.Simulation.Items; using Meitou.Data.Gameplay.Ai;

namespace LivingEconomyBridge.ConnectedOrder;

/// Candidate civic integration. Configuration explicitly licenses observation of
/// one real town's work sites; it confers no order, hiring or payment authority.
internal static class CivicWorkDiscovery
{
    internal const string ConfigName="connected-order-civic-observation.json";
    sealed record Config(int Schema,string SaveFolder,int TownSite,string OwnerFaction,string[] Projects,string[] Depots);
    static bool Key(string? value)=> value is {Length:>0 and <=200}&&value==value.Trim()&&!value.Any(char.IsControl);
    static bool Unique(JsonElement e)=>e.ValueKind switch{
        JsonValueKind.Object=>e.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).All(x=>x.Count()==1&&Unique(x.First().Value)),
        JsonValueKind.Array=>e.EnumerateArray().All(Unique), _=>true
    };
    internal static void Register(ModContext ctx,string file){
        try{
            if(new FileInfo(file).Length is <=0 or >8192)throw new InvalidDataException("size");
            using var doc=JsonDocument.Parse(File.ReadAllBytes(file),new JsonDocumentOptions{MaxDepth=4});
            if(doc.RootElement.ValueKind!=JsonValueKind.Object||!Unique(doc.RootElement))throw new InvalidDataException("shape");
            var x=doc.RootElement.Deserialize<Config>(new JsonSerializerOptions{UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow});
            if(x is not {Schema:1,TownSite:>=0,Projects.Length:>=1 and <=16,Depots.Length:>=1 and <=16}||
               RetailScope.Normalize(x.SaveFolder) is not {} path||!Key(x.OwnerFaction)||!x.Projects.All(Key)||!x.Depots.All(Key)||
               x.Projects.Concat(x.Depots).Distinct(StringComparer.Ordinal).Count()!=x.Projects.Length+x.Depots.Length)
                throw new InvalidDataException("exact civic observation scope");
            ctx.AddSystem("connected-civic-work-discovery",_=>new Census(x,path,ctx.Log),SystemAnchor.End);
            ctx.Log("CONNECTED_CIVIC_OBSERVE registered readOnly=True noOrders=True noPayments=True");
        }catch(Exception ex) when(ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException){
            ctx.LogError("CONNECTED_CIVIC_OBSERVE disabled: "+ex.GetType().Name);
        }
    }
    sealed class Census(Config cfg,string expected,Action<string> log):ITickSystem,IItemUseObserver
    {
        string? previous;
        int eventBudget=64;
        bool Scoped(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&
          string.Equals(RetailScope.Normalize(w.Start.SaveFolder),expected,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal);
        public void ItemUsedUp(World w,in ItemUsed used){
          if(eventBudget<=0||used.Kind!=ItemUseKind.BuildingMaterial||!float.IsFinite(used.Amount)||used.Amount<=0||
             !Scoped(w)||used.Site is not {Length:>0} exactSite||!cfg.Projects.Contains(exactSite,StringComparer.Ordinal)||
             w.SystemOf<PopulationSystem>()?.Data is not {} p||p.Sites.All(x=>x.Index!=cfg.TownSite)||
             w.Buildings.Find(exactSite) is not {TownBuilt:true,Destroyed:false,Stowed:false} b||
             b.TownSiteIndex!=cfg.TownSite||p.FactionId(b.Owner)!=cfg.OwnerFaction||
             p.FactionOfSite(cfg.TownSite)!=b.Owner||w.ActiveZones?.Contains(b.Zone)!=true||
             !w.Characters.TryResolveNext(used.User,out var i)||!w.Characters.IsAlive(used.User)||
             w.Characters.Cold(i) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} native||
             native.Faction!=b.Owner||native.Running?.Row!=TaskType.Build||native.BuildSite!=b.Id||
             native.LastingId.Value==0)return;
          string record=used.Record;
          if(!b.Materials.Any(x=>x.Item==record))return;
          eventBudget--;
          log(FormattableString.Invariant($"CONNECTED_CIVIC_MATERIAL event=NativeBuild actor={native.LastingId.Value} site={b.Id} record={record} amount={used.Amount:R} observedOnly=True"));
        }
        public void SlowWorld(World w){
            if(w.Tick<300||w.Tick%120!=0)return;
            var cmp=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||
               !string.Equals(RetailScope.Normalize(w.Start.SaveFolder),expected,cmp))return;
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.ActiveZones is not {} active)return;
            if(p.Sites.All(x=>x.Index!=cfg.TownSite))return; var townOwner=p.FactionOfSite(cfg.TownSite);
            if(p.FactionId(townOwner)!=cfg.OwnerFaction)return;
            var project=new List<string>();var depot=new List<string>();
            foreach(var key in cfg.Projects){
                var b=w.Buildings.Find(key);
                if(b is not {Destroyed:false,Stowed:false,TownBuilt:true}||b.Owner!=townOwner||b.TownSiteIndex!=cfg.TownSite||!active.Contains(b.Zone)){
                    project.Add(key+":unverified");continue;
                }
                var gaps=b.Materials.Where(x=>x.Required>x.Delivered).GroupBy(x=>x.Item,StringComparer.Ordinal).OrderBy(x=>x.Key,StringComparer.Ordinal)
                    .Select(g=>FormattableString.Invariant($"{g.Key}={g.Sum(x=>(long)x.Required-x.Delivered)}"));
                project.Add(key+":"+(b.Complete?"complete":"unfinished")+":"+string.Join(",",gaps));
            }
            foreach(var key in cfg.Depots){
                var b=w.Buildings.Find(key);
                if(b is not {Complete:true,Destroyed:false,Stowed:false,TownBuilt:true}||b.Owner!=townOwner||b.TownSiteIndex!=cfg.TownSite||!active.Contains(b.Zone)){
                    depot.Add(key+":unverified");continue;
                }
                var m=w.Machines.Find(key);
                if(m is not {Data.IsStorage:true,ShopStock:false,Storage:{} inventory}||m.Site!=key){
                    depot.Add(key+":unknown");continue;
                }
                depot.Add(key+":physicalStacks("+inventory.All().LongCount()+")");
            }
            string state="projects="+string.Join(";",project)+" depots="+string.Join(";",depot);
            if(state!=previous){previous=state;log("CONNECTED_CIVIC_OBSERVE "+state+" readOnly=True");}
        }
    }
}
