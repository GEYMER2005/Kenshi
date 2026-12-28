using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Qa;

/// Isolated path/door witness. No commands, selection, movement, door changes, saves, or trade.
public sealed class NativeDepotRoute052 : IMod
{
    const string Zone="43.11", Town="155-rebirth-INGAME", Vendor="12-Newwworld-INGAME";
    const string Depot="18205201-LEBAuthoredDepot052QA-INGAME", DepotRecord="18205205-LEBAuthoredDepot052QA.mod";
    const string FixtureId=Zone+":"+Depot+"/0", Actor="1533661-rebirth.mod";
    static bool Alias(string? k,string basis)=>k is not null&&(k==basis||k==Zone+":"+basis);
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static string XYZ(Vector3 v)=>FormattableString.Invariant($"{v.X:R},{v.Y:R},{v.Z:R}");
    static string F(float v)=>v.ToString("R",System.Globalization.CultureInfo.InvariantCulture);

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_DEPOT_ROUTE_QA")!="read"||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||!Path.IsPathFullyQualified(raw))return;
        string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        string? run=Path.GetDirectoryName(profile);
        string local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(run is null||!string.Equals(Path.GetDirectoryName(run),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(run).StartsWith("Kenshi-DepotCargo052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!Plain(run)||!Plain(profile))return;
        string folder=Path.Combine(profile,"save");
        string save=Path.Combine(folder,"Bridge-QA-AuthoredDepot052-Warm");
        if(!Plain(folder)||!Plain(save))return;
        ctx.AddSystem("leb052-native-depot-route-read",_=>new Probe(ctx.Log,save),SystemAnchor.End);
    }

    sealed class Probe(Action<string> log,string save):ITickSystem,IWorldReady
    {
        bool enabled;
        long next,last;
        int surveys;
        Vector3 previous;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&w.Settings.Server is null&&w.Players.Seats.Count==1&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);

        public void SlowWorld(World w)
        {
            if(!enabled||w.Tick<next||surveys>=12||w.Settings.Server is not null||w.Players.Seats.Count!=1||
               !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+120;
            if(w.Tick<180||w.SystemOf<PopulationSystem>()?.Data is not {} pd||
               pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town])return;
            int owner=pd.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction||
               town.Buildings.Where(b=>Alias(b.Key,Vendor)||Alias(b.RuntimeKey,Vendor)).Take(2).ToArray() is not [{ } vendor]||
               town.Buildings.Where(b=>b.BuildingId==DepotRecord&&(Alias(b.Key,Depot)||Alias(b.RuntimeKey,Depot))).Take(2).ToArray() is not [{ } depot]||
               pd.LevelOwnerOf(depot,owner)!=owner||depot.CanHouse||depot.IsShop||
               w.Fixtures.Find(FixtureId) is not {RecordId:"654-gamedata.base"} fixture||fixture.Owner!=owner)return;
            var zone=WorldLayout.ZoneOf(depot.Position.X,depot.Position.Z);
            if(zone.ToString()!=Zone||w.ActiveZones?.Contains(zone)!=true||w.LoadedZones?.Contains(zone)!=true||
              w.RequestedZones?.Contains(zone)!=true)return;
            var players=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(id=>
                 w.Characters.TryResolveNext(id,out var i)&&w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
            if(players is not [{ } player]||w.Players.Seats[0].Selection.Distinct().ToArray() is not [{ } selected]||player!=selected||
               !w.Characters.TryResolveNext(player,out var pi)||w.Characters.Cold(pi)?.RecordId!=Actor)return;
            var position=w.Characters.Next[pi].Position;
            if(!Finite(position)||(surveys>0&&Vector3.Distance(previous,position)<25&&w.Tick-last<900))return;
            var sellers=w.Squads.All.Where(s=>s.Shop?.Building is {} key&&Alias(key,Vendor)).Take(2).ToArray();
            if(sellers is not [{ } seller]||!w.Characters.TryResolveNext(seller.Leader,out var si)||
               w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false}})return;
            var sellerPoint=w.Characters.Next[si].Position;
            if(!Finite(sellerPoint))return;
            previous=position;last=w.Tick;surveys++;
            var walk=w.Walkability;
            string Interior(Vector3 p)=>walk.InteriorNear(p,1f)??"-";
            bool Ready(Vector3 p)=>!walk.AwaitsMesh(p.X,p.Z);
            Vector3? Outdoor(float x,float z)
            {
                var terrain=walk.TerrainHeight(x,z);
                if(!float.IsFinite(terrain))return null;
                var p=walk.FloorNear(x,z,terrain,16f);
                if(p is not {} v||!Finite(v)||MathF.Abs(v.Y-terrain)>16||Interior(v)!="-"||!Ready(v))return null;
                return v;
            }
            void Path(string pair,Vector3 start,Vector3 goal)
            {
                if(!Ready(start)||!Ready(goal))
                {log($"DEPOT_ROUTE052_PATH sample={surveys} pair={pair} navigationReady=False start={XYZ(start)} goal={XYZ(goal)}");return;}
                var p=walk.FindPath(start,goal);
                Vector3? lastPoint=p.Points.Count>0?p.Points[^1]:null;
                float residual=lastPoint is {} pt?Vector3.Distance(pt,goal):float.PositiveInfinity;
                log($"DEPOT_ROUTE052_PATH sample={surveys} pair={pair} start={XYZ(start)} goal={XYZ(goal)} startInterior={Interior(start)} goalInterior={Interior(goal)} found={p.Found} unreachable={p.Unreachable} provisional={p.IsProvisional} exact={p.Exact} points={p.Points.Count} endpoint={(lastPoint is {} a?XYZ(a):"-")} residual={F(residual)}");
            }
            log($"DEPOT_ROUTE052_ORIGIN sample={surveys} tick={w.Tick} actor={XYZ(position)} interior={Interior(position)} terrainY={F(walk.TerrainHeight(position.X,position.Z))} onSurface={walk.IsOnSurface(position.X,position.Z,position.Y)} ready={Ready(position)} seller={XYZ(sellerPoint)} sellerInterior={Interior(sellerPoint)} fixture={XYZ(fixture.Position)} fixtureInterior={Interior(fixture.Position)}");
            Path("actor-to-vendor-contact",position,sellerPoint);
            Path("actor-to-depot-fixture",position,fixture.Position);
            foreach(var waypoint in new[]{new Vector2(53620,-94700),new Vector2(53300,-94800)})
                if(Outdoor(waypoint.X,waypoint.Y) is {} road)
                    Path("actor-to-exterior",position,road);
                else log($"DEPOT_ROUTE052_EXTERIOR sample={surveys} x={F(waypoint.X)} z={F(waypoint.Y)} outdoorSnap=False");

            List<Vector3> Exits(TownBuilding home,string label,Vector3 interiorTarget)
            {
                string basis=label=="vendor"?Vendor:Depot;
                var found=w.Fixtures.DoorsByBuilding[home.Key].Concat(w.Fixtures.DoorsByBuilding[home.RuntimeKey??home.Key])
                    .Distinct().OrderBy(f=>f.Id,StringComparer.Ordinal).Take(4).ToArray();
                var outside=new List<Vector3>();
                foreach(var door in found)
                {
                    if(w.Fixtures.DoorSpotOf(door) is not {} spot||!Finite(spot.Centre)||!Finite(spot.Outward))continue;
                    var h=new Vector2(spot.Outward.X,spot.Outward.Z);
                    if(h.LengthSquared()<0.0001f)continue;
                    h=Vector2.Normalize(h);
                    log($"DEPOT_ROUTE052_DOOR sample={surveys} site={label} key={door.Id} centre={XYZ(spot.Centre)} foot={F(spot.Foot)} outward={XYZ(spot.Outward)} motion={door.Motion} locked={door.Lock?.EffectivelyLocked==true}");
                    // Resolve native exterior for BOTH portal sides; do not assume normal sign or terrain floor.
                    foreach(int sign in new[]{1,-1})
                    {
                        Vector3? candidate=null;
                        foreach(int distance in new[]{24,42,60})
                        {
                            float x=spot.Centre.X+h.X*distance*sign,z=spot.Centre.Z+h.Y*distance*sign;
                            if(Outdoor(x,z) is {} o&&MathF.Abs(o.Y-spot.Foot)<=22)
                            {candidate=o;break;}
                        }
                        if(candidate is not {} o2)continue;
                        outside.Add(o2);
                        string name=$"{label}-door-{outside.Count}";
                        Path("actor-to-"+name,position,o2);
                        if(Alias(Interior(interiorTarget),basis))Path(name+"-to-contact",o2,interiorTarget);
                    }
                }
                log($"DEPOT_ROUTE052_DOOR_SUMMARY sample={surveys} site={label} doors={found.Length} verifiedOutdoorPoints={outside.Count}");
                return outside;
            }
            var v=Exits(vendor,"vendor",sellerPoint);
            var d=Exits(depot,"depot",fixture.Position);
            if(v.Count>0&&d.Count>0)Path("vendor-exterior-to-depot-exterior",v[0],d[0]);
            log($"DEPOT_ROUTE052_DONE sample={surveys} tick={w.Tick} readOnly=True pathIsNotTravel=True");
        }
    }
}
