using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Qa;

/// Isolated inspection only. No rights, custody, restock, or inventory mutation.
public sealed class NativeDepotDiscovery052 : IMod
{
    const string Town="155-rebirth-INGAME", Zone="43.11", Owner="defaultEmpireFactionSID";
    const string Slot="Bridge-QA-DepotDiscovery052", Control="73541-rebirth-INGAME";
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool Role(string? layout)=>layout is "General Storage" or "LEB QA Depot";
    static bool HasResident(FcsRecord r)=>r.Strings.Any(kv=>
        (kv.Key is "residents template" or "squad template" or "squad template0" or "meitou template")&&
        !string.IsNullOrWhiteSpace(kv.Value));

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_DEPOT_DISCOVERY_QA")!="read"||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||
           !Path.IsPathFullyQualified(raw))return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        var local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null||!string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(parent).StartsWith("Kenshi-DepotDiscovery052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(parent)||!Plain(profile))return;
        string folder=Path.Combine(profile,"save"),save=Path.Combine(folder,Slot),quick=Path.Combine(save,"quick.save");
        if(!Plain(folder)||!Plain(save)||!File.Exists(quick)||(File.GetAttributes(quick)&FileAttributes.ReparsePoint)!=0)return;
        ctx.AddSystem("leb052-native-depot-discovery",_=>new Probe(ctx.Log,save),SystemAnchor.End);
    }

    sealed class Probe(Action<string> log,string save):ITickSystem,IWorldReady
    {
        bool enabled, terminal;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&Local(w)&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);

        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<3600||
               !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            terminal=true;
            void End(string s)=>log("DEPOT_DISCOVERY052_END "+s+" writes=False custodyAuthorized=False");
            try
            {
                if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||
                   pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town])
                {End("status=town-unavailable");return;}
                int owner=pd.FactionOfSite(town.Index);
                if(owner<0||owner==w.Player.Faction){End("status=wrong-owner");return;}
                var disk=SaveGame.Load(save).Zones.Values.SingleOrDefault(z=>z.Coordinate.ToString()==Zone);
                if(disk?.BuildingList is not {} list){End("status=exact-zone-save-missing");return;}
                var squads=w.Squads.All.Take(8193).ToArray();
                var platoons=w.Platoons.All.Take(8193).ToArray();
                if(squads.Length>8192||platoons.Length>8192||town.Buildings.Count>256)
                {End("status=scope-bound-exceeded");return;}
                var stored=platoons.Select(p=>p.Stored).OfType<Meitou.Simulation.Factions.StoredSquad>().ToArray();
                var shops=squads.Select(s=>s.Shop).Concat(stored.Select(s=>s.Shop)).Where(s=>s is not null).Distinct().ToArray();
                var natives=town.Buildings.Where(h=>Role(h.InteriorLayout)||
                    h.Key==Control||h.RuntimeKey==Zone+":"+Control).ToArray();
                int eligible=0, homeRejected=0, emitted=0, cap=24;
                foreach(var home in natives)
                {
                    if(!Role(home.InteriorLayout)||!Finite(home.Position)||home.Resolved is null)continue;
                    var homeZone=WorldLayout.ZoneOf(home.Position.X,home.Position.Z);
                    if(homeZone.ToString()!=Zone||w.ActiveZones?.Contains(homeZone)!=true||
                       pd.LevelOwnerOf(home,owner)!=owner||w.Fixtures.IsDestroyed(home))continue;
                    if(string.IsNullOrEmpty(home.Key))continue;
                    string basis=home.Key.StartsWith(Zone+":",StringComparison.Ordinal)?home.Key[(Zone.Length+1)..]:home.Key;
                    string[] aliases=[..new[]{basis,Zone+":"+basis,home.Key,home.RuntimeKey}
                       .Where(k=>!string.IsNullOrEmpty(k)).Select(k=>k!).Distinct(StringComparer.Ordinal)];
                    if(list.Instances.Where(i=>i.Id==basis&&i.Target==home.BuildingId&&Finite(i.Position)&&
                       i.Position.X==home.Position.X&&i.Position.Z==home.Position.Z).Take(2).ToArray() is not [{ } saved])continue;
                    if(disk.File.Records.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding&&
                        saved.States.Contains(r.StringId)).Take(2).ToArray() is not [{ } state]||
                       !state.Strings.TryGetValue("owner faction ID",out var savedOwner)||savedOwner!=Owner||
                       !state.Strings.TryGetValue("interior layout name",out var savedLayout)||savedLayout!=home.InteriorLayout)continue;
                    bool Ref(string? id)=>id is not null&&aliases.Contains(id,StringComparer.Ordinal);
                    bool HomeRef(TownBuilding? b)=>b is not null&&(Ref(b.Key)||Ref(b.RuntimeKey));
                    if(HasResident(state)||!string.IsNullOrWhiteSpace(home.ResidentsTemplate)||
                       squads.Any(s=>HomeRef(s.HomeBuilding)||Ref(s.AssignedHome))||stored.Any(s=>HomeRef(s.HomeBuilding)))
                    {
                        homeRejected++;
                        if(emitted++<cap)log($"DEPOT_DISCOVERY052_REJECT parent={basis} role={savedLayout} reason=resident-property diskTemplate={state.Strings.GetValueOrDefault("residents template","-")} liveTemplate={home.ResidentsTemplate??"-"}");
                        continue;
                    }
                    if(home.IsShop||shops.Any(s=>Ref(s!.Building)))continue;
                    if(home.LayoutBuildings.Count>256){End("status=layout-bound-exceeded");return;}
                    foreach(var child in home.LayoutBuildings)
                    {
                        string? suffix=aliases.Select(a=>child.Id.StartsWith(a+"/",StringComparison.Ordinal)?
                            child.Id[(a.Length+1)..]:null).FirstOrDefault(x=>x is not null);
                        if(string.IsNullOrEmpty(suffix)||suffix.Length>6||!suffix.All(char.IsAsciiDigit)||
                           !Finite(child.Position)||WorldLayout.ZoneOf(child.Position.X,child.Position.Z)!=homeZone)continue;
                        var ids=aliases.Select(a=>a+"/"+suffix).ToHashSet(StringComparer.Ordinal);
                        string key="meitou container "+suffix;
                        if(home.Fixtures.Where(f=>ids.Contains(f.Id)).Take(2).ToArray() is not [{ } declaration]||
                           declaration.HoldsShopStock||declaration.SellsToShoppers)continue;
                        var found=aliases.SelectMany(a=>w.Fixtures.OfBuilding(a)).Concat(ids.Select(i=>w.Fixtures.Find(i)).OfType<Fixture>())
                            .Where(f=>ids.Contains(f.Id)&&aliases.Any(a=>ContainerSave.KeyOf(f,a)==key)).Distinct().Take(2).ToArray();
                        if(found is not [{ } fixture]||fixture.RecordId!=child.RecordId||
                           !Finite(fixture.Position)||Vector3.Distance(fixture.Position,child.Position)>1f||
                           fixture.Owner!=owner||
                           fixture.Contents is not {} grid||grid.Items.Count!=0)continue;
                        if(shops.Any(s=>ReferenceEquals(s!.Stock,grid)||s.Containers.Any(id=>
                               ids.Contains(id)||ReferenceEquals(w.Fixtures.Find(id)?.Contents,grid))))continue;
                        bool hasSidecar=state.Strings.TryGetValue(key,out var json);
                        if(hasSidecar)
                        {
                            if(string.IsNullOrWhiteSpace(json)||json.Length>65536)continue;
                            using var payload=JsonDocument.Parse(json);
                            if(payload.RootElement.ValueKind!=JsonValueKind.Array||payload.RootElement.GetArrayLength()!=0)continue;
                        }
                        eligible++;
                        if(emitted++<cap)log(FormattableString.Invariant(
                          $"DEPOT_DISCOVERY052_EMPTY parent={basis} state={state.StringId} record={home.BuildingId} layout=\"{savedLayout}\" fixture={fixture.Id} itemRecord={fixture.RecordId} owner={owner} zone={homeZone} worldXYZ={fixture.Position.X:R},{fixture.Position.Y:R},{fixture.Position.Z:R} empty=True sidecar={(hasSidecar?"empty":"absent")} liveAndStoredShopReferences=0 liveAndStoredHomeReferences=0 durableCargoUnproved=True custodyAuthorized=False"));
                    }
                }
                End($"status=bounded-scan-complete town={Town} tick={w.Tick} roleParents={natives.Length} residentRejected={homeRejected} emptyCandidates={eligible} squads={squads.Length} storedPlatoons={stored.Length} linesCapped={emitted>cap}");
            }
            catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or JsonException or InvalidDataException)
            {End($"status=read-failed detail={e.GetType().Name}");}
        }
    }
}
