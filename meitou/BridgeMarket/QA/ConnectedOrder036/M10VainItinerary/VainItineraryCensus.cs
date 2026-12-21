using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.World;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Trading;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class VainItineraryCensusMod : IMod
{
    const string Name = "The Hive Exile";
    const string Template = "47188-Dialogue.mod";
    const string Village="43-Newwworld-INGAME", VillageRecord="40631-Newwworld.mod";
    const string QueenRule="1531881-rebirth.mod", QueenRecord="96351-Dialogue.mod";
    const string Owner = "18000-gamedata.base";
    static bool ExactTemplate(string x)=>x==Template;
    const string Leader = "47189-Dialogue.mod";
    const string Biome = "42192-rebirth.mod";
    const string Sector = "sector:Vain";
    public void Initialize(ModContext ctx)
    {
        var argv=Environment.GetCommandLineArgs();
        var i=Array.IndexOf(argv,"--new-game"); var seed=Array.IndexOf(argv,"--seed");
        if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_VAIN_CENSUS")!="observe-vanilla-vain-itinerary-v3" ||
           i<0 || i+1>=argv.Length || argv[i+1]!=Name ||
           argv.Count(x=>x=="--new-game")!=1 || seed<0 || seed+1>=argv.Length || argv[seed+1]!="7" || argv.Count(x=>x=="--seed")!=1 ||
           argv.Any(x=>x is "--load" or "--continue" or "--no-population" or "--duel" or "--battle" or "--sandbox" or "--terrain-sandbox"))
        { ctx.Log("VAIN_CENSUS inactive: exact fresh QA CLI/opt-in required"); return; }
        ctx.AddSystem("tz06-passive-vain-itinerary-census",_=>new Census(ctx.Log),SystemAnchor.End);
    }

    sealed class Census(Action<string> log) : ITickSystem,IWorldReady
    {
        const long Limit=16_000;
        const int MaxTraceRows=80_000;
        const int MaxJoined=8;
        readonly Dictionary<int, Witness> tracked = new();
        readonly HashSet<int> rawLogged=new();
        readonly Dictionary<int,string> pending=new();
        sealed class Witness(Squad squad, CharacterId actor, long born)
        {
            public readonly Squad Squad=squad;
            public Platoon? BoundPlatoon;
            public Shop? BoundShop;
            public Blackboard? ItineraryBoard;
            public CampaignTown? ItineraryTarget;
            public string? ItineraryInstance;
            public double TargetSince;
            public long TargetTick;
            public bool TargetNotYetInTown;
            public bool TargetObservedMoving;
            public bool Arrival;
            public long LastObservedNativePath=-1;
            public int ItineraryEvents;
            public string? LastItineraryReason;
            public ulong VerifiedStable;
            public readonly CharacterId Actor=actor;
            public readonly long Born=born;
            public long LastLog=-1000;
            public bool Invalid;
        }
        bool active, ended, anchored;
        long lastPoll=-30;
        public void Ready(World w,bool fromSave)
        {
            active=!fromSave && w.Start.Kind==WorldStartKind.NewGame && string.IsNullOrEmpty(w.Start.SaveFolder) &&
                   w.Settings.Server is null && w.Players.Seats.Count==1;
            log($"VAIN_READY fresh={active} kind={w.Start.Kind} limit={Limit} spawnTrace=external");
        }
        void End(string reason) { ended=true;log($"VAIN_END reason={reason} joinedIdentities={tracked.Count} supplyOrRoutePass=not-claimed"); }
        static void ObserveItinerary(World w,PopulationSystem pop,Squad squad,CharacterCold cc,int leaderSlot,Witness prior,Action<string> log)
        {
            if(prior.ItineraryEvents>=32)return;
            void Why(string why)
            {
               if(prior.LastItineraryReason==why)return;
               prior.LastItineraryReason=why;
               prior.ItineraryEvents++;
               log($"VAIN_ITINERARY_UNPROVED tick={w.Tick} squad={squad.Id} reason={why}");
            }
            var pos=w.Characters.Next[leaderSlot].Position;
            var zone=WorldLayout.ZoneOf(pos.X,pos.Z);
            if(w.ActiveZones?.Contains(zone)!=true){Why("leader-zone-not-active");return;}
            if(squad.Ai is not {Current:{}} board || cc.Ai is not {} mind || !ReferenceEquals(mind.Squad,squad))
            {Why("exact-squad-board-or-leader-mind-unavailable");return;}
            if(prior.ItineraryBoard is not null&&!ReferenceEquals(prior.ItineraryBoard,board))
            {Why("original-native-board-replaced");return;}
            if(cc.OrderQueue.Count!=0 || cc.Running?.Source==TaskSource.Order || mind.Player || mind.PlayerSide)
            {Why("explicit-order-or-player-side");return;}
            var order=board.Destination;
            var isTrader=mind.Goal?.Task.Type==TaskType.WanderingTrader;
            if(!isTrader && prior.ItineraryTarget is null){Why("no-wandering-trader-goal-yet");return;}
            if(order.IsNone||order.Site<0||order.Site>=pop.Data.Sites.Count||order.PlayerTown>0||order.Nest>0)
            {Why("no-exact-native-placed-town-target");return;}
            var place=pop.Data.Sites[order.Site];
            if(place.Index!=order.Site||string.IsNullOrEmpty(place.InstanceId)||
               pop.Data.Sites.Count(x=>x.InstanceId==place.InstanceId)!=1)
            {Why("target-place-id-unavailable-or-ambiguous");return;}
            bool moving=isTrader&&mind.Walking&&
                cc.Running is {Task:CharacterTask.GoTo,Source:TaskSource.Npc};
            if(prior.ItineraryTarget is null)
            {
               if(board.InTown==order||board.TraderLeft==order||board.TraderState!=0||!isTrader)
               {Why("target-was-not-observed-before-arrival");return;}
               prior.ItineraryBoard=board;prior.ItineraryTarget=order;prior.ItineraryInstance=place.InstanceId;
               prior.TargetSince=board.InTownSince;prior.TargetTick=w.Tick;prior.TargetNotYetInTown=true;
               prior.ItineraryEvents++;
               log(FormattableString.Invariant($"VAIN_TRADER_TARGET tick={w.Tick} squad={squad.Id} goal={mind.Goal?.Task.Id} package={board.Current.Id} destSite={order.Site} destInstance={place.InstanceId} destRecord={place.Town.Id} destXZ={place.Position.X:R},{place.Position.Z:R} state={board.TraderState} fromSite={board.InTown.Site} arrivalPending={board.VisitArrivalPending}"));
            }
            if(prior.ItineraryTarget!=order||prior.ItineraryInstance!=place.InstanceId)
            {Why("initial-target-changed-before-proof");return;}
            if(moving)
            {
               prior.TargetObservedMoving=true;
               if(!cc.PathFailed&&cc.PathApplied>0&&cc.PathApplied==cc.PathRequest&&cc.PathApplied!=prior.LastObservedNativePath&&cc.Path is {Length:>0} path&&prior.ItineraryEvents<31)
               {
                   prior.LastObservedNativePath=cc.PathApplied;prior.ItineraryEvents++;
                   var tail=path[^1];
                   log(FormattableString.Invariant($"VAIN_LOADED_AI_PATH tick={w.Tick} squad={squad.Id} destInstance={place.InstanceId} nativePathRequest={cc.PathRequest} applied={cc.PathApplied} nodeCount={path.Length} finalXZ={tail.X:R},{tail.Z:R} behaviour={mind.Behaviour} nativeTaskSource={cc.Running?.Source} nativeLocalNavigationOnly=True"));
               }
            }
            if(!prior.Arrival&&w.Tick>prior.TargetTick&&prior.TargetNotYetInTown&&prior.TargetObservedMoving&&
               board.InTown==order&&board.TraderLeft!=order&&!board.VisitArrivalPending&&board.TraderState>0&&
               board.InTownSince>prior.TargetSince&&(place.Zone==zone||place.Coverage.Contains(zone)))
            {
                prior.Arrival=true;prior.ItineraryEvents++;
                log(FormattableString.Invariant($"VAIN_TRADER_ARRIVAL tick={w.Tick} squad={squad.Id} targetTick={prior.TargetTick} destSite={order.Site} destInstance={place.InstanceId} destRecord={place.Town.Id} leaderXZ={pos.X:R},{pos.Z:R} state={board.TraderState} inTownSince={board.InTownSince:R} source=native-board-transition onlyTownItinerary=True"));
            }
        }
        public void SlowWorld(World w)
        {
            if(!active||ended)return;
            if(w.Tick>Limit){End("tick-limit");return;}
            if(w.Tick-lastPoll<10)return;
            lastPoll=w.Tick;
            if(w.Start.Kind!=WorldStartKind.NewGame||!string.IsNullOrEmpty(w.Start.SaveFolder)||
                w.Settings.Server is not null||w.Players.Seats.Count!=1){End("scope-changed");return;}
            var pop=w.SystemOf<PopulationSystem>();
            if(pop?.SpawnTrace is not {} trace){if(w.Tick%600<30)log($"VAIN_TRACE_UNAVAILABLE tick={w.Tick}");return;}
            if(trace.Count>MaxTraceRows){End("trace-too-large");return;}
            if(pop.Data.Biomes is not {} map){End("no-effective-biome-map");return;}
            var indices=Enumerable.Range(0,map.Groups.Count).Where(i=>map.Groups[i].Id==Biome).Take(2).ToArray();
            if(indices is not [int biomeIndex]){End("vain-biome-missing-or-ambiguous");return;}
            var g=map.Groups[biomeIndex];
            if(!(g.HomelessSpawnAmount>0)||!float.IsFinite(g.HomelessSpawnAmount)||
                !g.HomelessSpawns.Any(x=>x.Id==Template&&x.V0>0))
            {End("effective-vain-template-not-positive");return;}
            bool AtVain(float x,float z)
            {
               if(!float.IsFinite(x)||!float.IsFinite(z)||!map.IsPainted(x,z))return false;
               var (cx,cz)=WeatherAreas.CellOf(x,z);
               return map.GroupOf(cx,cz)==biomeIndex;
            }
            int owner=pop.Data.FactionIndex(Owner);
            if(owner<0||pop.Data.FactionId(owner)!=Owner){End("missing-exact-western-hive-owner");return;}
            if(pop.Data.Db.Find(Template) is not {} nativeRecord){End("native-template-missing");return;}
            var nativeTemplate=SquadTemplate.From(nativeRecord);
            if(!nativeTemplate.HasShop||nativeTemplate.Faction!=Owner ||
               !nativeTemplate.WorldState.Any(x=>x.Id==QueenRule&&x.V0==1))
            {End("native-template-owner-stock-or-state-mismatch");return;}
            if(!anchored)
            {
               var villages=pop.Data.Sites.Where(s=>s.InstanceId==Village&&s.Town.Id==VillageRecord).Take(2).ToArray();
               if(villages is not [var village]){End("exact-base-village-missing-or-ambiguous");return;}
               var vp=village.Position;
               var vc=WeatherAreas.CellOf(vp.X,vp.Z);
               if(vc!=(7,30)||!AtVain(vp.X,vp.Z)){End("base-village-cell-or-paint-changed");return;}
               var players=w.Squads.All.SelectMany(s=>s.Members).Distinct().Take(65536)
                   .Where(a=>w.Characters.TryResolveNext(a,out var j)&&w.Characters.Cold(j) is {IsPlayer:true}).Take(2).ToArray();
               if(players is not [var player]||!w.Characters.TryResolveNext(player,out var slot))return;
               var pos=w.Characters.Next[slot].Position;
               var zone=WorldLayout.ZoneOf(pos.X,pos.Z);
               if(zone!=village.Zone||WeatherAreas.CellOf(pos.X,pos.Z)!=(7,30)||!AtVain(pos.X,pos.Z)||w.ActiveZones?.Contains(zone)!=true)
               {if(w.Tick%600<30)log(FormattableString.Invariant($"VAIN_ANCHOR_PENDING tick={w.Tick} playerXZ={pos.X:R},{pos.Z:R} zone={zone} expectedZone={village.Zone}"));return;}
               anchored=true;
               log(FormattableString.Invariant($"VAIN_ANCHOR tick={w.Tick} village={Village} template={VillageRecord} villageXZ={vp.X:R},{vp.Z:R} playerXZ={pos.X:R},{pos.Z:R} zone={zone} cell=7,30 painted=True biome={Biome} weight={g.HomelessSpawns.Where(x=>x.Id==Template&&x.V0>0).Sum(x=>x.V0)} totalRawWeight={g.HomelessSpawns.Where(x=>x.V0>0).Sum(x=>x.V0)}"));
            }
            string queen="unknown";
            var state=pop.States;
            var stateRecord=pop.Data.Db.Find(QueenRule);
            if(state.GetType()==typeof(WorldStates)&&stateRecord?.Type==FcsRecordType.WorldEventState &&
               stateRecord.GetReferences("NPC is").Any(x=>x.TargetStringId==QueenRecord&&x.Values.Value0==1))
               queen=IWorldStates.Passes(state,pop.Data.Db,QueenRule,1)?"passes-native":"not-passing-native";
            var candidates=trace.Where(x=>ExactTemplate(x.TemplateId)&&x.Source==Sector&&AtVain(x.X,x.Z)&&
                x.Faction==owner&&x.LeaderRecord==Leader&&x.Tick<=w.Tick&&x.Members>0).Take(MaxJoined+1).ToArray();
            if(candidates.Length>MaxJoined){End("too-many-exact-births");return;}
            if(w.Tick%600<30)
            {
                log($"VAIN_BIRTH_CENSUS tick={w.Tick} totalTrace={trace.Count} templateOnly={trace.Count(x=>x.TemplateId==Template)} sectorOnly={trace.Count(x=>x.Source==Sector)} templateInPaintedVain={trace.Count(x=>x.TemplateId==Template&&AtVain(x.X,x.Z))} queenRule={queen} queenActualCondition=not-attested exactSectorPaintedOwnerLeader={candidates.Length}");
                var players=w.Squads.All.SelectMany(s=>s.Members).Distinct().Take(65536)
                    .Where(a=>w.Characters.TryResolveNext(a,out var j)&&w.Characters.Cold(j) is {IsPlayer:true}).Take(9).ToArray();
                foreach(var a in players)
                {
                  if(!w.Characters.TryResolveNext(a,out var j))continue;
                  var pt=w.Characters.Next[j].Position;
                  var (cx,cz)=WeatherAreas.CellOf(pt.X,pt.Z);
                  var index=map.GroupOf(cx,cz);
                  var group=index>=0&&index<map.Groups.Count?map.Groups[index].Id:"unknown";
                  log(FormattableString.Invariant($"VAIN_PLAYER_SCOPE tick={w.Tick} actor=c:{a.Slot}.{a.Generation} pos={pt.X:R},{pt.Z:R} cell={cx},{cz} painted={map.IsPainted(pt.X,pt.Z)} biome={group} paintedVain={AtVain(pt.X,pt.Z)} active={w.ActiveZones?.Contains(WorldLayout.ZoneOf(pt.X,pt.Z))==true}"));
                }
            }
            foreach(var born in candidates)
            {
                if(rawLogged.Add(born.SquadId))
                   log(FormattableString.Invariant($"VAIN_NATIVE_BIRTH_ROW observedTick={w.Tick} birthTick={born.Tick} source={born.Source} squad={born.SquadId} template={born.TemplateId} name={born.Name} factionIndex={born.Faction} factionRecord={pop.Data.FactionId(born.Faction)} members={born.Members} x={born.X:R} z={born.Z:R} playerDistance={born.PlayerDistance:R} leaderRecord={born.LeaderRecord}"));
                void Refusal(string reason)
                {
                   if(!pending.TryGetValue(born.SquadId,out var last)||last!=reason)
                   {pending[born.SquadId]=reason;log($"VAIN_JOIN_REFUSED tick={w.Tick} birthTick={born.Tick} squad={born.SquadId} reason={reason}");}
                }
                if(trace.Count(x=>x.SquadId==born.SquadId)!=1){Refusal("ambiguous-native-birth-squad-id");continue;}
                if(w.Squads.Find(born.SquadId) is not {} squad || squad.Id!=born.SquadId){Refusal("live-squad-unavailable");continue;}
                if(squad.TemplateId!=born.TemplateId || squad.Faction!=born.Faction){Refusal("live-squad-template-or-faction");continue;}
                if(squad.HomeBuilding is not null || squad.Pinned){Refusal("bound-home-or-pin");continue;}
                if(!w.Characters.TryResolveNext(squad.Leader,out int leaderSlot) || !w.Characters.IsAlive(squad.Leader))
                {Refusal("live-leader-unresolved-or-dead");continue;}
                if(w.Characters.Cold(leaderSlot) is not {IsPlayer:false} cc || cc.RecordId!=Leader)
                {Refusal("live-leader-record-or-player");continue;}
                if(cc.Faction!=squad.Faction || cc.SquadId!=squad.Id || !squad.Members.Contains(squad.Leader))
                {Refusal("live-leader-backreference");continue;}
                bool stableKnown=cc.LastingId.Value!=0&&w.LastingIds.Find(cc.LastingId)==squad.Leader;
                if(cc.LastingId.Value!=0&&!stableKnown){Refusal("nonzero-lasting-id-not-resolving-exact-leader");continue;}
                Platoon? exactPlatoon=null;
                if(squad.PlatoonId>=0)
                {
                   if(w.Platoons.Find(squad.PlatoonId) is {State:PlatoonState.Loaded,ModSpawned:false,Pinned:false,HoldOwner:null,ModGoal:null} p &&
                      p.SquadId==squad.Id&&p.Faction==squad.Faction&&p.TemplateId==Template)
                      exactPlatoon=p;
                   else {Refusal("positive-platoon-id-but-link-not-exact");continue;}
                }
                if(!tracked.TryGetValue(squad.Id,out var prior))
                {
                    if(w.Tick-born.Tick>120){Refusal("birth-window-expired");continue;}
                    if(born.Members!=squad.Members.Count){Refusal("birth-member-count-changed");continue;}
                    prior=new(squad,squad.Leader,born.Tick);
                    tracked.Add(squad.Id,prior);
                    log(FormattableString.Invariant($"VAIN_BIRTH_JOIN tick={w.Tick} birthTick={born.Tick} source={born.Source} template={born.TemplateId} factionIndex={squad.Faction} factionRecord={pop.Data.FactionId(squad.Faction)} squad={squad.Id} nativePlatoonId={squad.PlatoonId} leader=c:{squad.Leader.Slot}.{squad.Leader.Generation} identity=runtime-bound-to-native-squad stable={(stableKnown?cc.LastingId.Value.ToString():"unknown")} birthXZ={born.X:R},{born.Z:R}"));
                }
                if(!ReferenceEquals(prior.Squad,squad)||prior.Actor!=squad.Leader||prior.Born!=born.Tick ||
                   (prior.VerifiedStable!=0 && (!stableKnown||prior.VerifiedStable!=cc.LastingId.Value)) ||
                   (prior.BoundPlatoon is not null && !ReferenceEquals(prior.BoundPlatoon,exactPlatoon)))
                {prior.Invalid=true;Refusal("joined-native-lineage-changed");continue;}
                if(prior.Invalid)continue;
                if(stableKnown && prior.VerifiedStable==0){prior.VerifiedStable=cc.LastingId.Value;log($"VAIN_STABLE_WITNESS tick={w.Tick} squad={squad.Id} stable={prior.VerifiedStable}");}
                if(exactPlatoon is not null && prior.BoundPlatoon is null){prior.BoundPlatoon=exactPlatoon;log($"VAIN_PLATOON_WITNESS tick={w.Tick} squad={squad.Id} platoon={exactPlatoon.Id}");}
                ObserveItinerary(w,pop,squad,cc,leaderSlot,prior,log);
                if(prior.Invalid||w.Tick-prior.LastLog<120)continue;
                prior.LastLog=w.Tick;
                var pos=w.Characters.Next[leaderSlot].Position;
                var zone=WorldLayout.ZoneOf(pos.X,pos.Z);
                int? cells=null;
                long? qty=null;
                string stock="unbound";
                if(prior.BoundShop is not null && !ReferenceEquals(prior.BoundShop,squad.Shop)){prior.Invalid=true;log($"VAIN_SHOP_BINDING_LOST tick={w.Tick} squad={squad.Id}");continue;}
                if(w.ActiveZones?.Contains(zone)==true && squad.Shop is {Building:null} shop &&
                   w.Squads.All.Count(x=>ReferenceEquals(x.Shop,shop))==1)
                {
                    prior.BoundShop=shop;
                    var items=shop.Stock.Items.Take(257).ToArray();
                    if(items.Length<=256 && items.All(x=>x.Quantity>0&&!string.IsNullOrEmpty(x.Record)))
                    {cells=items.Length;qty=items.Sum(x=>(long)x.Quantity);stock="physical-native-squad-shop-root";}
                    else stock="unknown-invalid-or-too-many-root-cells";
                }
                var route=exactPlatoon?.Route;
                var preview=route is null?"none":string.Join(";",route.Take(8).Select(p=>FormattableString.Invariant($"{p.X:R},{p.Y:R}")));
                log(FormattableString.Invariant($"VAIN_PHYSICAL tick={w.Tick} squad={squad.Id} nativePlatoonId={squad.PlatoonId} stable={(prior.VerifiedStable==0?"unknown":prior.VerifiedStable.ToString())} leaderXZ={pos.X:R},{pos.Z:R} active={w.ActiveZones?.Contains(zone)==true} stock={stock} cells={cells?.ToString()??"unknown"} qty={qty?.ToString()??"unknown"} routeStatus={(exactPlatoon is null?"unbound":"exact-platoon")} routePoints={route?.Count.ToString()??"unknown"} routeStep={exactPlatoon?.RouteStep.ToString()??"unknown"} routePreview={preview}"));
            }
        }
    }
}
