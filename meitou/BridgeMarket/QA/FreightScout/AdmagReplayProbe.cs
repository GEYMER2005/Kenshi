using System;
using System.Linq;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Market;

internal sealed class AdmagReplayProbe(Action<string> log,string path) : ITickSystem
{
    const string Site="2-zone12.35-INGAME", Water="1914-gamedata.base", Owner="bridge-carrier-qa";
    const ulong Identity=14569564241049681921;
    bool first,done;
    static long Count(Inventory? grid)=>grid?.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)??0;
    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_ADMAG_REPLAY")) is not {} p)return;
        c.AddSystem("admag-replay",_=>new AdmagReplayProbe(c.Log,p),SystemAnchor.End);
    }

    public void SlowWorld(World w)
    {
        if(done || w.Tick<(first?480:180) || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase))return;
        if(w.Buildings.Find(Site) is not {Complete:true,TownBuilt:true,Owner:23,TownSiteIndex:244} ||
            w.Machines.Find(Site) is not {Storage:{} destination})return;
        var p=w.Platoons.FindByTag(Owner,"water-test");
        if(p is null)return;
        var carrier=w.LastingIds.Find(new LastingId(Identity));
        long cargo=-1, purse=p.Money;
        if(w.Characters.TryResolveNext(carrier,out int slot) && w.Characters.Cold(slot) is {Inventory:{} source} cold &&
           w.Squads.Find(cold.SquadId) is {} squad)
        {cargo=Count(source);purse=squad.Money;}
        else if(p.Stored?.Members.SingleOrDefault(x=>x.Cold.LastingId.Value==Identity) is {} det)
        {cargo=Count(det.Cold.Inventory);}
        else if(p.Saved is {} saved)
        {
            var meta=SaveLastingIds.Read(SaveGame.Load(path).LastingIds)?.Entries.SingleOrDefault(x=>x.Id==Identity);
            var row=meta is {} who ? saved.Members.SingleOrDefault(x=>x.Source.Handle==who.Hand && x.Source.RecordId==who.Record):null;
            if(row is not null && row.Source.Platoon.File is {} file)
                cargo=row.Inventory is {} inventory?Count(inventory):row.Source.Inventory is {} persisted?
                   SaveInventory.Read(file,persisted).Where(x=>x.BaseId==Water).Sum(x=>(long)x.Quantity):0;
        }
        if(cargo<0)return;
        bool pass=Count(destination)==1 && cargo==0 && purse==200;
        log($"QA_ADMAG_REPLAY tick={w.Tick} pass={pass} same={Identity} cargo={cargo} depot={Count(destination)} wallet={purse} phase={(first?"late":"first")}");
        if(first || !pass)done=true;
        first=true;
    }
}
