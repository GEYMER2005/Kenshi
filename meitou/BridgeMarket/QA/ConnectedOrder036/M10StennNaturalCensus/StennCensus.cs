using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class StennCensusMod : IMod
{
    const string Name = "The Freedom Seekers";
    const string Mats = "62819-rebirth.mod", Crops = "62820-rebirth.mod";
    const string Owner = "18000-gamedata.base";
    static bool ExactTemplate(string x)=>x==Mats||x==Crops;
    const string Leader = "47189-Dialogue.mod";
    const string Biome = "51287-rebirth.mod";
    const string Sector = "sector:Stenn Desert";
    public void Initialize(ModContext ctx)
    {
        var argv=Environment.GetCommandLineArgs();
        var i=Array.IndexOf(argv,"--new-game"); var seed=Array.IndexOf(argv,"--seed");
        if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_STENN_CENSUS")!="observe-vanilla-stenn-v1" ||
           i<0 || i+1>=argv.Length || argv[i+1]!=Name ||
           argv.Count(x=>x=="--new-game")!=1 || seed<0 || seed+1>=argv.Length || argv[seed+1]!="1" || argv.Count(x=>x=="--seed")!=1 ||
           argv.Any(x=>x is "--load" or "--continue" or "--no-population" or "--duel" or "--battle" or "--sandbox" or "--terrain-sandbox"))
        { ctx.Log("STENN_CENSUS inactive: exact fresh QA CLI/opt-in required"); return; }
        ctx.AddSystem("tz06-passive-stenn-census",_=>new Census(ctx.Log),SystemAnchor.End);
    }

    sealed class Census(Action<string> log) : ITickSystem,IWorldReady
    {
        const long Limit=12_000;
        const int MaxTraceRows=80_000;
        const int MaxJoined=8;
        readonly Dictionary<int, Witness> tracked = new();
        sealed class Witness(Squad squad, ulong stable, CharacterId actor, long born)
        {
            public readonly Squad Squad=squad;
            public readonly ulong Stable=stable;
            public readonly CharacterId Actor=actor;
            public readonly long Born=born;
            public long LastLog=-1000;
            public bool Invalid;
        }
        bool active, ended;
        long lastPoll=-30;
        public void Ready(World w,bool fromSave)
        {
            active=!fromSave && w.Start.Kind==WorldStartKind.NewGame && string.IsNullOrEmpty(w.Start.SaveFolder) &&
                   w.Settings.Server is null && w.Players.Seats.Count==1;
            log($"STENN_READY fresh={active} kind={w.Start.Kind} limit={Limit} spawnTrace=external");
        }
        void End(string reason) { ended=true;log($"STENN_END reason={reason} joinedIdentities={tracked.Count} supplyOrRoutePass=not-claimed"); }
        public void SlowWorld(World w)
        {
            if(!active||ended)return;
            if(w.Tick>Limit){End("tick-limit");return;}
            if(w.Tick-lastPoll<30)return;
            lastPoll=w.Tick;
            if(w.Start.Kind!=WorldStartKind.NewGame||!string.IsNullOrEmpty(w.Start.SaveFolder)||
                w.Settings.Server is not null||w.Players.Seats.Count!=1){End("scope-changed");return;}
            var pop=w.SystemOf<PopulationSystem>();
            if(pop?.SpawnTrace is not {} trace){if(w.Tick%600<30)log($"STENN_TRACE_UNAVAILABLE tick={w.Tick}");return;}
            if(trace.Count>MaxTraceRows){End("trace-too-large");return;}
            if(pop.Data.Biomes is not {} map){End("no-effective-biome-map");return;}
            var indices=Enumerable.Range(0,map.Groups.Count).Where(i=>map.Groups[i].Id==Biome).Take(2).ToArray();
            if(indices is not [int biomeIndex]){End("stenn-biome-missing-or-ambiguous");return;}
            var g=map.Groups[biomeIndex];
            if(!(g.HomelessSpawnAmount>0)||!float.IsFinite(g.HomelessSpawnAmount)||
                !g.HomelessSpawns.Any(x=>x.Id==Mats&&x.V0>0)||!g.HomelessSpawns.Any(x=>x.Id==Crops&&x.V0>0))
            {End("effective-stenn-template-not-positive");return;}
            bool AtStenn(float x,float z)
            {
               if(!float.IsFinite(x)||!float.IsFinite(z)||!map.IsPainted(x,z))return false;
               var (cx,cz)=WeatherAreas.CellOf(x,z);
               return map.GroupOf(cx,cz)==biomeIndex;
            }
            int owner=pop.Data.FactionIndex(Owner);
            if(owner<0||pop.Data.FactionId(owner)!=Owner){End("missing-exact-western-hive-owner");return;}
            var candidates=trace.Where(x=>ExactTemplate(x.TemplateId)&&x.Source==Sector&&AtStenn(x.X,x.Z)&&
                x.Faction==owner&&x.LeaderRecord==Leader&&x.Tick<=w.Tick&&x.Members>0).Take(MaxJoined+1).ToArray();
            if(candidates.Length>MaxJoined){End("too-many-exact-births");return;}
            if(w.Tick%600<30)
            {
                log($"STENN_BIRTH_CENSUS tick={w.Tick} totalTrace={trace.Count} matsTemplateOnly={trace.Count(x=>x.TemplateId==Mats)} cropsTemplateOnly={trace.Count(x=>x.TemplateId==Crops)} sectorOnly={trace.Count(x=>x.Source==Sector)} matsPaintedStenn={trace.Count(x=>x.TemplateId==Mats&&AtStenn(x.X,x.Z))} cropsPaintedStenn={trace.Count(x=>x.TemplateId==Crops&&AtStenn(x.X,x.Z))} exactSectorPaintedOwnerLeader={candidates.Length}");
                var players=w.Squads.All.SelectMany(s=>s.Members).Distinct().Take(65536)
                    .Where(a=>w.Characters.TryResolveNext(a,out var j)&&w.Characters.Cold(j) is {IsPlayer:true}).Take(9).ToArray();
                foreach(var a in players)
                {
                  if(!w.Characters.TryResolveNext(a,out var j))continue;
                  var pt=w.Characters.Next[j].Position;
                  var (cx,cz)=WeatherAreas.CellOf(pt.X,pt.Z);
                  var index=map.GroupOf(cx,cz);
                  var group=index>=0&&index<map.Groups.Count?map.Groups[index].Id:"unknown";
                  log(FormattableString.Invariant($"STENN_PLAYER_SCOPE tick={w.Tick} actor=c:{a.Slot}.{a.Generation} pos={pt.X:R},{pt.Z:R} cell={cx},{cz} painted={map.IsPainted(pt.X,pt.Z)} biome={group} paintedStenn={AtStenn(pt.X,pt.Z)} active={w.ActiveZones?.Contains(WorldLayout.ZoneOf(pt.X,pt.Z))==true}"));
                }
            }
            foreach(var born in candidates)
            {
                if(trace.Count(x=>x.SquadId==born.SquadId)!=1)continue;
                if(w.Squads.Find(born.SquadId) is not {} squad || squad.Id!=born.SquadId ||
                   squad.TemplateId!=born.TemplateId || squad.Faction!=born.Faction || squad.HomeBuilding is not null || squad.Pinned ||
                   !w.Characters.TryResolveNext(squad.Leader,out int leaderSlot) || !w.Characters.IsAlive(squad.Leader) ||
                   w.Characters.Cold(leaderSlot) is not {IsPlayer:false} cc || cc.RecordId!=Leader ||
                   cc.Faction!=squad.Faction || cc.SquadId!=squad.Id || !squad.Members.Contains(squad.Leader) ||
                   cc.LastingId.Value==0 || w.LastingIds.Find(cc.LastingId)!=squad.Leader ||
                   w.Platoons.Find(squad.PlatoonId) is not {State:PlatoonState.Loaded,ModSpawned:false,Pinned:false,HoldOwner:null,ModGoal:null} platoon ||
                   platoon.SquadId!=squad.Id || platoon.Faction!=squad.Faction || platoon.TemplateId!=born.TemplateId)
                   continue;
                if(!tracked.TryGetValue(squad.Id,out var prior))
                {
                    if(w.Tick-born.Tick>120 || born.Members!=squad.Members.Count)continue;
                    prior=new(squad,cc.LastingId.Value,squad.Leader,born.Tick);
                    tracked.Add(squad.Id,prior);
                    log(FormattableString.Invariant($"STENN_BIRTH_JOIN tick={w.Tick} birthTick={born.Tick} source={born.Source} template={born.TemplateId} factionIndex={squad.Faction} factionRecord={pop.Data.FactionId(squad.Faction)} squad={squad.Id} platoon={platoon.Id} leader=c:{squad.Leader.Slot}.{squad.Leader.Generation} stable={prior.Stable} birthXZ={born.X:R},{born.Z:R}"));
                }
                if(!ReferenceEquals(prior.Squad,squad)||prior.Stable!=cc.LastingId.Value||
                   prior.Actor!=squad.Leader||prior.Born!=born.Tick){prior.Invalid=true;continue;}
                if(prior.Invalid||w.Tick-prior.LastLog<120)continue;
                prior.LastLog=w.Tick;
                var pos=w.Characters.Next[leaderSlot].Position;
                var zone=WorldLayout.ZoneOf(pos.X,pos.Z);
                int? cells=null;
                long? qty=null;
                string stock="unbound";
                if(w.ActiveZones?.Contains(zone)==true && squad.Shop is {Building:null} shop)
                {
                    var items=shop.Stock.Items.Take(257).ToArray();
                    if(items.Length<=256 && items.All(x=>x.Quantity>0&&!string.IsNullOrEmpty(x.Record)))
                    {cells=items.Length;qty=items.Sum(x=>(long)x.Quantity);stock="physical-native-squad-shop-root";}
                    else stock="unknown-invalid-or-too-many-root-cells";
                }
                var route=platoon.Route;
                var preview=route is null?"none":string.Join(";",route.Take(8).Select(p=>FormattableString.Invariant($"{p.X:R},{p.Y:R}")));
                log(FormattableString.Invariant($"STENN_PHYSICAL tick={w.Tick} squad={squad.Id} platoon={platoon.Id} stable={prior.Stable} leaderXZ={pos.X:R},{pos.Z:R} active={w.ActiveZones?.Contains(zone)==true} stock={stock} cells={cells?.ToString()??"unknown"} qty={qty?.ToString()??"unknown"} routePoints={route?.Count??0} routeStep={platoon.RouteStep} routePreview={preview}"));
            }
        }
    }
}
