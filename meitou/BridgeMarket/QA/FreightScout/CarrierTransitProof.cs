using System;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Market;

internal sealed class CarrierTransitProof(Action<string> log,string path) : ITickSystem
{
    const string Water="1914-gamedata.base", Owner="bridge-carrier-qa";
    int platoon=-1;
    ulong lasting;
    Vector2? firstOffscreen;
    bool done;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_SAVE")) is not {} p)return;
        c.AddSystem("carrier-transit",_=>new CarrierTransitProof(c.Log,p),SystemAnchor.End);
    }

    static long Count(Inventory? stock)=>stock is null?0:stock.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)
        +(stock.Backpack?.Contents?.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)??0);

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<PopulationSystem>() is not {} pop)return;
        if(platoon<0)
        {
            var templates=pop.Data.Db.OfType(FcsRecordType.SquadTemplate).Where(x=>x.Name.Contains("Shek",StringComparison.OrdinalIgnoreCase) &&
                 (x.Name.Contains("patrol",StringComparison.OrdinalIgnoreCase) || x.Name.Contains("caravan",StringComparison.OrdinalIgnoreCase))).ToArray();
            var rec=templates.FirstOrDefault(x=>x.Name.Contains("caravan",StringComparison.OrdinalIgnoreCase))??templates.FirstOrDefault();
            var i=Enumerable.Range(0,w.Characters.HighWater).FirstOrDefault(n=>w.Characters.Next[n].Alive && w.Characters.Cold(n) is {IsPlayer:true},-1);
            if(rec is null || i<0){done=true;log("QA_CARRIER_END missing Shek roaming template or player");return;}
            var at=w.Characters.Next[i].Position;
            platoon=pop.SpawnPlatoon(w,23,rec.StringId,247,new Vector2(at.X,at.Z),120,260,money:0,maxMembers:2);
            log($"QA_CARRIER_SPAWN id={platoon} key={rec.StringId} template={rec.Name}");
            if(platoon<0){done=true;log("QA_CARRIER_END spawn refused");}
            return;
        }
        if(w.Platoons.Find(platoon) is not {} p || p.Faction!=23)return;
        if(lasting==0)
        {
            if(p.State!=PlatoonState.Loaded || w.Squads.Find(p.SquadId) is not {} squad ||
                !w.Characters.TryResolveNext(squad.Leader,out int leader) || w.Characters.Cold(leader) is not {IsPlayer:false, Inventory:{} cargo} npc)return;
            var player=Enumerable.Range(0,w.Characters.HighWater).Where(n=>w.Characters.Next[n].Alive)
                .Select(n=>w.Characters.Cold(n)).SingleOrDefault(x=>x is {IsPlayer:true});
            var source=player?.Inventory;
            var lot=source?.Items.SingleOrDefault(x=>x.Record==Water);
            var dst=pop.Data.Sites.FirstOrDefault(x=>x.Town.ShownName()=="Admag");
            if(dst is null || lot?.Quantity!=1 || Count(cargo)!=0 || !PopulationSystem.HoldPlatoon(w,platoon,Owner,true) ||
               !PopulationSystem.SendPlatoon(w,platoon,Owner,new Vector2(dst.Position.X,dst.Position.Z)) ||
               !InventoryTransfer.TryMove(source!,lot,cargo,1)){
                done=true;log($"QA_CARRIER_END cannot bind real route/cargo src={Count(source)} target={Count(cargo)}");
                return;
            }
            var id=w.LastingIds.GetOrGive(squad.Leader);
            lasting=id.Value;
            log($"QA_CARRIER_READY tick={w.Tick} native={p.Id} faction={p.Faction} lasting={lasting} player={Count(source)} cargo={Count(cargo)} x={p.Position.X} z={p.Position.Y}");
            return;
        }
        if(p.State!=PlatoonState.Unloaded || p.Stored is not {} stored)return;
        var member=stored.Members.SingleOrDefault(x=>x.Cold.LastingId.Value==lasting);
        long water=Count(member?.Cold.Inventory);
        if(firstOffscreen is not {} prior)
        {
            firstOffscreen=p.Position;
            log($"QA_CARRIER_UNLOADED tick={w.Tick} native={p.Id} cargo={water} x={p.Position.X} z={p.Position.Y}");
        }
        else if(Vector2.Distance(prior,p.Position)>35 || water!=1)
        {
            done=true;
            log($"QA_CARRIER_END pass={water==1 && Vector2.Distance(prior,p.Position)>35} tick={w.Tick} native={p.Id} lasting={lasting} cargo={water} moved={Vector2.Distance(prior,p.Position)} arrived={p.ModArrived}");
        }
    }
}
