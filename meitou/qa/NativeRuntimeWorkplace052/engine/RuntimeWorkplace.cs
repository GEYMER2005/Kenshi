#if LEB_RUNTIME_WORKPLACE_QA
using System.Runtime.CompilerServices;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
namespace Meitou.Simulation.Ai;
// Detached opt-in exact-site workplace view only. No BuildSite/machine creation, no stock, no cloned level placement.
public static class RuntimeWorkplace
{
    sealed record Admission(PopulationData Data,BuildSite Site,int Town,int Owner,Machine Machine,int BuildingsRevision);
    static readonly ConditionalWeakTable<World,Admission> Admissions=new();
    public static bool Admit(World w,PopulationData data,BuildSite site)
    {
        if(w.Settings.Server!=null||w.SystemOf<ProductionSystem>() is not {} production||w.Machines.Find(site.Id) is not {} m
            ||m.Output is not { Count:0 }||m.Operators!=0||m.Inputs.Any(x=>x.Count!=0||x.Level!=0)
            ||m.Storage!=null||m.Data.IsAutomatic||!m.Data.IsProducer
            ||site.TownSiteIndex<0||site.TownSiteIndex>=data.Sites.Count
            ||data.Sites.Any(t=>t.Buildings.Any(b=>b.Key==site.Id||b.InstanceId==site.Id))
            ||w.Machines.Find(ProductionSystem.TownWorkPrefix+site.Id)!=null) return false;
        var a=new Admission(data,site,site.TownSiteIndex,site.Owner,m,data.BuildingsRevision);
        if(!Current(w,a)||Admissions.TryGetValue(w,out _))return false;
        if(data.Db.Find(site.Record) is not { Type:FcsRecordType.Building } record)return false;
        var authored=BuildingBuildData.From(record);
        if(authored.Id!=site.Record||authored.Target!=site.Target||authored.Materials.Count!=site.Materials.Length
            ||!authored.Materials.All(cost=>site.Materials.Count(x=>x.Item==cost.Item&&x.Required==cost.Required&&x.Delivered==x.Required)==1))return false;
        Admissions.Add(w,a);return true;
    }
    static bool Current(World w,Admission a)
    {
        var s=a.Site;
        return s.TownBuilt&&s.Owner==a.Owner&&s.Owner>=0&&w.Players.Of(s.Owner)==null&&s.TownSiteIndex==a.Town
            &&a.Data.FactionOfSite(a.Town)==a.Owner&&a.Data.BuildingsRevision==a.BuildingsRevision&&w.Fixtures.IsRegistered(a.Town)
            &&ReferenceEquals(w.Buildings.Find(s.Id),s)&&ReferenceEquals(w.Machines.Find(s.Id),a.Machine)
            &&a.Machine.Site==s.Id&&a.Machine.Data.Id==s.Record&&a.Machine.Position==s.Position&&s.Complete&&!s.NeedsWork&&!s.Paused&&!s.Destroyed&&!s.Ruined&&!s.Upgrading
            &&s.LevelPlacement==null&&s.Container==null&&s.WallParent==null&&s.Carried==null&&!s.Hibernated&&!s.Stowed
            &&s.Target>0&&s.Progress==s.Target&&s.Deliverable==s.Target
            &&w.ActiveZones?.Contains(s.Zone)==true&&w.LoadedZones?.Contains(s.Zone)==true
            &&w.RequestedZones?.Contains(s.Zone)==true&&!w.Walkability.AwaitsMesh(s.Position.X,s.Position.Z)
            &&w.Machines.Find(ProductionSystem.TownWorkPrefix+s.Id)==null;
    }
    internal static bool HasAdmission(World w)=>Admissions.TryGetValue(w,out _);
    internal static string? KeepStandIn(World w,PopulationData data)=>Admissions.TryGetValue(w,out var a)&&ReferenceEquals(a.Data,data)&&Current(w,a)?a.Site.Id:null;
    internal static BuildSite? OfTown(World w,PopulationData data,int town) =>
        Admissions.TryGetValue(w,out var a)&&ReferenceEquals(a.Data,data)&&a.Town==town&&Current(w,a)?a.Site:null;
    internal static bool Allowed(World w,TownBuilding b,int faction,int town)
    {
        if(b.RuntimeKey is not {} key||!Admissions.TryGetValue(w,out var a)||key!=a.Site.Id)return true;
        return Current(w,a)&&a.Owner==faction&&a.Town==town&&b.BuildingId==a.Site.Record&&b.Position==a.Site.Position;
    }
    internal static bool MayHold(World w,string key,CharacterId worker)
    {
        if(!Admissions.TryGetValue(w,out var a)||key!=a.Site.Id)return true;
        return Current(w,a)&&w.Characters.TryResolveNext(worker,out int slot)&&w.Characters.Cold(slot) is {} c
            &&c.Faction==a.Owner&&w.Squads.Find(c.SquadId) is {} sq&&sq.Faction==a.Owner&&sq.Town==a.Town;
    }
    // Goods authority remains on the exact native object even paused/damaged, to avoid turning leftovers ownerless.
    internal static BuildSite? Goods(World w,string key) =>
        Admissions.TryGetValue(w,out var a)&&a.Site.Id==key&&ReferenceEquals(w.Buildings.Find(key),a.Site)
        &&ReferenceEquals(w.Machines.Find(key),a.Machine)?a.Site:null;
}
#endif
