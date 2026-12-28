using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Modding;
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
        public void Ready(World w,bool fromSave)
        {
            allowed=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1;
            if(allowed)log("NATCAR052 ARMED fresh world, read-only");
        }

        public void SlowWorld(World w)
        {
            if(!allowed||done||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
                w.SystemOf<PopulationSystem>()?.Data is not {} p)return;
            next=w.Tick+150;
            if(++samples>150)
            {
                done=true;
                log($"NATCAR052 END distinctCandidates={history.Count} loaded={loaded.Count} boundedSamples=150 runtimeObserverOnly=True");
                return;
            }

            var selected=w.Players.Seats[0].Selection.FirstOrDefault();
            if(!w.Characters.TryResolveNext(selected,out int player) || w.Characters.Cold(player) is not {IsPlayer:true})return;
            var at=w.Characters.Next[player].Position;
            if(!Finite(at))return;
            var center=new Vector2(at.X,at.Z);
            var active=w.Platoons.All.Where(x=>!x.ModSpawned&&!x.Pinned&&!x.Dead&&!x.Held&&x.Campaign is null&&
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
                    var invs=crew.Members.Where(w.Characters.IsAlive)
                        .Select(id=>w.Characters.TryResolveNext(id,out var slot)?w.Characters.Cold(slot)?.Inventory?.Backpack?.Contents:null)
                        .OfType<Inventory>();
                    packGoods=InventoryRows(invs);
                    if(crew.Shop is {Stock:{} stock}&&usesBags==false)fallbackStock=InventoryRows([stock]);
                }
                else if(group.Stored is {} archived)
                {
                    leaderStable=archived.Members.Where(x=>x.Leader&&!x.Cold.IsPlayer&&x.Cold.LastingId.Value!=0)
                        .Select(x=>x.Cold.LastingId.Value.ToString()).Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var exact] ? exact:null;
                    packGoods=InventoryRows(archived.Members.Where(x=>!x.Cold.IsPlayer)
                        .Select(x=>x.Cold.Inventory?.Backpack?.Contents).OfType<Inventory>());
                    usesBags=archived.Shop?.UsesBags;
                    if(archived.Shop is {Stock:{} stored}&&usesBags==false)fallbackStock=InventoryRows([stored]);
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

        private sealed record Qty(string Record,long Units);
        private static Qty[] InventoryRows(IEnumerable<Inventory> packs)=>packs.Distinct<Inventory>(ReferenceEqualityComparer.Instance)
            .SelectMany(x=>x.Items).Where(x=>x.Quantity>0&&!string.IsNullOrEmpty(x.Record))
            .GroupBy(x=>x.Record,StringComparer.Ordinal).Select(x=>new Qty(x.Key,x.Sum(y=>(long)y.Quantity)))
            .OrderByDescending(x=>x.Units).ThenBy(x=>x.Record,StringComparer.Ordinal).Take(8).ToArray();
        private static string? TownId(PopulationData p,int index)
            =>index>=0?p.Sites.FirstOrDefault(x=>x.Index==index)?.InstanceId:null;
        private static bool Finite(Vector2 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y);
        private static bool Finite(Vector3 x)=>float.IsFinite(x.X)&&float.IsFinite(x.Y)&&float.IsFinite(x.Z);
    }
}
