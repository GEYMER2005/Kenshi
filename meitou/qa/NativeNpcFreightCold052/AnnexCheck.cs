using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

namespace LebNpcFreightCold052;
internal sealed class AnnexCheck(Action<string> log,bool exteriorOnly):IDisposable
{
    const string Owner="defaultEmpireFactionSID", Town="18205206-LEBAuthoredDepot052QA-INGAME",
        Parent="18205201-LEBAuthoredDepot052QA-INGAME", ParentRecord="18205205-LEBAuthoredDepot052QA.mod",
        Full="44.11:"+Parent, Fixture=Full+"/0", Shelf="654-gamedata.base";
    static readonly Vector3 Approach=new(55383.7f,988.8585f,-94834.414f);
    static readonly Vector3 Contact=new(55381.297f,993.56323f,-94973.37f);
    static readonly (string path,string sha)[] Hashes=[
        ("LEBAuthoredDepot052QA.mod","CCDB2F5CC17874A1DB94CF24F25CF824E8E7FB24264900F538E20FD778233D5F"),
        (@"leveldata\interiors.level","A5C7B2242B8FED4DB3C61948C4595F255365154BD51DE998ED004FF1135BECD0"),
        (@"leveldata\leveldata.level","EB6704D6B91D674A8BCDA73821CC60E60AC4606933ABB946BBD705AF45FA3CE6"),
        (@"leveldata\zone.44.11.zone","055142DB663BF7E268992A9091821A4D5182E3EC506357BF81FB71152CF3ACE2")
    ];
    internal static bool Manifest(Stream stream)
    {
        try
        {
            using var json=JsonDocument.Parse(stream);
            var j=json.RootElement;
            return j.ValueKind==JsonValueKind.Object&&j.TryGetProperty("apiVersion",out var api)&&
                api.ValueKind==JsonValueKind.Number&&api.TryGetInt32(out int n)&&n==11&&
                j.TryGetProperty("entry",out var entry)&&entry.ValueKind==JsonValueKind.String&&entry.GetString()=="LebNpcFreightCold052.Probe"&&
                j.TryGetProperty("id",out var id)&&id.ValueKind==JsonValueKind.String&&id.GetString()=="leb-native-npc-freight-cold-052-qa"&&
                j.TryGetProperty("gameVersion",out var version)&&version.ValueKind==JsonValueKind.String&&version.GetString()=="0.52.0"&&
                j.TryGetProperty("assemblies",out var a)&&a.ValueKind==JsonValueKind.Array&&a.GetArrayLength()==1&&
                a[0].ValueKind==JsonValueKind.String&&a[0].GetString()=="NativeNpcFreightCold052.dll";
        }
        catch(JsonException){return false;}
    }
    internal static bool Assets(string game)
    {
        if(Environment.GetEnvironmentVariable("KENSHI_PATH")!=game)return false;
        string mods=Path.Combine(game,"mods"),layer=Path.Combine(mods,"LEBAuthoredDepot052QA");
        bool Plain(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
        if(!new[]{game,mods,layer,Path.Combine(layer,"leveldata")}.All(Plain)||
           !Directory.EnumerateFileSystemEntries(mods).Select(Path.GetFileName).OrderBy(x=>x,StringComparer.Ordinal)
              .SequenceEqual(new[]{"LEBAuthoredDepot052QA","LEBNpcFreightCold052QA"})||
           Directory.EnumerateFileSystemEntries(layer).Count()!=2||
           Directory.EnumerateFileSystemEntries(Path.Combine(layer,"leveldata")).Count()!=3)return false;
        foreach(var (name,sha) in Hashes)
        {
            string file=Path.Combine(layer,name);
            if(!Plain(file))return false;
            using var stream=File.OpenRead(file);
            if(Convert.ToHexString(SHA256.HashData(stream))!=sha)return false;
        }
        string manifest=Path.Combine(mods,"LEBNpcFreightCold052QA","meitou.json");
        if(!Plain(Path.GetDirectoryName(manifest)!)||!Plain(manifest))return false;
        using var meta=File.OpenRead(manifest);
        if(Convert.ToHexString(SHA256.HashData(meta))!="EC41A49956C7D360254FE24FE3C3642521BEF6236EC44215694AF613F2266DB7")return false;
        meta.Position=0;
        return Manifest(meta);
    }
    PathService? service;
    long sent, nextLog, request;
    string? last,lastDoor;
    long nextDoor;
    Vector3 origin;
    int leg;
    object? portal;
    Action? dispose;
    public void Dispose(){dispose?.Invoke();dispose=null;service=null;}
    bool Wait(World w,string why)
    {
        if(last!=why||w.Tick>=nextLog){log($"NPC_ANNEX052_GATE tick={w.Tick} result={why} readOnly=True");last=why;nextLog=w.Tick+600;}
        if(service is null)return false;
        Dispose();log("NPC_ANNEX052_END pass=False path precondition changed");return true;
    }
    static bool Alias(string? key)=>key is Parent or Full;
    static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
    static bool Mesh(World w,Vector3 p)
    {
        if(!CustodyGate.Finite(p))return false;
        var zone=WorldLayout.ZoneOf(p.X,p.Z);
        return w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
               w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(p.X,p.Z);
    }
    internal static bool ReadyMesh(World w,Vector3 start,bool outsideOnly)=>Mesh(w,start)&&Mesh(w,Approach)&&(outsideOnly||Mesh(w,Contact));
    static bool Stand(World w,Vector3 p)=>Mesh(w,p)&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&
        w.Walkability.TryStand(p.X,p.Z,p.Y,out float floor)&&Math.Abs(p.Y-floor)<=1;
    bool Exterior(World w,CharacterId actor,CharacterCold c,Vector3 actual)
    {
        var walk=w.Walkability;
        bool Outside(Vector3 p)=>Mesh(w,p)&&string.IsNullOrEmpty(walk.InteriorNear(p,1f));
        if(!Stand(w,actual)||!Stand(w,Approach)||!Outside(actual)||!Outside(Approach)||
           c.InCombat||c.Fleeing||c.Medical is not {Incapacitated:false})
            return Wait(w,"exterior-actor-or-contact-native-stand-unconfirmed");
        if(service is null)
        {
            origin=actual;sent=w.Tick;
            service=new PathService(walk,synchronous:false);var own=service;dispose=own.Dispose;
            request=own.Submit(actor,PathService.NpcOwner,actual,Approach,CombatSteering.Radius(c),WaterCost.Of(c),c.RoadPreference);
            log("NPC_ANNEX_EXTERIOR052_REQUEST strictExteriorOnly=True readOnly=True");return false;
        }
        if(w.Tick-sent>300||Vector3.Distance(actual,origin)>1)
            return Wait(w,"exterior-path-timeout-or-live-origin-drift");
        var results=service.Drain();
        if(results.Count==0)return false;
        if(results.Count!=1||results[0].Character!=actor||results[0].Id!=request)
            return Wait(w,"exterior-exact-response-mismatch");
        var r=results[0].Path;var pts=r.Points;
        if(!r.Found||r.Unreachable||r.IsProvisional||pts.Count is <1 or >192||r.Exact<pts.Count||
           pts.Any(x=>!Outside(x))||Vector3.Distance(pts[^1],Approach)>1)
            return Wait(w,"exterior-path-incomplete-or-interior");
        float length=0;
        var prev=origin;
        foreach(var pt in pts)
        {
            float span=Vector3.Distance(prev,pt);
            if(!float.IsFinite(span)||span>1600||length+span>2200)return Wait(w,"exterior-route-span-unbounded");
            int samples=(int)MathF.Ceiling(span/12);
            for(int j=1;j<samples;j++)
                if(!Outside(Vector3.Lerp(prev,pt,(float)j/samples)))return Wait(w,"exterior-segment-sample-mesh-or-interior");
            length+=span;prev=pt;
        }
        Dispose();
        log(FormattableString.Invariant($"NPC_ANNEX_EXTERIOR052_END pass=True points={pts.Count} length={length:R} residual={Vector3.Distance(pts[^1],Approach):R} walked=False interiorQueried=False custodyAuthorized=False readOnly=True"));
        return true;
    }
    internal bool Observe(World w,CharacterId actor,CharacterCold c,Vector3 actual)
    {
        if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var site])
            return Wait(w,"authored-town-not-live-or-masked");
        int owner=pd.FactionOfSite(site.Index);
        if(owner<0||owner!=c.Faction||pd.FactionId(owner)!=Owner||
           site.Buildings.Where(x=>Alias(x.Key)&&x.BuildingId==ParentRecord).Take(2).ToArray() is not [var home]||
           pd.LevelOwnerOf(home,owner)!=owner||home.IsShop||home.InteriorLayout!="LEB QA Depot"||
           !home.HasInterior||!string.IsNullOrEmpty(home.ResidentsTemplate)||w.Fixtures.IsDestroyed(home))
            return Wait(w,"exact-owned-nonresidential-authored-room-unconfirmed");
        if(!ReadyMesh(w,actual,exteriorOnly))return Wait(w,"cross-zone-native-mesh-incomplete");
        if(home.LayoutBuildings.Where(x=>x.Id==Fixture&&x.RecordId==Shelf).Take(2).ToArray() is not [var child]||
           home.Fixtures.Where(x=>x.Id==Fixture&&x.RecordId==Shelf).Take(2).ToArray() is not [var decl]||
           decl.HoldsShopStock||decl.SellsToShoppers||w.Fixtures.Find(Fixture) is not {Contents:{} grid} f||
           f.RecordId!=Shelf||f.Owner!=owner||f.Lock?.EffectivelyLocked==true||grid.Items.Count!=0||
           Vector3.Distance(child.Position,f.Position)>1||
           w.Squads.All.Any(s=>Alias(s.HomeBuilding?.Key)||Alias(s.AssignedHome)||
             (s.Shop is {} shop&&(Alias(shop.Building)||ReferenceEquals(shop.Stock,grid)||shop.Containers.Contains(Fixture)))))
            return Wait(w,"exact-empty-native-grid-or-alias-unconfirmed");
        if(exteriorOnly)return Exterior(w,actor,c,actual);
        var choices=w.Fixtures.DoorsByBuilding[home.Key].Concat(w.Fixtures.DoorsByBuilding[home.RuntimeKey??home.Key])
            .Distinct().Take(5).ToArray();
        if(choices.Where(x=>x.Id==Full+"#0").Take(2).ToArray() is not [var door])
            return Wait(w,$"exact-door-missing-or-ambiguous candidates={choices.Length}");
        if(door.Kind!=FixtureKind.Door||door.Owner!=owner)
            return Wait(w,"native-door-kind-or-owner-mismatch");
        if(w.Fixtures.DoorSpotOf(door) is not {} spot||!Mesh(w,door.Position))
            return Wait(w,"exact-door-spot-or-mesh-unavailable");
        bool locked=door.Lock?.EffectivelyLocked==true,broken=door.Lock?.IsBroken==true;
        int place=w.Sight.PlaceAtPoint(Contact);
        string? room=place>=0?w.Sight.PlaceKey(place):null;
        bool? candidateCanEnter=null;
        if(!locked&&!broken&&Alias(room)&&Alias(w.Walkability.InteriorNear(Contact,1))&&Stand(w,Contact)&&
           w.SystemOf<LockSystem>() is {} locks&&w.Characters.TryResolveNext(actor,out var ix)&&
           !Alias(w.Sight.BuildingOf(ix)))
            candidateCanEnter=locks.CanEnter(w,ix,Contact);
        string facts=$"key={door.Id} kind={door.Kind} owner={door.Owner} motion={door.Motion} locked={locked} broken={broken} sightRoom={room??"-"} nativeCanEnter={candidateCanEnter?.ToString()??"unqualified"}";
        if(lastDoor!=facts||w.Tick>=nextDoor)
        {
            lastDoor=facts;nextDoor=w.Tick+600;
            log($"NPC_ANNEX052_DOOR tick={w.Tick} {facts} canEnterIsClassifierOnly=True noDoorAction=True readOnly=True");
        }
        if(broken)return Wait(w,"exact-door-broken");
        if(locked)return Wait(w,"exact-door-locked");
        if(door.Motion!=DoorMotion.Open)return Wait(w,"exact-door-motion-"+door.Motion);
        var walk=w.Walkability;
        if(!Stand(w,actual)||!Stand(w,Approach)||!Stand(w,Contact)||
           !string.IsNullOrEmpty(walk.InteriorNear(actual,1))||!string.IsNullOrEmpty(walk.InteriorNear(Approach,1))||
           !Alias(walk.InteriorNear(Contact,1))||Vector3.Distance(f.Position,Contact)>12||Math.Abs(f.Position.Y-Contact.Y)>5)
            return Wait(w,"unverified-stand-or-exact-interior-contact");
        if(portal is not null&&(!ReferenceEquals(portal,door)||Vector3.Distance(actual,origin)>1))
            return Wait(w,"portal-or-actual-origin-changed");
        if(service is null)
        {
            portal=door;origin=actual;sent=w.Tick;
            service=new PathService(walk,synchronous:false);var own=service;dispose=own.Dispose;
            request=own.Submit(actor,PathService.NpcOwner,actual,Approach,CombatSteering.Radius(c),WaterCost.Of(c),c.RoadPreference);
            log("NPC_ANNEX052_REQUEST leg=1 readOnly=True");return false;
        }
        if(w.Tick-sent>300)return Wait(w,"native-path-timeout");
        var results=service.Drain();
        if(results.Count==0)return false;
        if(results.Count!=1||results[0].Character!=actor||results[0].Id!=request)return Wait(w,"native-path-response-mismatch");
        var r=results[0].Path;var pts=r.Points;
        if(!r.Found||r.Unreachable||r.IsProvisional||pts.Count is <1 or >192||r.Exact<pts.Count||
           pts.Any(x=>!Mesh(w,x))||Vector3.Distance(pts[^1],leg==0?Approach:Contact)>1)
            return Wait(w,$"leg-{leg+1}-native-path-incomplete");
        if(leg==0)
        {
            if(pts.Any(x=>!string.IsNullOrEmpty(walk.InteriorNear(x,1))))return Wait(w,"leg-one-enters-interior");
            leg=1;sent=w.Tick;
            request=service.Submit(actor,PathService.NpcOwner,Approach,Contact,CombatSteering.Radius(c),WaterCost.Of(c),c.RoadPreference);
            log("NPC_ANNEX052_REQUEST leg=2 readOnly=True");return false;
        }
        var normal=Flat(spot.Outward);
        if(normal.LengthSquared()<0.01f)return Wait(w,"degenerate-native-door-normal");
        normal=Vector2.Normalize(normal);
        var prev=Approach;bool crossed=false, inside=false;
        foreach(var pt in pts)
        {
            var key=walk.InteriorNear(pt,1);
            if(!string.IsNullOrEmpty(key))
            {if(!Alias(key))return Wait(w,"foreign-interior-on-portal-leg");inside=true;}
            else if(inside)return Wait(w,"portal-leg-left-exact-room");
            float a=Vector2.Dot(Flat(prev-spot.Centre),normal),b=Vector2.Dot(Flat(pt-spot.Centre),normal);
            if(a>0&&b<=0&&a-b>0.01f)
            {
                var crossing=Vector3.Lerp(prev,pt,a/(a-b));
                crossed|=Vector2.Distance(Flat(crossing-spot.Centre),Vector2.Zero)<=12&&Math.Abs(crossing.Y-spot.Foot)<=5;
            }
            prev=pt;
        }
        if(!crossed||!inside)return Wait(w,"exact-open-door-crossing-not-demonstrated");
        Dispose();log("NPC_ANNEX052_END pass=True twoExactNativePlans=True walked=False custodyAuthorized=False readOnly=True");return true;
    }
}
