using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Modding;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LebQa.NaturalCaravan052;

// Watches known vanilla experiment templates, never sets trace fields or asks the
// engine to spawn, move, trade, materialize, assign IDs, or save anything.
public sealed class NaturalCaravanProbe : IMod
{
    const string Mode="LEB052-OBSERVE-NATURAL-CARAVAN";
    static readonly StringComparison Cmp=StringComparison.OrdinalIgnoreCase;
    static readonly Dictionary<string,string> Targets=new(StringComparer.Ordinal)
    {
        ["1161-gamedata.base"]="1088-gamedata.base",
        ["43970-rebirth.mod"]="1083-gamedata.base",
        ["47188-Dialogue.mod"]="18000-gamedata.base",
        ["62820-rebirth.mod"]="18000-gamedata.base",
        ["62819-rebirth.mod"]="18000-gamedata.base",
        ["63537-rebirth.mod"]="42097-rebirth.mod"
    };
    static string Canonical(string p)=>Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
    static bool Dir(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("LEB052_NATURAL_CARAVAN_MODE")!=Mode||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||
           !Path.IsPathFullyQualified(rawProfile)||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            string profile=Canonical(rawProfile),game=Canonical(rawGame);
            string? root=Path.GetDirectoryName(profile);
            if(root is null||
               !Regex.IsMatch(Path.GetFileName(root),@"^Kenshi-NaturalCaravan052-Run-[0-9]{8}-[0-9]{9}$")||
               !string.Equals(Path.GetDirectoryName(root),Canonical(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)),Cmp)||
               !string.Equals(profile,Path.Combine(root,"profile"),Cmp)||
               !string.Equals(game,Path.Combine(root,"game"),Cmp)||
               !string.Equals(Canonical(ctx.Folder),Path.Combine(game,"mods","LEBNaturalCaravan052"),Cmp)||
               !new[]{root,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Dir))return;
            ctx.AddSystem("leb-natural-caravan-observe-052",_=>new Watch(ctx.Log),SystemAnchor.End);
            if(Environment.GetEnvironmentVariable("LEB052_NATURAL_CARAVAN_SALE")=="ONE-WILD-HIVER-CLOTH")
                ctx.AddSystem("leb-natural-caravan-sale-052",_=>new WildSale(ctx.Log),SystemAnchor.End);
        }
        catch(Exception e)when(e is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("NATCAR052 isolate refused: "+e.GetType().Name);}
    }

    sealed class Watch(Action<string> log): ITickSystem,IWorldReady
    {
        private const float Radius=16000;
        private sealed record Footstep(Vector2 Position,long Tick,PlatoonState State,int NativeTarget,int Mission,int Reports);
        private readonly Dictionary<ulong,Footstep> history=[];
        private readonly HashSet<ulong> loaded=[];
        private long next;
        private int samples;
        private bool allowed,done;

        private sealed record WildFootstep(CharacterId Leader,Vector3 Position,long Tick,int Mission,int Reports);
        private readonly Dictionary<int,WildFootstep> wildHistory=[];
        private readonly HashSet<int> wildBirths=[];
        private bool traceBirth;

        public void CharacterSpawned(World w,in CharacterSpawned spawn)
        {
            if(!allowed||!traceBirth||done||w.Settings.Server is not null||spawn.Kind!=CharacterSpawnKind.Wild||
                spawn.IsRespawn||wildBirths.Count>=192||!Targets.TryGetValue(spawn.TemplateId,out string? claimed)||
                w.SystemOf<PopulationSystem>()?.Data is not {} p||p.FactionId(spawn.Faction)!=claimed||
                !wildBirths.Add(spawn.SquadId))return;
            log("NATCAR052 WILD_BIRTH "+JsonSerializer.Serialize(new{tick=w.Tick,squad=spawn.SquadId,
                template=spawn.TemplateId,owner=claimed,character=spawn.Character.ToString(),site=spawn.Site,
                kind=spawn.Kind.ToString(),observedCallback=true}));
        }

        // A fresh PopulationWild squad is loaded directly into World.Squads, often
        // without any PlatoonId. Only a unique sector's native state owns the witness.
        private HashSet<int> ObserveWild(World w,PopulationSystem pop,Vector2 center)
        {
            var sites=new Dictionary<int,WildSite>();
            var ambiguous=new HashSet<int>();
            foreach(var site in pop.WildSites)
            {
                if(site.Kind!=WildKind.Sector||pop.WildStatusOf(site.Index)!=SiteStatus.Loaded)continue;
                foreach(int id in pop.WildSquadsOf(site.Index))
                {
                    if(!sites.TryAdd(id,site)&&sites[id].Index!=site.Index)ambiguous.Add(id);
                }
            }
            var directlySeen=new HashSet<int>();
            int qualified=0;
            foreach(var (id,site) in sites.OrderBy(x=>x.Key))
            {
                if(ambiguous.Contains(id)||w.Squads.Find(id) is not {} crew||
                    !Targets.TryGetValue(crew.TemplateId,out var owner)||pop.Data.FactionId(crew.Faction)!=owner||
                    crew.Faction==w.Players.Seats[0].Faction.Index||
                    !crew.Members.Contains(crew.Leader)||!w.Characters.IsAlive(crew.Leader)||
                    !w.Characters.TryResolveNext(crew.Leader,out int leaderSlot)||
                    w.Characters.Cold(leaderSlot) is not {IsPlayer:false} cold||cold.Faction!=crew.Faction||
                    w.Platoons.Find(crew.PlatoonId) is {Held:true} or {ModSpawned:true} or {Campaign:not null})continue;
                var pos=w.Characters.Next[leaderSlot].Position;
                if(!Finite(pos)||Vector2.DistanceSquared(center,new(pos.X,pos.Z))>Radius*Radius||
                    w.ActiveZones?.Contains(WorldLayout.ZoneOf(pos.X,pos.Z))!=true)continue;
                directlySeen.Add(id);
                qualified++;
                int mission=crew.Ai?.MissionTown??-1;
                bool known=wildHistory.TryGetValue(id,out var prior);
                bool same=known&&prior!.Leader==crew.Leader;
                float? delta=same?Vector3.Distance(prior!.Position,pos):null;
                if((!known&&wildHistory.Count>=192)||
                   (known&&prior!.Reports>=10)||
                   (same&&(w.Tick-prior!.Tick<300||(delta<25&&prior.Mission==mission))))continue;

                var packs=LivePacks(w,crew.Members).ToArray();
                var bagRows=InventoryRows(packs);
                // Shop.Stock may be virtual, and must never be merged into worn
                // actor rows (nor counted at all as fallback if it aliases one).
                var store=crew.Shop?.UsesBags==false&&crew.Shop.Stock is {} stock&&
                    Disjoint(packs,stock)?InventoryRows([stock]):[];
                int emitted=known?prior!.Reports+1:1;
                wildHistory[id]=new(crew.Leader,pos,w.Tick,mission,emitted);
                string? biome=pop.Data.Biomes is {} table&&site.Group>=0&&site.Group<table.Groups.Count
                    ? table.Groups[site.Group].Name:null;
                log("NATCAR052 WILD_WITNESS "+JsonSerializer.Serialize(new{tick=w.Tick,registry="native-wild-sector",squad=id,
                    sector=site.Index,sectorZoneX=site.Zone.X,sectorZoneZ=site.Zone.Y,biome,
                    state="Loaded",wild=true,nativeFaction=owner,template=crew.TemplateId,
                    optionalPlatoon=crew.PlatoonId>=0?(int?)crew.PlatoonId:null,leader=crew.Leader.ToString(),
                    leaderStable=cold.LastingId.Value>0?cold.LastingId.Value.ToString():null,
                    continuousLiveLeader=same,delta=delta,liveX=pos.X,liveY=pos.Y,liveZ=pos.Z,
                    nativeSquadTown=TownId(pop.Data,crew.Town),liveMissionTown=TownId(pop.Data,mission),
                    currentAi=crew.Ai?.Current?.Id,liveMembers=crew.Members.Count,
                    usingNativeShopBags=crew.Shop?.UsesBags,wornBackpackStock=bagRows,virtualShopFallback=store,
                    spawnCallbackWitnessed=wildBirths.Contains(id),provenTownOwnership=false,paidFreight=false}));
            }
            if(samples%10==1)
                log($"NATCAR052 WILD_SCAN tick={w.Tick} nativeSectorEntries={sites.Count} ambiguous={ambiguous.Count} loadedMatches={qualified} previouslySeen={wildHistory.Count}");
            return directlySeen;
        }

        private static IEnumerable<Inventory> LivePacks(World w,IEnumerable<CharacterId> members)
        {
            foreach(var id in members.Distinct())
                if(w.Characters.IsAlive(id)&&w.Characters.TryResolveNext(id,out var i)&&
                    w.Characters.Cold(i) is {IsPlayer:false,Inventory.Backpack.Contents:{} pack})
                    yield return pack;
        }

        public void Ready(World w,bool fromSave)
        {
            allowed=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            traceBirth=Environment.GetEnvironmentVariable("LEB052_NATURAL_CARAVAN_SPAWN_TRACE")=="1";
            if(allowed)log("NATCAR052 ARMED fresh world, read-only");
        }

        public void SlowWorld(World w)
        {
            if(!allowed||done||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                w.SystemOf<PopulationSystem>() is not {} population)return;
            var p=population.Data;
            next=w.Tick+150;
            if(++samples>150)
            {
                done=true;
                log($"NATCAR052 END distinctCandidates={history.Count} loaded={loaded.Count} wildLoaded={wildHistory.Count} wildBirths={wildBirths.Count} boundedSamples=150 runtimeObserverOnly=True");
                return;
            }

            var selected=w.Players.Seats[0].Selection.FirstOrDefault();
            if(!w.Characters.TryResolveNext(selected,out int player) || w.Characters.Cold(player) is not {IsPlayer:true})return;
            var at=w.Characters.Next[player].Position;
            if(!Finite(at))return;
            var center=new Vector2(at.X,at.Z);
            var directlySeen=ObserveWild(w,population,center);
            var active=w.Platoons.All.Where(x=>!directlySeen.Contains(x.SquadId)&&!x.ModSpawned&&!x.Pinned&&!x.Dead&&!x.Held&&x.Campaign is null&&
                Targets.TryGetValue(x.TemplateId,out var owner)&&p.FactionId(x.Faction)==owner&&
                Finite(x.Position)&&Vector2.DistanceSquared(center,x.Position)<=Radius*Radius)
                .OrderBy(x=>Vector2.DistanceSquared(center,x.Position)).ThenBy(x=>x.Id).Take(24).ToArray();
            if(samples%10==1)
                log($"NATCAR052 SCAN tick={w.Tick} nativeMatchingWithinRadius={active.Length} previouslySeen={history.Count}");

            foreach(var group in active)
            {
                if(group.Key==0||(!history.ContainsKey(group.Key)&&history.Count>=192))continue;
                int mission=-1,nativeTown=-1;
                string? currentAi=null,leaderStable=null;
                CharacterId leader=CharacterId.None;
                float? liveX=null,liveY=null,liveZ=null;
                bool? usesBags=null;
                Qty[] packGoods=[],fallbackStock=[];
                if(group.State==PlatoonState.Loaded&&w.Squads.Find(group.SquadId) is {} crew&&
                    crew.PlatoonId==group.Id&&crew.Faction==group.Faction&&
                    w.Characters.IsAlive(crew.Leader)&&w.Characters.TryResolveNext(crew.Leader,out int leaderSlot)&&
                    w.Characters.Cold(leaderSlot) is {IsPlayer:false} cold)
                {
                    leader=crew.Leader;
                    loaded.Add(group.Key);
                    leaderStable=cold.LastingId.Value>0?cold.LastingId.Value.ToString():null;
                    var live=w.Characters.Next[leaderSlot].Position;
                    if(Finite(live)){liveX=live.X;liveY=live.Y;liveZ=live.Z;}
                    nativeTown=crew.Town;mission=crew.Ai?.MissionTown??-1;currentAi=crew.Ai?.Current?.Id;
                    usesBags=crew.Shop?.UsesBags;
                    var invs=LivePacks(w,crew.Members).ToArray();
                    packGoods=InventoryRows(invs);
                    if(crew.Shop is {Stock:{} stock}&&usesBags==false&&Disjoint(invs,stock))fallbackStock=InventoryRows([stock]);
                }
                else if(group.Stored is {} archived)
                {
                    leaderStable=archived.Members.Where(x=>x.Leader&&!x.Cold.IsPlayer&&x.Cold.LastingId.Value!=0)
                        .Select(x=>x.Cold.LastingId.Value.ToString()).Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var exact] ? exact:null;
                    var invs=archived.Members.Where(x=>!x.Cold.IsPlayer)
                        .Select(x=>x.Cold.Inventory?.Backpack?.Contents).OfType<Inventory>().ToArray();
                    packGoods=InventoryRows(invs);
                    usesBags=archived.Shop?.UsesBags;
                    if(archived.Shop is {Stock:{} stored}&&usesBags==false&&Disjoint(invs,stored))fallbackStock=InventoryRows([stored]);
                }

                bool seen=history.TryGetValue(group.Key,out var old);
                float? travelled=seen?Vector2.Distance(old!.Position,group.Position):null;
                if(seen && (old!.Reports>=10 || w.Tick-old.Tick<450||
                    (travelled<25&&old.State==group.State&&old.NativeTarget==group.Target&&old.Mission==mission)))continue;
                history[group.Key]=new(group.Position,w.Tick,group.State,group.Target,mission,seen?old!.Reports+1:1);
                log("NATCAR052 WITNESS "+JsonSerializer.Serialize(new{tick=w.Tick,platoon=group.Id,key=group.Key.ToString(),
                    nativeFaction=p.FactionId(group.Faction),template=group.TemplateId,state=group.State.ToString(),
                    wild=group.Wild,x=group.Position.X,z=group.Position.Y,delta=travelled,liveX,liveY,liveZ,
                    leader=leader.IsNone?null:leader.ToString(),leaderStable,nativeOrigin=TownId(p,group.Origin),
                    nativeSquadTown=TownId(p,nativeTown),registeredTarget=TownId(p,group.Target),
                    liveMissionTown=TownId(p,mission),job=group.Job.ToString(),currentAi,group.Package,group.RouteStep,
                    usingNativeShopBags=usesBags,wornBackpackStock=packGoods,virtualShopFallback=fallbackStock,
                    provenTownOwnership=false,paidFreight=false}));
            }
        }

        private static bool Disjoint(IEnumerable<Inventory> packs,Inventory stock) =>
            packs.All(x=>!ReferenceEquals(x,stock)&&x.Items.All(item=>!stock.Items.Any(other=>ReferenceEquals(item,other))));
        private sealed record Qty(string Record,long Units);
        private static Qty[] InventoryRows(IEnumerable<Inventory> packs)=>packs.Distinct<Inventory>(ReferenceEqualityComparer.Instance)
            .SelectMany(x=>x.Items).Distinct<ItemInstance>(ReferenceEqualityComparer.Instance).Where(x=>x.Quantity>0&&!string.IsNullOrEmpty(x.Record))
            .GroupBy(x=>x.Record,StringComparer.Ordinal).Select(x=>new Qty(x.Key,x.Sum(y=>(long)y.Quantity)))
            .OrderByDescending(x=>x.Units).ThenBy(x=>x.Record,StringComparer.Ordinal).Take(8).ToArray();
        private static string? TownId(PopulationData p,int index)
            =>index>=0?p.Sites.FirstOrDefault(x=>x.Index==index)?.InstanceId:null;
        private static bool Finite(Vector2 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y);
        private static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    }
}
