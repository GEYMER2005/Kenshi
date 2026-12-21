using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class HengCensusMod : IMod
{
    const string Name = "The Wandering Trader";
    const string Template = "47188-Dialogue.mod";
    const string Leader = "47189-Dialogue.mod";
    const string Biome = "55648-rebirth.mod";
    const string Sector = "sector:Heng";
    public void Initialize(ModContext ctx)
    {
        var argv=Environment.GetCommandLineArgs();
        var i=Array.IndexOf(argv,"--new-game");
        if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_HENG_CENSUS")!="observe-vanilla-heng-v1" ||
           i<0 || i+1>=argv.Length || argv[i+1]!=Name ||
           argv.Count(x=>x=="--new-game")!=1 ||
           argv.Any(x=>x is "--load" or "--continue" or "--no-population" or "--duel" or "--battle" or "--sandbox" or "--terrain-sandbox"))
        { ctx.Log("HENG_CENSUS inactive: exact fresh QA CLI/opt-in required"); return; }
        ctx.AddSystem("tz06-passive-heng-census",_=>new Census(ctx.Log),SystemAnchor.End);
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
            log($"HENG_READY fresh={active} kind={w.Start.Kind} limit={Limit} spawnTrace=external");
        }
        void End(string reason) { ended=true;log($"HENG_END reason={reason} joinedIdentities={tracked.Count} supplyOrRoutePass=not-claimed"); }
        public void SlowWorld(World w)
        {
            if(!active||ended)return;
            if(w.Tick>Limit){End("tick-limit");return;}
            if(w.Tick-lastPoll<30)return;
            lastPoll=w.Tick;
            if(w.Start.Kind!=WorldStartKind.NewGame||!string.IsNullOrEmpty(w.Start.SaveFolder)||
                w.Settings.Server is not null||w.Players.Seats.Count!=1){End("scope-changed");return;}
            var pop=w.SystemOf<PopulationSystem>();
            if(pop?.SpawnTrace is not {} trace){if(w.Tick%600<30)log($"HENG_TRACE_UNAVAILABLE tick={w.Tick}");return;}
            if(trace.Count>MaxTraceRows){End("trace-too-large");return;}
            var groups=pop.Data.Biomes?.Groups.Where(g=>g.Id==Biome).Take(2).ToArray();
            if(groups is not [{HomelessSpawnAmount:>0} g]||!float.IsFinite(g.HomelessSpawnAmount)||
               !g.HomelessSpawns.Any(x=>x.Id==Template&&x.V0>0))
            { End("effective-heng-template-not-positive");return; }
            var candidates=trace.Where(x=>x.Source==Sector && x.TemplateId==Template && x.LeaderRecord==Leader &&
                x.Tick<=w.Tick && x.Members>0 && float.IsFinite(x.X) && float.IsFinite(x.Z)).Take(MaxJoined+1).ToArray();
            if(candidates.Length>MaxJoined){End("too-many-exact-births");return;}
            if(w.Tick%600<30)log($"HENG_BIRTH_CENSUS tick={w.Tick} totalTrace={trace.Count} exactSectorTemplateLeader={candidates.Length}");
            foreach(var born in candidates)
            {
                if(trace.Count(x=>x.SquadId==born.SquadId)!=1)continue;
                if(w.Squads.Find(born.SquadId) is not {} squad || squad.Id!=born.SquadId ||
                   squad.TemplateId!=Template || squad.Faction!=born.Faction || squad.HomeBuilding is not null || squad.Pinned ||
                   !w.Characters.TryResolveNext(squad.Leader,out int leaderSlot) || !w.Characters.IsAlive(squad.Leader) ||
                   w.Characters.Cold(leaderSlot) is not {IsPlayer:false} cc || cc.RecordId!=Leader ||
                   cc.Faction!=squad.Faction || cc.SquadId!=squad.Id || !squad.Members.Contains(squad.Leader) ||
                   cc.LastingId.Value==0 || w.LastingIds.Find(cc.LastingId)!=squad.Leader ||
                   w.Platoons.Find(squad.PlatoonId) is not {State:PlatoonState.Loaded,ModSpawned:false,Pinned:false,HoldOwner:null,ModGoal:null} platoon ||
                   platoon.SquadId!=squad.Id || platoon.Faction!=squad.Faction || platoon.TemplateId!=Template)
                   continue;
                if(!tracked.TryGetValue(squad.Id,out var prior))
                {
                    if(w.Tick-born.Tick>120 || born.Members!=squad.Members.Count)continue;
                    prior=new(squad,cc.LastingId.Value,squad.Leader,born.Tick);
                    tracked.Add(squad.Id,prior);
                    log(FormattableString.Invariant($"HENG_BIRTH_JOIN tick={w.Tick} birthTick={born.Tick} source={born.Source} template={born.TemplateId} factionIndex={squad.Faction} factionRecord={pop.Data.FactionId(squad.Faction)} squad={squad.Id} platoon={platoon.Id} leader=c:{squad.Leader.Slot}.{squad.Leader.Generation} stable={prior.Stable} birthXZ={born.X:R},{born.Z:R}"));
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
                log(FormattableString.Invariant($"HENG_PHYSICAL tick={w.Tick} squad={squad.Id} platoon={platoon.Id} stable={prior.Stable} leaderXZ={pos.X:R},{pos.Z:R} active={w.ActiveZones?.Contains(zone)==true} stock={stock} cells={cells?.ToString()??"unknown"} qty={qty?.ToString()??"unknown"} routePoints={route?.Count??0} routeStep={platoon.RouteStep} routePreview={preview}"));
            }
        }
    }
}
