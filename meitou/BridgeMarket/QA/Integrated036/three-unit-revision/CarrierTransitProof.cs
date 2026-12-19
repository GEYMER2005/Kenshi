using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.Market;

internal sealed class CarrierTransitProof(Action<string> log,string path,string Water,ulong Buyer,long wallet) : ITickSystem
{
    const string Owner="bridge-carrier-qa", Tag="bought-three";
    int platoon=-1;
    Vector2? first;
    bool done;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_SAVE")) is not {} p ||
           Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_ITEM") is not {Length:>0} item ||
           !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_STABLE"),out ulong buyer) ||
           !long.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_WALLET"),out long purse))return;
        c.AddSystem("carrier-transit",_=>new CarrierTransitProof(c.Log,p,item,buyer,purse),SystemAnchor.End);
    }

    long Count(Inventory? grid)=>(grid?.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)??0)+(grid?.Backpack?.Contents?.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)??0);

    public void SlowWorld(World w)
    {
        if(done || w.Tick<40 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<PopulationSystem>() is not {} pop)return;
        var town=pop.Data.Sites.FirstOrDefault(x=>x.Town.ShownName()=="Admag");
        if(town is null || pop.Data.FactionOfSite(town.Index)!=23){log("QA_BOUGHT_END pass=False town");done=true;return;}
        if(platoon<0)
        {
            var cid=w.LastingIds.Find(new LastingId(Buyer));
            if(!w.Characters.TryResolveNext(cid,out int slot) || !w.Characters.IsAlive(cid) ||
               w.Characters.Cold(slot) is not {IsPlayer:false,InCombat:false,Faction:23, Inventory:{} cargo} cold ||
               w.Squads.Find(cold.SquadId) is not {} s || s.Leader!=cid || w.Platoons.Find(s.PlatoonId) is not {State:PlatoonState.Loaded,ModSpawned:true} p)
                return;
            if(Count(cargo)!=3 || s.Money!=wallet || !PopulationSystem.HoldPlatoon(w,p.Id,Owner,true) ||
               !PopulationSystem.SendPlatoon(w,p.Id,Owner,new Vector2(town.Position.X,town.Position.Z))){
                done=true;log($"QA_BOUGHT_END pass=False wrong preloaded state units={Count(cargo)} purse={s.Money}");return;}
            p.ModTags[Owner]=Tag;platoon=p.Id;
            log($"QA_BOUGHT_READY tick={w.Tick} stable={Buyer} native={p.Id} cargo={Count(cargo)} wallet={s.Money}");
            return;
        }
        if(w.Platoons.Find(platoon) is not {State:PlatoonState.Unloaded,Saved:{} saved} p2)return;
        var member=saved.Members.SingleOrDefault(x=>x.Cold?.LastingId.Value==Buyer);
        if(member is null || member.Position is not {} raw)return;
        long water=Count(member.Inventory??member.Cold?.Inventory);
        if(first is not {} from){
            first=p2.Position;
            log(FormattableString.Invariant($"QA_BOUGHT_OFFSCREEN tick={w.Tick} stable={Buyer} units={water} x={p2.Position.X} z={p2.Position.Y} anchorX={saved.Anchor.X} anchorZ={saved.Anchor.Y} memberX={raw.X} memberZ={raw.Z}"));
            return;
        }
        float moved=Vector2.Distance(from,p2.Position);
        if(moved>35 || water!=3 || p2.Money!=wallet){
            done=true;log($"QA_BOUGHT_END pass={water==3&&p2.Money==wallet&&moved>35} tick={w.Tick} stable={Buyer} cargo={water} wallet={p2.Money} moved={moved}");
        }
    }
}
