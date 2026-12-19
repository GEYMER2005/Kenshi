using System;
using System.Linq;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Gameplay;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
namespace LivingEconomyBridge.Market;
internal sealed class DeliveredReplay(Action<string> log,string save,string site,string item,ulong id,long wallet):ITickSystem
{
    long first=-1;
    bool done;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_REPLAY_PATH")) is not {} p ||
          Environment.GetEnvironmentVariable("BRIDGE_QA_REPLAY_SITE") is not {Length:>0} s ||
          Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_ITEM") is not {Length:>0} i ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_EXPECT"),out ulong who) ||
          !long.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_WALLET"),out long purse)) return;
        c.AddSystem("delivered-cargo-replay",_=>new DeliveredReplay(c.Log,p,s,i,who,purse),SystemAnchor.End);
    }

    public void SlowWorld(World w)
    {
        if(done || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),save,StringComparison.OrdinalIgnoreCase) ||
           w.Buildings.Find(site) is not {Owner:23,Complete:true,TownBuilt:true,TownSiteIndex:244,Record:"5351-furniture_otto.mod"} ||
           w.Machines.Find(site) is not {Storage:{} depot})return;
        var cid=w.LastingIds.Find(new LastingId(id));
        if(!w.Characters.TryResolveNext(cid,out int slot) || !w.Characters.IsAlive(cid) ||
           w.Characters.Cold(slot) is not {IsPlayer:false,Faction:23,Inventory:{} bag} member ||
           w.Squads.Find(member.SquadId) is not {} squad || squad.Leader!=cid)return;
        long stored=NativeFreightRoute.Units(depot,item), cargo=NativeFreightRoute.Units(bag,item);
        bool pass=stored==3 && cargo==0 && squad.Money==wallet;
        if(first<0){first=w.Tick;log($"QA_ROUTE3_REPLAY_START pass={pass} tick={first} storage={stored} cargo={cargo} wallet={squad.Money}");}
        if(pass && w.Tick-first<600)return;
        done=true;log($"QA_ROUTE3_REPLAY_END pass={pass} stable={id} site={site} storage={stored} cargo={cargo} wallet={squad.Money} elapsedTicks={w.Tick-first}");
    }
}
