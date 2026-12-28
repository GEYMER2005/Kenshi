using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Qa;

/// Isolated specimen of native furniture restoration, never a depot or withdrawal permission.
public sealed class NativeFurnitureCustody052 : IMod
{
    const string Town="155-rebirth-INGAME", ParentRecord="4092-TwoStorey.mod";
    const string Owner="defaultEmpireFactionSID", Layout="Residential Small";
    const string Slot="Bridge-QA-Furniture052", Sidecar="meitou container 3";

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_FURNITURE_QA")!="read" ||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw ||
           !Path.IsPathFullyQualified(raw))return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        string local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null||!string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(parent).StartsWith("Kenshi-Furniture052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(parent)||!Plain(profile))return;
        string folder=Path.Combine(profile,"save");
        string save=Path.Combine(folder,Slot);
        if(!Plain(folder)||!Plain(save)||!OrdinaryFile(Path.Combine(save,"quick.save")))return;
        ctx.AddSystem("leb052-native-furniture-read",_=>new Probe(ctx.Log,save),SystemAnchor.End);
    }

    private static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    private static bool OrdinaryFile(string p)=>File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    private static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;

    private sealed record Payload(string[] Canonical,int Units,int Rum);
    private sealed record Disk(string BaseId,string StateId,Vector3 Position,Payload Cargo);
    private sealed record Live(string FixtureId,string FixtureRecord,int LiveOwner,Payload Cargo,object Grid,bool LayoutAttested);

    private sealed class Probe(Action<string> log,string save):ITickSystem,IWorldReady
    {
        bool enabled, terminal;
        long next;
        Disk[]? disk;
        readonly HashSet<string> reportedParentChecks = new(StringComparer.Ordinal);
        static readonly string[] Parents=["31-Newwworld-INGAME","29-Newwworld-INGAME"];
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&Local(w)&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);

        void End(string s){terminal=true;log("FURNITURE052_END "+s);}

        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<next||
               !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+90;
            if(disk is null)
            {
                try{disk=ReadBoth(save);}
                catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or JsonException or InvalidDataException)
                {End("pass=False exact disk evidence missing: "+e.Message);return;}
            }
            if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||
               pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town])
            {if(w.Tick>=6200)End("pass=False exact native town did not resolve");return;}
            int owner=pd.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction){End("pass=False wrong town ownership");return;}

            bool Alias(string? key,string basis)=>key==basis||key=="43.11:"+basis;
            var witnesses=new List<Live>(2);
            var parents=disk.Select(expected=>new {
                Expected=expected,
                Homes=town.Buildings.Where(h=>(Alias(h.Key,expected.BaseId)||Alias(h.RuntimeKey,expected.BaseId))&&
                    h.BuildingId==ParentRecord).Take(2).ToArray()
            }).ToArray();
            string? parentFailure=null;
            foreach(var candidate in parents)
            {
                var expected=candidate.Expected;
                if(candidate.Homes.Length!=1)
                {
                    parentFailure??=$"ambiguous authored parent {expected.BaseId} count={candidate.Homes.Length}";
                    continue;
                }
                var home=candidate.Homes[0];
                bool destroyed=w.Fixtures.IsDestroyed(home);
                int buildingOwner=pd.LevelOwnerOf(home,owner);
                Vector3 delta=home.Position-expected.Position;
                // SaveZoneBuilder copies authored GameInstance.Position; PlacementHeights resolves world Y separately.
                // Compare exact horizontal native placement; authenticate actual world Y with the live layout child below.
                bool exactXZ=delta.X==0&&delta.Z==0&&Finite(home.Position)&&Finite(expected.Position);
                var homeZone=WorldLayout.ZoneOf(home.Position.X,home.Position.Z);
                var diskZone=WorldLayout.ZoneOf(expected.Position.X,expected.Position.Z);
                bool? active=w.ActiveZones?.Contains(homeZone);
                bool? loaded=w.LoadedZones?.Contains(homeZone);
                bool? requested=w.RequestedZones?.Contains(homeZone);
                var state=FormattableString.Invariant(
                    $"parent={expected.BaseId} key={home.Key} runtimeKey={home.RuntimeKey} destroyed={destroyed} townOwner={owner} buildingOwner={buildingOwner} diskPos={expected.Position.X:R},{expected.Position.Y:R},{expected.Position.Z:R} authoredPos={home.Position.X:R},{home.Position.Y:R},{home.Position.Z:R} delta={delta.X:R},{delta.Y:R},{delta.Z:R} exactXZ={exactXZ} diskYFrame=authoredPlacement diskZone={diskZone} homeZone={homeZone} active={active?.ToString()??"null"} loaded={loaded?.ToString()??"null"} requested={requested?.ToString()??"null"}");
                if(reportedParentChecks.Add(state)||w.Tick>=6200)
                    log($"FURNITURE052_PARENT_CHECK tick={w.Tick} "+state);
                if(destroyed||buildingOwner!=owner||!exactXZ||homeZone!=diskZone||active!=true)
                    parentFailure??=$"wrong/deactivated authored parent {expected.BaseId}: "+state;
            }
            if(parentFailure is not null)
            {if(w.Tick>=6200)End("pass=False "+parentFailure);return;}

            foreach(var candidate in parents)
            {
                var expected=candidate.Expected;
                var home=candidate.Homes[0];
                string[] aliases=[..new[]{home.Key,home.RuntimeKey,expected.BaseId,"43.11:"+expected.BaseId}
                       .Where(k=>!string.IsNullOrEmpty(k)).Select(k=>k!).Distinct(StringComparer.Ordinal)];
                var fixtureIds=aliases.Select(k=>k+"/3").ToHashSet(StringComparer.Ordinal);
                var matched=aliases.SelectMany(k=>w.Fixtures.OfBuilding(k))
                    .Concat(fixtureIds.Select(id=>w.Fixtures.Find(id)).OfType<Fixture>())
                    .Where(f=>fixtureIds.Contains(f.Id)&&aliases.Any(k=>ContainerSave.KeyOf(f,k)==Sidecar))
                    .Distinct().Take(2).ToArray();
                if(matched.Length!=1 || matched[0].Contents is not {} grid)
                {if(w.Tick>=6200)End($"pass=False {expected.BaseId} furniture grid unavailable or ambiguous count={matched.Length}");return;}
                var fixture=matched[0];
                if(fixture.Owner!=owner)
                {End($"pass=False {fixture.Id} live fixture owner differs from town");return;}
                var children=home.LayoutBuildings.Where(x=>fixtureIds.Contains(x.Id)).Take(2).ToArray();
                if(children.Length!=1)
                {if(w.Tick>=6200)End($"pass=False {fixture.Id} exact resolved layout child unavailable count={children.Length}");return;}
                var child=children[0];
                // TownBuildingContents uses BuildingLayouts.Place with resolved world XYZ.
                // Runtime inventory must belong to that same world-space piece, not an alias at another height.
                float worldDistance=Vector3.Distance(fixture.Position,child.Position);
                if(child.RecordId!=fixture.RecordId||!Finite(child.Position)||!Finite(fixture.Position)||
                   worldDistance>1f||WorldLayout.ZoneOf(child.Position.X,child.Position.Z)!=WorldLayout.ZoneOf(home.Position.X,home.Position.Z))
                {
                    if(w.Tick>=6200)End(FormattableString.Invariant(
                        $"pass=False {fixture.Id} resolved child world placement differs record={fixture.RecordId}/{child.RecordId} livePos={fixture.Position.X:R},{fixture.Position.Y:R},{fixture.Position.Z:R} childPos={child.Position.X:R},{child.Position.Y:R},{child.Position.Z:R} worldDistance={worldDistance:R}"));
                    return;
                }
                // Every native shop available to the simulation is inspected, not just
                // the one nearest this home. No open-trade request or inventory movement.
                foreach(var squad in w.Squads.All)
                {
                    if(squad.Shop is not {} shop)continue;
                    if((shop.Building is {} building&&aliases.Contains(building,StringComparer.Ordinal))||
                       ReferenceEquals(shop.Stock,grid)||shop.Containers.Any(id=>
                          fixtureIds.Contains(id)||ReferenceEquals(w.Fixtures.Find(id)?.Contents,grid)))
                    {End($"pass=False {fixture.Id} belongs to or aliases merchant inventory");return;}
                }

                Payload live;
                try
                {
                    // This native method serializes the existing list to a string only.
                    // It does not invoke any read/restore handler or dirty the save.
                    live=Parse(ContainerSave.Write(grid)??"[]");
                }
                catch(Exception e)when(e is JsonException or InvalidDataException or ArgumentException)
                {End($"pass=False {fixture.Id} cannot inspect native grid: {e.GetType().Name}");return;}
                if(!live.Canonical.SequenceEqual(expected.Cargo.Canonical,StringComparer.Ordinal))
                {
                    log($"FURNITURE052_MISMATCH tick={w.Tick} fixture={fixture.Id} diskUnits={expected.Cargo.Units} liveUnits={live.Units} diskEntries={expected.Cargo.Canonical.Length} liveEntries={live.Canonical.Length}");
                    if(w.Tick>=6200)End($"pass=False same fixture disk/runtime variants or quantities differ: {fixture.Id}");
                    return;
                }
                witnesses.Add(new(fixture.Id,fixture.RecordId,fixture.Owner,live,grid,true));
            }
            if(witnesses.Count!=2||ReferenceEquals(witnesses[0].Grid,witnesses[1].Grid)||
               witnesses[0].FixtureId==witnesses[1].FixtureId||
               witnesses[0].Cargo.Canonical.SequenceEqual(witnesses[1].Cargo.Canonical,StringComparer.Ordinal))
            {End("pass=False independent residential controls not distinct");return;}
            foreach(var r in witnesses.Select((value,i)=>(value,i)))
                log($"FURNITURE052_EXACT role={(r.i==0?"target":"control")} parent={disk[r.i].BaseId} fixture={r.value.FixtureId} record={r.value.FixtureRecord} owner={r.value.LiveOwner} units={r.value.Cargo.Units} entries={r.value.Cargo.Canonical.Length} cactusRum={r.value.Cargo.Rum} layoutAttested={r.value.LayoutAttested} shopReferences=0 exactNativeContainerJson=True");
            End($"pass=True town={Town} twoDisjointNativeGrids=True exactDiskVariantsAndQuantities=True writes=False custodyAuthorized=False");
        }
    }

    static Disk[] ReadBoth(string save)
    {
        var native=SaveGame.Load(save);
        var zone=native.Zones.Values.SingleOrDefault(z=>z.Coordinate.ToString()=="43.11")??throw new InvalidDataException("zone 43.11 absent");
        var output=new List<Disk>(2);
        foreach(string basis in new[]{"31-Newwworld-INGAME","29-Newwworld-INGAME"})
        {
            string key=basis+"-S23";
            if(zone.BuildingList?.Instances.Where(i=>i.Id==basis&&i.Target==ParentRecord&&i.States.Contains(key)).Take(2).ToArray() is not [{ } parent]||
               zone.File.Records.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding&&r.StringId==key).Take(2).ToArray() is not [{ } record]||
               !record.Strings.TryGetValue("owner faction ID",out var owner)||owner!=Owner||
               !record.Strings.TryGetValue("interior layout name",out var layout)||layout!=Layout||
               !record.Strings.TryGetValue(Sidecar,out string? json)||string.IsNullOrEmpty(json))
                throw new InvalidDataException($"exact owner/layout/state/container sidecar absent for {basis}");
            var cargo=Parse(json);
            if(cargo.Units==0||cargo.Canonical.Length==0||(basis.StartsWith("31-",StringComparison.Ordinal)&&cargo.Rum<1))
                throw new InvalidDataException($"no expected native material witness for {basis}");
            output.Add(new(basis,key,parent.Position,cargo));
        }
        return output.ToArray();
    }

    static Payload Parse(string json)
    {
        if(json.Length is <2 or >65536)throw new InvalidDataException("container JSON outside size bounds");
        using var doc=JsonDocument.Parse(json,new JsonDocumentOptions{MaxDepth=20});
        if(doc.RootElement.ValueKind!=JsonValueKind.Array||doc.RootElement.GetArrayLength()>512)
            throw new InvalidDataException("container JSON is not a bounded entry array");
        var rows=new List<string>();
        int units=0,rum=0;
        foreach(var entry in doc.RootElement.EnumerateArray())
        {
            if(entry.ValueKind!=JsonValueKind.Object||!entry.TryGetProperty("R",out var id)||id.ValueKind!=JsonValueKind.String||
               string.IsNullOrEmpty(id.GetString())||!entry.TryGetProperty("Q",out var q)||!q.TryGetInt32(out int n)||n is <1 or >10000)
                throw new InvalidDataException("native fixture entry has no exact record or positive quantity");
            units=checked(units+n);
            if(id.GetString()=="1015-gamedata.base")rum=checked(rum+n);
            using var ms=new MemoryStream();
            using(var writer=new Utf8JsonWriter(ms)){Canonical(entry,writer);}
            rows.Add(Encoding.UTF8.GetString(ms.ToArray()));
        }
        return new(rows.OrderBy(x=>x,StringComparer.Ordinal).ToArray(),units,rum);
    }
    static void Canonical(JsonElement e,Utf8JsonWriter w)
    {
        if(e.ValueKind==JsonValueKind.Object)
        {
            w.WriteStartObject();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in e.EnumerateObject().OrderBy(x=>x.Name,StringComparer.Ordinal))
            {
                if(!seen.Add(p.Name))throw new InvalidDataException("duplicate native JSON field");
                w.WritePropertyName(p.Name);Canonical(p.Value,w);
            }
            w.WriteEndObject();
        }
        else if(e.ValueKind==JsonValueKind.Array)
        {
            w.WriteStartArray();foreach(var member in e.EnumerateArray())Canonical(member,w);w.WriteEndArray();
        }
        else e.WriteTo(w);
    }
}