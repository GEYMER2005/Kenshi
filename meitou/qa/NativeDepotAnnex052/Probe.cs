using System;
using System.IO;
using System.Collections.Generic;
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

/// Isolated V3 annex observer. No order, door, inventory, movement or save actions.
public sealed class NativeDepotAnnex052 : IMod
{
    const string Zone="44.11", Owner="defaultEmpireFactionSID", Town="18205206-LEBAuthoredDepot052QA-INGAME";
    const string Parent="18205201-LEBAuthoredDepot052QA-INGAME", ParentRecord="18205205-LEBAuthoredDepot052QA.mod";
    const string Fixture=Zone+":"+Parent+"/0", Shelf="654-gamedata.base", State=Parent+"-S23";
    const string Actor="1533661-rebirth.mod", Layout="LEB QA Depot", Sidecar="meitou container 0";
    static bool Alias(string? k)=>k==Parent||k==Zone+":"+Parent;
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static string XYZ(Vector3 v)=>FormattableString.Invariant($"{v.X:R},{v.Y:R},{v.Z:R}");
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;

    public void Initialize(ModContext ctx)
    {
        string? mode=Environment.GetEnvironmentVariable("LEB052_DEPOT_ANNEX_QA");
        if(mode is not ("read" or "prepare-read")||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||!Path.IsPathFullyQualified(raw))return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        string local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null||!string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(parent).StartsWith("Kenshi-DepotAnnex052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(parent)||!Plain(profile))return;
        string folder=Path.Combine(profile,"save");
        string slot=mode=="prepare-read"?"Bridge-QA-AnnexBootstrap052":"Bridge-QA-DepotAnnex052";
        string save=Path.Combine(folder,slot),quick=Path.Combine(save,"quick.save");
        if(!Plain(folder)||!Plain(save)||!File.Exists(quick)||(File.GetAttributes(quick)&FileAttributes.ReparsePoint)!=0)return;
        if(mode=="prepare-read")
            ctx.AddSystem("leb052-native-depot-annex-prepare-read",_=>new Prepare(ctx.Log,save),SystemAnchor.End);
        else ctx.AddSystem("leb052-native-depot-annex-read",_=>new Probe(ctx.Log,save),SystemAnchor.End);
    }

    // Does not open/write the bootstrap archive. Observe native zone registration after reloading it.
    sealed class Prepare(Action<string> log,string save):ITickSystem,IWorldReady
    {
        bool enabled,terminal;
        string? previous;
        long next;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+120;
            var z=new ZoneCoordinate(44,11);
            bool active=w.ActiveZones?.Contains(z)==true, loaded=w.LoadedZones?.Contains(z)==true;
            bool requested=w.RequestedZones?.Contains(z)==true, visited=w.VisitedZones.Contains(z);
            string flags=$"zone={z} active={active} loaded={loaded} requested={requested} visited={visited}";
            if(flags!=previous){log($"ANNEX052_BOOT_ZONE tick={w.Tick} "+flags);previous=flags;}
            if(w.Tick>16500){terminal=true;log("ANNEX052_BOOT_END pass=False "+flags+" readOnly=True");return;}
            if(!active||!loaded||!requested||!visited||w.SystemOf<PopulationSystem>()?.Data is not {} pd||
               pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
               town.Buildings.Where(h=>(Alias(h.Key)||Alias(h.RuntimeKey))&&h.BuildingId==ParentRecord).Take(2).ToArray() is not [{ } exact])return;
            int owner=pd.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction||pd.FactionId(owner)!=Owner||pd.LevelOwnerOf(exact,owner)!=owner||
               exact.InteriorLayout!=Layout||exact.IsShop||w.Fixtures.IsDestroyed(exact)||!string.IsNullOrEmpty(exact.ResidentsTemplate))return;
            var actors=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(id=>
                w.Characters.TryResolveNext(id,out var i)&&w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
            if(actors is not [{ } actor]||!w.Characters.TryResolveNext(actor,out var ix)||w.Characters.Cold(ix)?.RecordId!=Actor)return;
            var p=w.Characters.Next[ix].Position;
            if(!Finite(p)||WorldLayout.ZoneOf(p.X,p.Z)!=z||Vector2.Distance(new(p.X,p.Z),new(55400,-94710))>30||
               !string.IsNullOrEmpty(w.Walkability.InteriorNear(p,1f))||w.Walkability.AwaitsMesh(p.X,p.Z)||
               !w.Walkability.IsOnSurface(p.X,p.Z,p.Y))return;
            terminal=true;
            log($"ANNEX052_BOOT_READY {flags} actor={XYZ(p)} outdoor=True owner={owner} layout=LEB-QA-Depot readOnly=True");
        }
    }
    sealed class Probe(Action<string> log,string save):ITickSystem,IWorldReady
    {
        bool enabled,terminal,diskRead,reportedGrid,reportedNav;
        long next;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        public void SlowWorld(World w)
        {
            if(!enabled||terminal||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+300;
            void End(string s){terminal=true;log("ANNEX052_END "+s+" readOnly=True custodyAuthorized=False");}
            try
            {
                if(!diskRead)
                {
                    var disk=SaveGame.Load(save).Zones.Values.SingleOrDefault(z=>z.Coordinate.ToString()==Zone);
                    if(disk is null){End("pass=False exact native zone archive 44.11 absent; use visited bootstrap preflight");return;}
                    if(disk.BuildingList?.Instances.Where(i=>i.Id==Parent&&i.Target==ParentRecord&&i.States.Contains(State)&&
                        i.Position.X==55400&&i.Position.Z==-94880).Take(2).ToArray() is not [{ }]||
                       disk.File.Records.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding&&r.StringId==State).Take(2).ToArray() is not [{ } record]||
                       record.Strings.GetValueOrDefault("owner faction ID")!=Owner||record.Strings.GetValueOrDefault("interior layout name")!=Layout||
                       record.Strings.Any(kv=>(kv.Key is "squad template" or "residents template" or "meitou template")&&!string.IsNullOrWhiteSpace(kv.Value)))
                    {End("pass=False exact disk owner/layout/fresh annex state absent");return;}
                    if(record.Strings.TryGetValue(Sidecar,out string? payload))
                    {
                        using var json=JsonDocument.Parse(payload);
                        if(json.RootElement.ValueKind!=JsonValueKind.Array||json.RootElement.GetArrayLength()!=0)
                        {End("pass=False annex disk custody was not empty");return;}
                    }
                    diskRead=true;
                }
                if(w.Tick>16500){End($"pass=False bounded wait; emptyNavSeen={reportedNav}");return;}
                if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||
                   pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town]||
                   town.Buildings.Where(h=>(Alias(h.Key)||Alias(h.RuntimeKey))&&h.BuildingId==ParentRecord).Take(2).ToArray() is not [{ } home])return;
                int owner=pd.FactionOfSite(town.Index);
                if(owner<0||owner==w.Player.Faction||pd.FactionId(owner)!=Owner||pd.LevelOwnerOf(home,owner)!=owner||
                   w.Fixtures.IsDestroyed(home)||!home.HasInterior||home.InteriorLayout!=Layout||home.IsShop||
                   !string.IsNullOrEmpty(home.ResidentsTemplate)){End("pass=False annex native owner/layout/residency differs");return;}
                var zone=WorldLayout.ZoneOf(home.Position.X,home.Position.Z);
                if(zone.ToString()!=Zone||w.ActiveZones?.Contains(zone)!=true||w.LoadedZones?.Contains(zone)!=true||
                   w.RequestedZones?.Contains(zone)!=true)return;
                if(home.LayoutBuildings.Where(x=>x.Id==Fixture&&x.RecordId==Shelf).Take(2).ToArray() is not [{ } child]||
                   home.Fixtures.Where(x=>x.Id==Fixture&&x.RecordId==Shelf).Take(2).ToArray() is not [{ } decl]||
                   decl.HoldsShopStock||decl.SellsToShoppers||
                   w.Fixtures.Find(Fixture) is not { Contents:{} grid } f||f.RecordId!=Shelf||
                   ContainerSave.KeyOf(f,home.Key)!=Sidecar||f.Owner!=owner||f.Lock?.EffectivelyLocked==true||
                   !Finite(f.Position)||!Finite(child.Position)||Vector3.Distance(f.Position,child.Position)>1f)return;
                bool Home(TownBuilding? b)=>b is not null&&(Alias(b.Key)||Alias(b.RuntimeKey));
                bool VendorAlias(Meitou.Simulation.Trading.Shop? sh)=>sh is not null&&(Alias(sh.Building)||
                  ReferenceEquals(sh.Stock,grid)||sh.Containers.Any(id=>
                   id==Fixture||id==Parent+"/0"||ReferenceEquals(w.Fixtures.Find(id)?.Contents,grid)));
                if(grid.Items.Count!=0||w.Squads.All.Any(s=>Home(s.HomeBuilding)||Alias(s.AssignedHome)||VendorAlias(s.Shop))||
                   w.Platoons.All.Any(p=>p.Stored is {} s&&(Home(s.HomeBuilding)||VendorAlias(s.Shop))))
                {End("pass=False annex fixture is nonempty, residential or merchant-associated");return;}
                var aliases=new[]{home.Key,home.RuntimeKey??home.Key,Parent,Zone+":"+Parent}.Distinct(StringComparer.Ordinal).ToArray();
                var identities=aliases.SelectMany(k=>w.Fixtures.OfBuilding(k)).Concat(aliases.Select(k=>w.Fixtures.Find(k+"/0")).OfType<Fixture>())
                    .Where(x=>aliases.Any(k=>x.Id==k+"/0"&&ContainerSave.KeyOf(x,k)==Sidecar)).Distinct().Take(2).ToArray();
                if(identities is not [{ } exact]||!ReferenceEquals(f,exact))return;
                if(!reportedGrid)
                {
                    reportedGrid=true;
                    log($"ANNEX052_EMPTY town={Town} parent={Parent} state={State} owner={owner} fixture={Fixture} containerRecord={Shelf} xyz={XYZ(f.Position)} empty=True diskEmpty=True exactNativeGrid=True homeRefs=0 shopRefs=0");
                }
                var walk=w.Walkability;
                var rawDoors=w.Fixtures.DoorsByBuilding[home.Key].Concat(w.Fixtures.DoorsByBuilding[home.RuntimeKey??home.Key])
                    .Distinct().Take(5).ToArray();
                if(rawDoors.Length is 0 or >4)return;
                var doors=rawDoors.Where(d=>d.Lock?.EffectivelyLocked!=true)
                    .Select(d=>(Door:d,Spot:w.Fixtures.DoorSpotOf(d))).Where(d=>d.Spot.HasValue).ToArray();
                var contact=(from dx in new int[]{0,12,-12,22,-22}
                             from dz in new int[]{0,12,-12,22,-22}
                             let floor=walk.FloorNear(f.Position.X+dx,f.Position.Z+dz,f.Position.Y,10f)
                             where floor.HasValue
                             let p=floor.GetValueOrDefault()
                             where Finite(p)&&Vector3.Distance(p,f.Position)<=26&&MathF.Abs(p.Y-f.Position.Y)<=10&&
                                   Alias(walk.InteriorNear(p,1f))&&!walk.AwaitsMesh(p.X,p.Z)
                             select p).Distinct().Take(12).ToArray();
                if(contact.Length==0)
                {
                    if(w.Tick%1200<300)log($"ANNEX052_CONTACT_WAIT tick={w.Tick} fixture={XYZ(f.Position)} fixtureInterior={walk.InteriorNear(f.Position,1f)??"-"} doors={doors.Length}");
                    return;
                }
                Vector3? witnessed=null;
                foreach(var (door,spot) in doors)
                {
                    var d=spot.GetValueOrDefault();
                    if(!Finite(d.Centre)||!Finite(d.Outward))continue;
                    var h=new Vector2(d.Outward.X,d.Outward.Z);
                    if(h.LengthSquared()<0.0001f)continue;
                    h=Vector2.Normalize(h);
                    foreach(var offset in new[]{24f,42f,60f})
                    {
                        float x=d.Centre.X+h.X*offset,z=d.Centre.Z+h.Y*offset;
                        float y=walk.TerrainHeight(x,z);
                        if(!float.IsFinite(y)||walk.FloorNear(x,z,y,16f) is not {} exterior||!Finite(exterior)||
                           !string.IsNullOrEmpty(walk.InteriorNear(exterior,1f))||walk.AwaitsMesh(x,z))continue;
                        foreach(var p in contact)
                        {
                            var route=walk.FindPath(exterior,p);
                            if(!route.Found||route.Unreachable||route.IsProvisional||route.Points.Count==0||
                               Vector3.Distance(route.Points[^1],p)>1f)continue;
                            witnessed=p;
                            if(!reportedNav)log($"ANNEX052_EMPTY_NAV town={Town} owner={owner} fixture={Fixture} containerRecord={Shelf} empty=True door={door.Id} doorMotion={door.Motion} locked=False outside={XYZ(exterior)} contact={XYZ(p)} pathPoints={route.Points.Count} endpoint={XYZ(route.Points[^1])} actualArrivalUnproved=True");
                            break;
                        }
                        if(witnessed.HasValue)break;
                    }
                    if(witnessed.HasValue)break;
                }
                if(!witnessed.HasValue)return;
                reportedNav=true;
                var players=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(id=>
                   w.Characters.TryResolveNext(id,out var i)&&w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
                if(players is not [{ } a]||!w.Characters.TryResolveNext(a,out var ix)||w.Characters.Cold(ix)?.RecordId!=Actor)return;
                var actual=w.Characters.Next[ix].Position;
                if(Finite(actual)&&Alias(walk.InteriorNear(actual,1f))&&Vector3.Distance(actual,f.Position)<=26&&
                    MathF.Abs(actual.Y-f.Position.Y)<=10&&walk.IsOnSurface(actual.X,actual.Z,actual.Y))
                    End($"pass=True town={Town} fixture={Fixture} empty=True actualContact={XYZ(actual)} pathWitness=True");
            }
            catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or JsonException or InvalidDataException)
            {End($"pass=False native read failed {e.GetType().Name}");}
        }
    }
}
