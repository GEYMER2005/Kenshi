using System;
using System.Linq;
using System.Numerics;
using System.Threading;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LebProducerDiscovery052;

// QA goal only: native chooser may start an already-idle resident's own standing
// act-out. No stock, movement, work slot, order, duty, door or chooser-score writes.
public sealed class PorterDualCityWait(Action<string> log):ITickSystem,IChooserOwner,IModGoal,IWorldReady
{
    public const TaskType Goal=(TaskType)37211;
    const string Mod="leb-native-city-porter-dual-city-wait-052-qa";
    const string Town="18205500-LEBCityPorterDual052QA-INGAME",TownRecord="18205501-LEBCityPorterDual052QA.mod",
        Owner="18205502-LEBCityPorterDual052QA.mod",Worker="18205505-LEBCityPorterDual052QA.mod",
        SquadRecord="18205506-LEBCityPorterDual052QA.mod",Package="18205507-LEBCityPorterDual052QA.mod",
        Home="44.11:18205508-LEBCityPorterDual052QA-INGAME",Donor="44.11:18205503-LEBCityPorterDual052QA-INGAME",
        Target="44.11:18205504-LEBCityPorterDual052QA-INGAME";
    const string Miner="18205510-LEBCityPorterDual052QA.mod",
        MinerSquad="18205511-LEBCityPorterDual052QA.mod",MinerPackage="18205512-LEBCityPorterDual052QA.mod",
        MinerHome="44.11:18205513-LEBCityPorterDual052QA-INGAME";
    static readonly CityPorterLedger.Permit Permit=new(Town,Owner,"Leader",Package,"37211",true);
    static readonly Discovery.Scope Scope=new(Town,Owner,"townwork:"+Donor,"townwork:"+Target);
    sealed record Ticket(CityPorterLedger.Offer Offer,CharacterId Actor,int Squad,int Town,int Owner);
    sealed record Cut(CharacterId Id,int Slot,Squad Team,CharacterCold Cold,int Town,int Owner,Machine Mine,Machine Mill);
    sealed record Scene(PopulationData Pop,TownSite Town,int Owner,TownBuilding Donor,TownBuilding Target,TownBuilding Home,TownBuilding OtherHome,Machine Mine,Machine Mill);
    readonly record struct ItemCut(ItemInstance Identity,string Record,int Count,float Quality,float Charges);
    readonly CityPorterLedger ledger=new();
    readonly ProspectiveRoutes approach=new(log);
    bool routeComplete; int lastStock;
    Ticket? published,pending,held;
    World? world;
    bool enabled,finished,virgin,stockNoted,issued,endSeen,holdNoted,minerWitnessed;
    long sent,endTick,nextCheck,nextPreviewLog;
    CharacterId miningWitness;
    int startCalls;
    Discovery.Pair? before;
    ItemCut[]? goods;
    Vector3 origin;
    string reason="native-scope-not-observed";
    public void Register(ChooserRegistry chooser)=>chooser.Goal(Goal,this);
    bool Claimed(World w)=>SimulationExtensions.FactoryOf(this)?.Owner==Mod&&
        w.SystemOf<AiSystem>()?.Extensions is {} ext&&ext.GoalTypes.TryGetValue(Goal,out var row)&&row.Owner==Mod;
    public void Ready(World w,bool fromSave)
    {
        if(world is not null)return;
        world=w;
        enabled=!fromSave&&string.IsNullOrEmpty(w.Start.SaveFolder)&&w.Settings.Server is null&&w.Players.Seats.Count==1&&Claimed(w);
        log(enabled?"PORTERCITYWAIT052_ARMED nativeChoiceOnly=True custody=False":"PORTERCITYWAIT052_REFUSED exact native owner/fresh scope");

    }
    static bool Surface(World w,Vector3 at)
    {
        if(!float.IsFinite(at.X)||!float.IsFinite(at.Y)||!float.IsFinite(at.Z))return false;
        var zone=WorldLayout.ZoneOf(at.X,at.Z);
        return zone.ToString()=="44.11"&&w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&
            w.RequestedZones?.Contains(zone)==true&&!w.Walkability.AwaitsMesh(at.X,at.Z)&&
            string.IsNullOrEmpty(w.Walkability.InteriorNear(at,1))&&w.Walkability.IsOnSurface(at.X,at.Z,at.Y)&&
            w.Walkability.TryStand(at.X,at.Z,at.Y,out var floor)&&MathF.Abs(floor-at.Y)<=1;
    }
    bool SceneScope(World w,out Scene scene)
    {
        scene=null!;
        if(!enabled||finished||!ReferenceEquals(world,w)||w.Settings.Server is not null||!string.IsNullOrEmpty(w.Start.SaveFolder)||
            w.Players.Seats.Count!=1||!Claimed(w)||w.Players.Seats[0].Selection.Take(2).ToArray() is not [var viewer]||
            !w.Characters.TryResolveNext(viewer,out int vi)||w.Characters.Cold(vi) is not {IsPlayer:true,RecordId:"1533661-rebirth.mod",Medical:{Dead:false},InCombat:false}||
            !Surface(w,w.Characters.Next[vi].Position)||w.SystemOf<PopulationSystem>()?.Data is not {} p||
            p.Sites.Where(t=>t.InstanceId==Town&&t.Town.Id==TownRecord).Take(2).ToArray() is not [var town]||
            p.FactionOfSite(town.Index) is not (>=0 and var owner)||p.FactionId(owner)!=Owner||owner==w.Player.Faction||
            town.Buildings.Where(x=>x.Key==Donor&&x.BuildingId=="2073-gamedata.base").Take(2).ToArray() is not [var a]||
            town.Buildings.Where(x=>x.Key==Target&&x.BuildingId=="1863-gamedata.base").Take(2).ToArray() is not [var b]||
            town.Buildings.Where(x=>x.Key==Home&&x.CanHouse).Take(2).ToArray() is not [var home]||
            town.Buildings.Where(x=>x.Key==MinerHome&&x.CanHouse).Take(2).ToArray() is not [var otherHome]||
            ReferenceEquals(home,otherHome)||new[]{a,b,home,otherHome}.Any(q=>q.IsShop||w.Fixtures.IsDestroyed(q)||p.LevelOwnerOf(q,owner)!=owner)||
            ProductionSystem.TownWorkOf(w,a) is not {Site:"townwork:"+Donor,Output:{}} mine||
            ProductionSystem.TownWorkOf(w,b) is not {Site:"townwork:"+Target,Output:{}} mill||
            ReferenceEquals(mine,mill)||!Loaded(w,mine.Position)||!Loaded(w,mill.Position))return false;
        scene=new(p,town,owner,a,b,home,otherHome,mine,mill);return true;
    }
    // The miner has a different native package/actor/home; never gets an offer.
    static bool MiningResident(World w,Scene s,out CharacterId id,out bool working)
    {
        id=CharacterId.None;working=false;
        if(w.Squads.All.Where(x=>x.Town==s.Town.Index&&x.Faction==s.Owner&&x.TemplateId==MinerSquad&&x.Shop is null&&
                x.AssignedWork is null&&x.Ai?.Contract is null&&ReferenceEquals(x.HomeBuilding,s.OtherHome)&&x.Ai?.Current?.Id==MinerPackage).Take(2).ToArray() is not [var team]||
            team.Members.Take(2).ToArray() is not [var who]||team.Leader!=who||w.Squads.All.Sum(q=>q.Members.Count(m=>m==who))!=1||
            !w.Characters.IsAlive(who)||!w.Characters.TryResolveNext(who,out int i)||w.Characters.Cold(i) is not {IsPlayer:false,RecordId:Miner,
                Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false}} c||
            c.NpcClass.ToString()!="Civilian"||c.Faction!=s.Owner||c.SquadId!=team.Id||c.OrderQueue.Count!=0||c.Jobs.Count!=0||
            c.Guarding||!c.Carrying.IsNone||!c.CarriedBy.IsNone||AiSystem.RoleOf(w,team,who,c)!=AiRole.Leader)
            return false;
        id=who;working=c.Operating&&c.Ai?.Step==TaskType.OperateMachinery&&ReferenceEquals(c.Ai.WorkOperate,s.Donor)&&s.Mine.Operators==1;
        return true;
    }
    bool ExactScope(World w,out Cut cut)
    {
        cut=null!;
        if(!SceneScope(w,out var s)||!MiningResident(w,s,out var miner,out _)||!minerWitnessed||miner!=miningWitness||
            w.Squads.All.Where(t=>t.Town==s.Town.Index&&t.Faction==s.Owner&&t.TemplateId==SquadRecord&&t.Shop is null&&
                t.AssignedWork is null&&t.Ai?.Contract is null&&ReferenceEquals(t.HomeBuilding,s.Home)&&t.Ai?.Current?.Id==Package).Take(2).ToArray() is not [var team]||
            team.Members.Take(2).ToArray() is not [var who]||team.Leader!=who||who==miner||
            w.Squads.All.Sum(t=>t.Members.Count(m=>m==who))!=1||!w.Characters.IsAlive(who)||
            !w.Characters.TryResolveNext(who,out int i)||w.Characters.Cold(i) is not {IsPlayer:false,RecordId:Worker,
                Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,Inventory:{},Medical:{Dead:false,Incapacitated:false}} c||
            c.NpcClass.ToString()!="Civilian"||c.Faction!=s.Owner||c.SquadId!=team.Id||c.OrderQueue.Count!=0||c.Jobs.Count!=0||
            c.Guarding||!c.Carrying.IsNone||!c.CarriedBy.IsNone||!Surface(w,w.Characters.Next[i].Position)||
            team.Ai?.Town!=s.Town.Index||AiSystem.RoleOf(w,team,who,c)!=AiRole.Leader)
            return false;
        cut=new(who,i,team,c,s.Town.Index,s.Owner,s.Mine,s.Mill);return true;
    }
    static bool Loaded(World w,Vector3 v)
    {
        var z=WorldLayout.ZoneOf(v.X,v.Z);
        return z.ToString()=="44.11"&&w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&
            w.RequestedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(v.X,v.Z);
    }
    static bool Idle(World w,Cut c)=>!c.Cold.Operating&&w.Characters.Next[c.Slot].Task==(byte)CharacterTask.Idle&&
        c.Cold.Running?.Source is not TaskSource.Order&&Repertoire.CanLeaveBed(w,c.Cold);
    static CityPorterLedger.Actor Actor(World w,Cut c)=>new(c.Id.ToString(),Town,Owner,"Leader",Package,w.Tick,
        true,true,true,true,true,Idle(w,c),false,false,false);
    static ItemCut[] Goods(Cut c)=>c.Cold.Inventory!.Searched(carriedBags:true)
        .Select(i=>new ItemCut(i,i.Record,i.Quantity,i.Quality,i.Charges)).ToArray();
    bool SameGoods(Cut c)=>goods is not null&&Goods(c).SequenceEqual(goods);
    static Discovery.Pair? Demand(World w)=>NativeRead.Observe(w,Scope,Donor,Target);
    bool ExactTicket(Ticket t,Cut c)=>t.Actor==c.Id&&t.Squad==c.Team.Id&&t.Town==c.Town&&t.Owner==c.Owner;
    void Finish(World w,string why,bool success=false)
    {
        if(finished)return;
        Volatile.Write(ref published,null);finished=true;reason=why;approach.Dispose();
        log($"PORTERCITYWAIT052_END pass={success} tick={w.Tick} actor={held?.Actor.ToString()??pending?.Actor.ToString()??"none"} nonce={held?.Offer.Nonce??pending?.Offer.Nonce??0} reason={why} nativeProspectiveOnly=True walked=False custody=False stockMutation=False");
    }
    // Only serial Schedule publishes. Read-only immutable offer is the sole parallel input.
    public void Schedule(World w)
    {
        if(!enabled||finished)return;
        if(w.Tick>24000){Finish(w,reason);return;}
        if(pending is not null||held is not null)return;
        if(issued)
        {
            if(Volatile.Read(ref published) is {} prior&&w.Tick>=prior.Offer.Expires)
            {ledger.Snapshot(w.Tick);Finish(w,"offer-expired-without-native-start");}
            return;
        }
        if(w.Tick<nextCheck)return;nextCheck=w.Tick+30;
        // Observe native machine zero/positive independently of the dedicated
        // porter being outdoors or idle; do not mistake the quarry worker for the porter.
        if(!SceneScope(w,out var scene)){reason="native-city-sites-not-ready";return;}
        int count=scene.Mine.Output!.Count;
        if(scene.Mill.Inputs.Length!=1||scene.Mill.Output!.Count!=0||scene.Mill.Inputs[0].Count!=0||
            scene.Mill.Inputs[0].Level!=0||scene.Mill.Inputs[0].StrayCount!=0)
        {Finish(w,"unexpected-initial-target-stock");return;}
        if(!virgin)
        {
            if(count!=0){Finish(w,"source-not-first-observed-empty");return;}
            virgin=true;log($"PORTERCITYWAIT052_VIRGIN tick={w.Tick} stock=0 input=0");
        }
        if(!MiningResident(w,scene,out var miningActor,out bool working)){reason="exact-miner-unavailable";return;}
        if(minerWitnessed&&miningActor!=miningWitness){Finish(w,"native-miner-generation-changed");return;}
        if(working&&!minerWitnessed){minerWitnessed=true;miningWitness=miningActor;log($"PORTERCITYWAIT052_MINER tick={w.Tick} actor={miningActor} nativeOperate=True");}
        if(count>0&&!stockNoted){
            if(!minerWitnessed){Finish(w,"positive-source-before-witnessed-native-miner");return;}
            stockNoted=true;log($"PORTERCITYWAIT052_STOCK tick={w.Tick} miner={miningActor} stock={count} existingNativeOutput=True");
        }
        if(count<=0){reason="native-source-empty";return;}
        if(!ExactScope(w,out var c)){reason="dedicated-native-porter-not-qualified";return;}
        if(Goods(c).Any(i=>i.Record==scene.Mine.Output.Recipe.Item)){Finish(w,"unexpected-initial-porter-stock");return;}
        if(!Idle(w,c)){reason="native-resident-not-idle";return;}
        // Do not consume the one native offer while the naturally idle resident
        // is farther than the exact authored node cap. Wait for a natural local
        // window within the original scenario cap; no reposition or global range.
        bool report=w.Tick>=nextPreviewLog;
        if(report)nextPreviewLog=w.Tick+900;
        if(!approach.Preview(w,c.Id,c.Slot,c.Cold,scene.Donor,scene.Target,scene.Town,report))
        {reason="waiting-for-city-native-node-qualified-idle";return;}
        if(Demand(w) is not {} pair){reason="live-demand-not-discovered";return;}
        if(ledger.TryOffer(pair,Permit,Actor(w,c),w.Tick,600) is not {} offer){reason="ledger-offer-refused";return;}
        log($"PORTERCITYWAIT052_CITY_READY tick={w.Tick} actor={c.Id} nativeNodeGeometry=True cityCap=True noMovement=True");
        issued=true;Volatile.Write(ref published,new Ticket(offer,c.Id,c.Team.Id,c.Town,c.Owner));
        log($"PORTERCITYWAIT052_OFFER tick={w.Tick} actor={c.Id} nonce={offer.Nonce} slot={offer.Slot.Index} sku={offer.Sku} stock={pair.Product.Count} expires={offer.Expires}");
    }
    public float Desire(in ModGoalAsk ask)
    {
        var t=Volatile.Read(ref published);
        if(t is null||ask.Type!=Goal||ask.Id!=t.Actor||ask.SquadId!=t.Squad||ask.Faction!=t.Owner||ask.Town!=t.Town||
            ask.Package!=Package||ask.Role!=AiRole.Leader||ask.PlayerSide||ask.IsAnimal||ask.InCombat||!ask.Carrying.IsNone||
            ask.Tick<t.Offer.Issued||ask.Tick>=t.Offer.Expires)return 0;
        return 1f; // native author weight/tier unchanged; no continuity boost or replan.
    }
    public bool Start(World w,in ModGoalStart ask)
    {
        if(!enabled||finished||pending is not null||held is not null||++startCalls!=1)return false;
        var t=Volatile.Read(ref published);
        if(t is null||ask.Type!=Goal||ask.Id!=t.Actor||!ExactScope(w,out var c)||!ExactTicket(t,c)||ask.Slot!=c.Slot||
            !ReferenceEquals(c.Team,ask.Squad)||c.Cold.Ai?.Goal?.Task.Type!=Goal||!Idle(w,c)||
            Demand(w) is not {} pair||!ledger.CanBeginNativeStart(t.Offer,Actor(w,c),pair,w.Tick)||
            !TaskStart.Eligible(w,c.Cold,Goal))
        {Finish(w,"native-start-recheck-refused");return false;}
        before=pair;goods=Goods(c);origin=w.Characters.Next[c.Slot].Position;sent=w.Tick;
        // Hold not installed until this callback returns true. This pending
        // barrier excludes every further offer/start even if native hold is lost.
        pending=t;
        if(TaskStart.Start(w,c.Slot,new TaskRequest(CharacterTask.Idle,Goal,TaskSource.Goal))!=StartResult.Started)
        {Finish(w,"native-idle-act-out-refused");return false;}
        log($"PORTERCITYWAIT052_START tick={w.Tick} actor={c.Id} nonce={t.Offer.Nonce} nativeCallback=True holdPending=True");
        return true;
    }
    public void SlowWorld(World w)
    {
        if(!enabled||finished||!ReferenceEquals(world,w))return;
        if(pending is {} p&&held is null)
        {
            if(w.Tick!=sent||!ExactScope(w,out var c)||!ExactTicket(p,c)||!ModGoals.Holds(w,c.Slot,Goal)||
                Demand(w) is not {} current||!SameGoods(c)||before is null||
                !ledger.TryAccept(p.Offer,Actor(w,c),current,new CityPorterLedger.NativeStart(
                    p.Offer.Ledger,p.Offer.Nonce,c.Id.ToString(),"37211",w.Tick,true,true),w.Tick))
            {Finish(w,"native-hold-not-confirmed-or-stale");return;}
            held=p;holdNoted=true;lastStock=current.Product.Count;
            log($"PORTERCITYWAIT052_HOLD tick={w.Tick} actor={c.Id} nonce={p.Offer.Nonce} nativeHeld=True chooserAccepted=True");
            return;
        }
        if(held is not {} h)return;
        if(!ExactScope(w,out var a)||!ExactTicket(h,a)||before is null||!SameGoods(a)||
            Vector3.Distance(origin,w.Characters.Next[a.Slot].Position)>1||
            Demand(w) is not {} now||!ApproachGate.Continuous(before,now,lastStock)||
            !SceneScope(w,out var scene))
        {Finish(w,"post-hold-physical-cut-changed");return;}
        lastStock=now.Product.Count;
        if(!routeComplete)
        {
            if(endSeen||!ModGoals.Holds(w,a.Slot,Goal))
            {Finish(w,"native-goal-displaced-before-prospective-query");return;}
            if(!approach.Pulse(w,a.Id,a.Slot,a.Cold,scene.Donor,scene.Target,scene.Town,h.Offer.Expires))
            {Finish(w,approach.Reason);return;}
            if(approach.State==ProspectiveRoutes.Stage.Complete)
            {
                routeComplete=true;Volatile.Write(ref published,null);
                log($"PORTERCITYWAIT052_QUERY_COMPLETE tick={w.Tick} actor={a.Id} nonce={h.Offer.Nonce} donorPlanOnly=True recipientPlanOnly=True walked=False cargo=False");
            }
            return;
        }
        // Native chooser is free to end our owned task. Do not force Done,
        // displace any goal, or send an extra route/transfer command.
        if(endSeen&&holdNoted&&!ModGoals.Holds(w,a.Slot,Goal)&&
            (a.Cold.Running?.Row!=Goal||w.Characters.Next[a.Slot].Task==(byte)CharacterTask.Idle))
        {
            bool released=ledger.TryRelease(h.Offer,new CityPorterLedger.NativeEnd(h.Offer.Ledger,h.Offer.Nonce,a.Id.ToString(),
                "37211",w.Tick,true,true,true),w.Tick);
            Finish(w,released?"native-authored-node-two-leg-plan-no-custody":"ledger-release-refused",released);
        }
        else if(w.Tick-sent>600)Finish(w,"native-end-not-observed");
    }
    public void End(World w,int slot,CharacterId id,TaskType type,ModGoalEnd why)
    {
        if(!enabled||finished||type!=Goal||!ReferenceEquals(w,world)||held is not {} h||h.Actor!=id||
            endSeen||!w.Characters.TryResolveNext(id,out var i)||i!=slot)return;
        endSeen=true;endTick=w.Tick;log($"PORTERCITYWAIT052_NATIVE_END tick={endTick} actor={id} nonce={h.Offer.Nonce} reason={why}");
    }
}
