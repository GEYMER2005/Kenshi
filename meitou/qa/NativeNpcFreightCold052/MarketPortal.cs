using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;

namespace LebNpcFreightCold052;
// Different acceptance scene: vanilla shop frontage, not warehouse or freight custody.
internal sealed class MarketPortal(Action<string> log):IDisposable
{
    const string Town="155-rebirth-INGAME", Owner="defaultEmpireFactionSID", Site="43.11:12-Newwworld-INGAME", Short="12-Newwworld-INGAME";
    static readonly Vector3 Target=new(53158.21f,1007.78754f,-95269.16f);
    PathService? paths;
    long sent,request,nextLog;
    string? last;
    Vector3 origin;
    Fixture? opened;
    bool ready;
    internal static bool Assets(string game)
    {
        if(Environment.GetEnvironmentVariable("KENSHI_PATH")!=game)return false;
        static bool Plain(string s)=>(File.GetAttributes(s)&FileAttributes.ReparsePoint)==0;
        var mods=Path.Combine(game,"mods");var mod=Path.Combine(mods,"LEBNpcFreightCold052QA");
        if(!new[]{game,mods,mod}.All(Plain)||Directory.EnumerateFileSystemEntries(mods).Count()!=1||
           Directory.EnumerateFileSystemEntries(mod).Count()!=3)return false;
        var manifest=Path.Combine(mod,"meitou.json");
        var data=Path.Combine(mod,"LEBNpcFreightCold052QA.mod");
        if(!Plain(manifest)||!Plain(data))return false;
        using var f=File.OpenRead(manifest);
        using var empty=File.OpenRead(data);
        if(Convert.ToHexString(SHA256.HashData(f))!="EC41A49956C7D360254FE24FE3C3642521BEF6236EC44215694AF613F2266DB7"||
           Convert.ToHexString(SHA256.HashData(empty))!="E318467CC13AA0E4F0B5DF48D6EFE8D5E581137A45CFC81B827ECCDF6725B20E")return false;
        f.Position=0;return AnnexCheck.Manifest(f);
    }
    public void Dispose(){paths?.Dispose();paths=null;}
    bool Wait(World w,string why)
    {
        if(last!=why||w.Tick>=nextLog){log($"NPC_BAKERY052_GATE tick={w.Tick} result={why} readOnly=True");last=why;nextLog=w.Tick+600;}
        if(paths is null)return false;
        Dispose();log("NPC_BAKERY052_END pass=False after-submit-scope-or-path-failure");return true;
    }
    static bool Alias(string? key)=>key is Site or Short;
    static Vector2 Flat(Vector3 p)=>new(p.X,p.Z);
    static bool Mesh(World w,Vector3 p)
    {
        if(!CustodyGate.Finite(p))return false;
        var z=WorldLayout.ZoneOf(p.X,p.Z);
        return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&
               !w.Walkability.AwaitsMesh(p.X,p.Z);
    }
    static bool Stand(World w,Vector3 p)=>Mesh(w,p)&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y)&&
        w.Walkability.TryStand(p.X,p.Z,p.Y,out var floor)&&MathF.Abs(floor-p.Y)<=1;
    internal bool Observe(World w,CharacterId actor,CharacterCold c,Vector3 actual)
    {
        if(!ready&&Mesh(w,actual)&&Mesh(w,Target))
        {
            ready=true;log($"NPC_ANNEX052_READY tick={w.Tick} nativeMesh=True exactLiveCustody=True readOnly=True");
        }
        if(w.SystemOf<PopulationSystem>()?.Data is not {} p||p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var site])
            return Wait(w,"native-sho-battai-not-live");
        int owner=p.FactionOfSite(site.Index);
        if(owner<0||owner!=c.Faction||p.FactionId(owner)!=Owner||
           site.Buildings.Where(x=>Alias(x.Key)&&x.BuildingId=="4028-TwoStorey.mod").Take(2).ToArray() is not [var home]||
           !home.IsShop||!home.HasInterior||w.Fixtures.IsDestroyed(home)||p.LevelOwnerOf(home,owner)!=owner)
            return Wait(w,"exact-owned-vanilla-bakery-room-unconfirmed");
        if(w.Squads.All.Where(s=>s.Faction==owner&&s.Town==site.Index&&s.Shop is {} shop&&Alias(shop.Building)&&
             w.Characters.TryResolveNext(s.Leader,out int lid)&&w.Characters.Cold(lid) is {IsPlayer:false,RecordId:"56138-rebirth.mod",Medical:{Dead:false}})
             .Take(2).Count()!=1)
            return Wait(w,"exact-native-merchant-not-bound");
        if(!Stand(w,actual)||!Stand(w,Target)||w.Walkability.InteriorNear(actual,1) is {} source&&source.Length!=0||
           !Alias(w.Walkability.InteriorNear(Target,1))||c.InCombat||c.Fleeing||c.Medical is not {Incapacitated:false})
            return Wait(w,"native-carrier-or-bakery-floor-unconfirmed");
        if(w.Fixtures.DoorsByBuilding[home.Key].Concat(w.Fixtures.DoorsByBuilding[home.RuntimeKey??home.Key])
           .Distinct().Take(2).ToArray() is not [var door]||door.Kind!=FixtureKind.Door||door.Owner!=owner||
           door.IsGate||w.Fixtures.DoorSpotOf(door) is not {} spot||!Mesh(w,door.Position))
            return Wait(w,"one-exact-native-bakery-portal-unconfirmed");
        if(door.Lock is {EffectivelyLocked:true} or {IsBroken:true})return Wait(w,"native-bakery-door-locked-or-broken");
        if(door.Motion!=DoorMotion.Open)return Wait(w,"exact-native-bakery-door-"+door.Motion);
        if(paths is null)
        {
            opened=door;origin=actual;sent=w.Tick;
            paths=new PathService(w.Walkability,synchronous:false);
            request=paths.Submit(actor,PathService.NpcOwner,actual,Target,CombatSteering.Radius(c),WaterCost.Of(c),c.RoadPreference);
            log($"NPC_BAKERY052_REQUEST tick={w.Tick} exactOpenUnforcedDoor={door.Id} readOnly=True");
            return false;
        }
        if(!ReferenceEquals(door,opened)||w.Tick-sent>300||Vector3.Distance(origin,actual)>1)
            return Wait(w,"exact-portal-or-carrier-origin-changed");
        var answers=paths.Drain();
        if(answers.Count==0)return false;
        if(answers.Count!=1||answers[0].Character!=actor||answers[0].Id!=request)return Wait(w,"exact-path-reply-mismatch");
        var path=answers[0].Path;var pts=path.Points;
        if(!path.Found||path.Unreachable||path.IsProvisional||pts.Count is <1 or >192||path.Exact<pts.Count||
           pts.Any(q=>!Mesh(w,q))||Vector3.Distance(pts[^1],Target)>1)return Wait(w,"native-path-incomplete");
        var normal=Flat(spot.Outward);
        if(normal.LengthSquared()<0.01f)return Wait(w,"native-door-normal-unconfirmed");
        normal=Vector2.Normalize(normal);
        float length=0;bool crossed=false,entered=false;var prev=origin;
        foreach(var q in pts)
        {
            length+=Vector3.Distance(prev,q);
            if(!float.IsFinite(length)||length>2400)return Wait(w,"bounded-path-length-exceeded");
            var room=w.Walkability.InteriorNear(q,1);
            if(!string.IsNullOrEmpty(room)){if(!Alias(room))return Wait(w,"foreign-room");entered=true;}
            else if(entered)return Wait(w,"path-leaves-exact-room");
            float a=Vector2.Dot(Flat(prev-spot.Centre),normal),b=Vector2.Dot(Flat(q-spot.Centre),normal);
            if(a>0&&b<=0&&a-b>0.01f)
            {
                var cross=Vector3.Lerp(prev,q,a/(a-b));
                crossed|=Vector2.Distance(Flat(cross),Flat(spot.Centre))<=12&&MathF.Abs(cross.Y-spot.Foot)<=5;
            }
            prev=q;
        }
        if(!crossed||!entered)return Wait(w,"no-demonstrated-crossing-of-exact-open-bakery-door");
        Dispose();
        log(FormattableString.Invariant($"NPC_BAKERY052_END pass=True nativeDoor={door.Id} points={pts.Count} length={length:R} walked=False accessProved=False custodyAuthorized=False readOnly=True"));
        return true;
    }
}
