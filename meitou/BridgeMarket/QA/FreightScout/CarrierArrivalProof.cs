using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;

namespace LivingEconomyBridge.Market;

internal sealed class CarrierTransitProof(Action<string> log,string path,ulong expected) : ITickSystem
{
    const string Owner="bridge-carrier-qa", Water="1914-gamedata.base";
    Vector2? started;
    Hand? savedHandle;
    string? savedRecord;
    bool done;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_SAVE")) is not {} p ||
          !ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_CARRIER_EXPECT"),out ulong who)) return;
        c.AddSystem("carrier-transit",_=>new CarrierTransitProof(c.Log,p,who),SystemAnchor.End);
    }

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase))return;
        if(savedHandle is null){
            var sg=SaveGame.Load(path);
            var match=SaveLastingIds.Read(sg.LastingIds)?.Entries.Where(x=>x.Id==expected).Take(2).ToArray();
            if(match is not [{ } m]){done=true;log("QA_CARRIER_END pass=False missing exact sidecar identity");return;}
            savedHandle=m.Hand;savedRecord=m.Record;
        }
        var p=w.Platoons.FindByTag(Owner,"water-test");
        if(p is null){
            if(w.Tick>350){done=true;log("QA_CARRIER_END pass=False exact carrier absent after reload");}
            return;
        }
        var remembered=p.Saved?.Members.SingleOrDefault(x=>x.Source.Handle==savedHandle && x.Source.RecordId==savedRecord);
        var detached=p.Stored?.Members.SingleOrDefault(x=>x.Cold.LastingId.Value==expected);
        var loaded=w.LastingIds.Find(new LastingId(expected));
        var live=w.Characters.TryResolveNext(loaded,out int slot)?w.Characters.Cold(slot):null;
        var grid=live?.Inventory??detached?.Cold.Inventory??remembered?.Inventory;
        var cargo=grid?.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)
            ?? (remembered?.Source.Inventory is {} inv && remembered.Source.Platoon.File is {} file ?
                SaveInventory.Read(file,inv).Where(x=>x.BaseId==Water).Sum(x=>(long)x.Quantity):0);
        bool scope=p.Faction==23 && p.HoldOwner==Owner && p.ModGoal is not null && !p.Pinned;
        if(started is not {} before){
            started=p.Position;
            log($"QA_CARRIER_RESTART tick={w.Tick} stable={expected} state={p.State} stored={p.Stored?.Members.Count} saved={p.Saved?.Members.Count} source={remembered is not null} held={p.HoldOwner} cargo={cargo} x={p.Position.X} z={p.Position.Y}");
        }else if(!scope || cargo!=1 || p.ModArrived || w.Tick>48000){
            done=true;
            log($"QA_CARRIER_END pass={scope && cargo==1 && p.State==PlatoonState.Unloaded && p.ModArrived && Vector2.Distance(before,p.Position)>1000} x={p.Position.X} z={p.Position.Y} moved={Vector2.Distance(before,p.Position)} cargo={cargo} state={p.State} held={p.HoldOwner} arrived={p.ModArrived}");
        }
    }
}
