using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LebQa.NativeTownHaul052;

public sealed class Probe : IMod
{
    const string Town="155-rebirth-INGAME", Stone="1515-gamedata.base", Processor="1863-gamedata.base";
    const string Slot="Bridge-QA-NativeTownHaul052";
    static string? Env(string name)=>Environment.GetEnvironmentVariable(name);
    static bool Dir(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool FilePlain(string p)=>File.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static string Canon(string p)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
    static bool Eq(string? a,string? b)=>string.Equals(a,b,StringComparison.OrdinalIgnoreCase);
    static bool Key(string? x)=>x is {Length:>0 and <=180}&&x.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '.' or ':');

    public void Initialize(ModContext ctx)
    {
        if(Env("LEB052_TOWN_HAUL")!="OBSERVE-124-ONLY"||
           Env("MEITOU_DATA_DIR") is not {} p||!Path.IsPathFullyQualified(p)||
           Env("KENSHI_PATH") is not {} g||!Path.IsPathFullyQualified(g)||
           Env("LEB052_TOWN_HAUL_FROM") is not {} from||!Key(from)||
           Env("LEB052_TOWN_HAUL_INTO") is not {} into||!Key(into)||from==into||
           !ulong.TryParse(Env("LEB052_TOWN_HAUL_ACTOR"),out ulong lasting)||lasting==0)return;
        try
        {
            string profile=Canon(p),game=Canon(g);
            if(Path.GetDirectoryName(profile) is not {} run||
               !Regex.IsMatch(Path.GetFileName(run),@"^Kenshi-NativeTownHaul052-Run-[0-9]{8}-[0-9]{9}$")||
               !Eq(Path.GetDirectoryName(run),Canon(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)))||
               !Eq(profile,Path.Combine(run,"profile"))||!Eq(game,Path.Combine(run,"game"))||
               !Eq(Canon(ctx.Folder),Path.Combine(game,"mods","LEBNativeTownHaul052")))return;
            string saves=Path.Combine(profile,"save"),save=Path.Combine(saves,Slot);
            if(!new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder,saves,save}.All(Dir)||
               !FilePlain(Path.Combine(save,"quick.save")))return;
            ctx.AddSystem("leb-native-town-haul-observe-052",_=>new Watch(ctx.Log,save,from,into,lasting),SystemAnchor.End);
        }
        catch(Exception e)when(e is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("TOWNHAUL052 bad isolate "+e.GetType().Name);}
    }

    sealed class Watch(Action<string> log,string save,string from,string into,ulong lasting):ITickSystem,IWorldReady
    {
        const float Travel=65,Contact=40;
        long deadline,baselineTick,next,inputTick;
        bool active,done,sawJob,sawFetch,sawPickup,sawInput;
        CharacterId actor=CharacterId.None;
        Machine? originalSource,originalTarget;
        Inventory? originalGrid;
        Vector3? legsOrigin,pickup,previous;
        void Note(string code,object value)=>log("TOWNHAUL052 "+code+" "+JsonSerializer.Serialize(value));
        void Stop(string reason){done=true;Note("STOP",new{reason,sawJob,sawFetch,sawPickup,sawInput,observerMutated=false});}
        public void Ready(World w,bool fromSave)
        {
            active=fromSave&&Eq(w.Start.SaveFolder,save)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            deadline=w.Tick+30000;
            if(active)Note("ARMED",new{from,into,actor=lasting,readOnly=true});
        }
        static bool InZone(World w,Vector3 p)=>float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)&&
            w.ActiveZones?.Contains(WorldLayout.ZoneOf(p.X,p.Z))==true;
        static bool Exact(BuildSite b,int city,int owner)=>b is {TownBuilt:true,Complete:true,Destroyed:false,Stowed:false}&&
            b.TownSiteIndex==city&&b.Owner==owner;
        static bool CleanStone(ItemInstance i)=>i.Record==Stone&&i.Quantity==1&&!i.Death&&!i.Unique&&!i.IsLocked&&
            i.Lock is null&&i.Contents is null&&i.Mark.Equals(StolenMark.None)&&i.Charges==1&&i.MaxCharges==1;
        public void SlowWorld(World w)
        {
            if(!active||done||w.Tick<next)return;
            next=w.Tick+5;
            if(w.Tick>deadline){Stop("bounded-timeout");return;}
            if(w.Settings.Server is not null||w.Players.Seats.Count!=1||
               w.SystemOf<PopulationSystem>() is not {} pop||
               pop.Data.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var town])
            {Stop("world-or-exact-town-invalid");return;}
            int owner=pop.Data.FactionOfSite(town.Index);
            if(w.Buildings.Find(from) is not {} source||w.Buildings.Find(into) is not {} target||
               w.Machines.Find(from) is not {Data.IsStorageBuilding:true,Storage:{} grid,Closed:false} src||
               w.Machines.Find(into) is not {Data:{IsProductionBuilding:true,IsAutomatic:false},Farm:null,Craft:null,
                   Inputs.Length:1,Output:{Count:0}} dst)
            {if(baselineTick>0)Stop("loaded-endpoint-lost");return;}
            var demand=dst.Inputs[0];
            if(owner<0||owner==w.Player.Faction||!Exact(source,town.Index,owner)||!Exact(target,town.Index,owner)||
               !InZone(w,source.Position)||!InZone(w,target.Position)||target.Record!=Processor||
               demand.Item!=Stone||demand.Rate<=0||demand.Level!=0||dst.Operators!=0||
               Vector3.Distance(source.Position,target.Position)<Travel||
               Vector3.DistanceSquared(source.Position,target.Position)>ConstructionSystem.SourceRangeSquared)
            {Stop("endpoint-owner-zone-recipe-or-isolation-invalid");return;}
            if(originalGrid is not null&&(!ReferenceEquals(originalGrid,grid)||!ReferenceEquals(src,originalSource)||!ReferenceEquals(dst,originalTarget)))
            {Stop("endpoint-reference-changed");return;}

            // This is a conservative visible-registry rejection, not a proof
            // that a future 124 finder could never resolve another source.
            var rivals=w.Machines.All.Where(m=>m.Site!=from&&m.Site!=into)
                .Where(m=>w.Buildings.Find(m.Site) is not {} site||
                          Vector3.DistanceSquared(site.Position,target.Position)<=ConstructionSystem.SourceRangeSquared)
                .Where(m=>m.Storage?.Items.Any(i=>i.Record==Stone&&i.Quantity>0)==true||
                    m.Output is {Count:>0} output&&output.Recipe.Item==Stone||m.Craft is {Done.Count:>0})
                .Select(m=>m.Site).Distinct().Take(8).ToArray();
            if(rivals.Length!=0){Note("RIVALS",new{rivals});Stop("other-visible-donor");return;}

            var matches=Enumerable.Range(0,w.Characters.HighWater).Where(i=>
                w.Characters.Cold(i)?.LastingId.Value==lasting&&w.Characters.IsAlive(w.Characters.IdOf(i))).Take(2).ToArray();
            if(matches is not [var slot]){if(baselineTick>0||matches.Length>1)Stop("actor-missing-or-ambiguous");return;}
            var current=w.Characters.IdOf(slot);
            if(w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
               Medical:{Dead:false,Incapacitated:false},Inventory:{} inv} cold||
               cold.Age<0.9f||cold.Faction!=owner||cold.OrderQueue.Count!=0||!cold.Carrying.IsNone||!cold.CarriedBy.IsNone||
               CarrySystem.Asleep(w.Characters,slot)||
               w.Squads.Find(cold.SquadId) is not {Shop:null} team||team.Faction!=owner||team.Ai?.Contract is not null||
               !team.Members.Contains(current)||!InZone(w,w.Characters.Next[slot].Position))
            {Stop("exact-civic-carrier-no-longer-eligible");return;}
            if(!actor.IsNone&&actor!=current){Stop("actor-generation-changed");return;}
            var at=w.Characters.Next[slot].Position;
            if(previous is {} prev&&Vector3.Distance(at,prev)>100){Stop("discontinuous-actor-position");return;}
            previous=at;
            var carriedRows=inv.All().Concat(inv.Backpack?.Contents?.All()??[])
                .Distinct(System.Collections.Generic.ReferenceEqualityComparer.Instance).Cast<ItemInstance>()
                .Where(i=>i.Record==Stone).ToArray();
            if(carriedRows.Any(i=>!CleanStone(i))||grid.Items.Any(i=>!CleanStone(i))||
               ReferenceEquals(grid,inv)||ReferenceEquals(grid,inv.Backpack?.Contents))
            {Stop("aliased-or-nonplain-stock");return;}
            int a=grid.Items.Sum(i=>i.Quantity),b=carriedRows.Sum(i=>i.Quantity),c=demand.Count;
            if(a+b+c!=1){Stop("single-unit-conservation-failed");return;}
            int jobs=cold.Jobs.Count;
            bool exact124=cold.Jobs.Count==1&&cold.Jobs[0].Site==into&&cold.Jobs[0].Type==TaskType.OperateStorage;
            if(baselineTick==0)
            {
                if(a!=1||b!=0||c!=0||jobs!=0||cold.HaulSite is not null||cold.OperateSite is not null)
                {Stop("not-virgin-one-unit-baseline");return;}
                baselineTick=w.Tick;actor=current;originalSource=src;originalTarget=dst;originalGrid=grid;
                Note("BASELINE",new{w.Tick,from,into,stone=Stone,actor=actor.ToString(),lasting,a,b,c,noAssignment=true,
                    visibleScanNotAuthorization=true});
                return;
            }
            if(Enumerable.Range(0,w.Characters.HighWater).Any(i=>i!=slot&&w.Characters.Cold(i)?.Jobs.Any(j=>j.Site==from||j.Site==into)==true)||
               w.Platoons.All.Any(p=>p.Stored?.Members.Any(m=>m.Cold.Jobs.Any(j=>j.Site==from||j.Site==into))==true))
            {Stop("competing-visible-or-archived-job");return;}
            if(jobs!=0&&!exact124||cold.HaulSite is {} leg&&leg!=from||cold.HaulFetch is {} item&&item!=Stone)
            {Stop("unexpected-job-or-source");return;}
            bool running=exact124&&cold.Running is {Source:TaskSource.Job,Row:TaskType.OperateStorage,Job:0,Implicit:false}&&cold.OperateSite==into;
            if(running&&!sawJob){sawJob=true;Note("JOB124",new{w.Tick,actor=actor.ToString(),into});}
            if(running&&a==1&&b==0&&c==0&&cold.HaulSite==from&&cold.HaulFetch==Stone&&!sawFetch)
            {sawFetch=true;legsOrigin=at;Note("FETCH",new{w.Tick,from,into,a,b,c});}
            if(b==1&&!sawPickup)
            {
                if(!running||!sawFetch||!legsOrigin.HasValue||Vector3.Distance(at,legsOrigin.Value)<Travel||
                   Vector3.Distance(at,source.Position)>Contact)
                {Stop("pickup-without-exact-walk-or-contact");return;}
                pickup=at;sawPickup=true;Note("PICKUP",new{w.Tick,from,a,b,c});
            }
            if(c==1&&!sawInput)
            {
                if(!running||!sawPickup||!pickup.HasValue||Vector3.Distance(at,pickup.Value)<Travel||
                   Vector3.Distance(at,target.Position)>Contact)
                {Stop("input-without-exact-return-walk-or-contact");return;}
                sawInput=true;inputTick=w.Tick;
                Note("INPUT",new{w.Tick,into,a,b,c,onePhysicalUnit=true,observerMutated=false,noProductionClaim=true});
            }
            if(sawInput&&(a!=0||b!=0||c!=1)){Stop("balances-diverged-after-input");return;}
            if(sawInput&&w.Tick-inputTick>=600)
            {done=true;Note("PASS",new{w.Tick,from,into,onePhysicalInput=true,noDuplicate=true,noProductionClaim=true,observerMutated=false});}
        }
    }
}
