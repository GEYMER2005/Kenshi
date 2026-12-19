using System;
using System.Linq;
using System.IO;
using System.Reflection;
using System.Numerics;
using HarmonyLib;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.Market;

internal sealed class ExpansionDepotProof(Action<string> log,string path) : ITickSystem
{
    const string Record="1950-gamedata.base", Water="1914-gamedata.base";
    const int Owner=23, Town=247;
    static string? Expected=>Environment.GetEnvironmentVariable("BRIDGE_QA_DEPOT_ID");
    static string? Mode=>Environment.GetEnvironmentVariable("BRIDGE_QA_DEPOT_MODE");
    bool done;
    string? built;
    static bool Matches(BuildSite s)=>s.TownBuilt && s.TownSiteIndex==Town && s.Owner==Owner && s.Complete && s.Record==Record;
    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity);
    static MethodInfo? ReadInventory;
    static Action<string>? trace;

    internal static void Register(ModContext c)
    {
        if(NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_DEPOT_SAVE")) is not {} p)return;
        if(Mode=="repair"){
            trace=c.Log;
            ReadInventory=typeof(MachineSave).GetMethod("ReadInventory",BindingFlags.Static|BindingFlags.NonPublic,null,
                [typeof(SaveGame),typeof(BuildSite),typeof(Machine),typeof(ItemFactory)],null)
                ?? throw new NotSupportedException("Expected 0.36.0 native MachineSave.ReadInventory.");
            c.Log("QA_DEPOT_REPAIR_READY exact world tick");
        }
        c.AddSystem("expansion-depot-proof",_=>new ExpansionDepotProof(c.Log,p),SystemAnchor.End);
    }

    static void RestoreExact(SaveGame __0,World __1,ProductionSystem __2,ItemFactory __3)
    {
        if(Expected is not {} id || __1.Settings.Server is not null ||
           !string.Equals(NativeShopScope.Normalize(__1.Start.SaveFolder),NativeShopScope.Normalize(Environment.GetEnvironmentVariable("BRIDGE_QA_DEPOT_SAVE")),StringComparison.OrdinalIgnoreCase) ||
           __1.Buildings.Find(id) is not {} site || !Matches(site) || site.Owner==__1.Player.Faction ||
           !__0.Zones.TryGetValue(site.Zone,out var zone) ||
           zone.BuildingList?.Instances.SingleOrDefault(x=>x.Id==id) is not {} instance)return;
        var states=zone.File.Records.Where(x=>instance.States.Contains(x.StringId) && x.RecordType==FcsRecordType.InventoryState).Take(2).ToArray();
        if(states.Length!=1 || SaveInventory.Read(zone.File,states[0]).Sum(x=>x.BaseId==Water?x.Quantity:0)!=1)return;
        if(__2.Ensure(__1,site) is not {Storage:{Items.Count:0} stock} m || !m.Data.IsStorage || !m.Data.Accepts(Water,FcsRecordType.Item))return;
        ReadInventory!.Invoke(null,[__0,site,m,__3]);
        __1.Machines.Touch();
        trace?.Invoke($"QA_DEPOT_REPAIR id={id} nativeDiskWater=1 runtimeWater={Count(stock)}");
    }

    public void SlowWorld(World w)
    {
        if(done || w.Tick<180 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
            !string.Equals(NativeShopScope.Normalize(w.Start.SaveFolder),path,StringComparison.OrdinalIgnoreCase) ||
            w.SystemOf<ProductionSystem>() is not {} prod)return;
        if(Mode!="transfer"){
            if(Expected is not {} id || w.Buildings.Find(id) is not {} s || !Matches(s)){
                done=true;log("QA_DEPOT_RESULT site not restored");return;}
            if(Mode=="repair")RestoreExact(SaveGame.Load(path),w,prod,prod.Items);
            var native=w.Machines.Find(id);
            long? water=(native ?? prod.Ensure(w,s))?.Storage is {} stock?Count(stock):null;
            log($"QA_DEPOT_RESULT mode={Mode} id={id} owner={s.Owner} town={s.TownSiteIndex} water={water} preExisting={native is not null}");
            done=true;
            return;
        }
        if(built is null){
            if(w.SystemOf<ConstructionSystem>() is not {} construction)return;
            var slot=Enumerable.Range(0,w.Characters.HighWater).FirstOrDefault(n=>w.Characters.Next[n].Alive && w.Characters.Cold(n) is {IsPlayer:true},-1);
            if(slot<0)return;
            var at=w.Characters.Next[slot].Position+new Vector3(75,0,45);
            var prior=w.Buildings.All.Select(s=>s.Id).ToHashSet(StringComparer.Ordinal);
            construction.Inputs(w,[new DebugPlacePlayerBuildings([new PlannedBuilding(Record,at,Quaternion.Identity){TownOwned=true}]){Tick=w.Tick}]);
            var created=w.Buildings.All.SingleOrDefault(x=>!prior.Contains(x.Id) && Matches(x));
            if(created is null){done=true;log("QA_DEPOT_RESULT no matching completed expansion");return;}
            built=created.Id;
            return;
        }
        var site=w.Buildings.Find(built);
        if(site is null || !Matches(site))return;
        var m2=prod.Ensure(w,site);
        var inv=Enumerable.Range(0,w.Characters.HighWater).Where(n=>w.Characters.Next[n].Alive)
            .Select(n=>w.Characters.Cold(n)).SingleOrDefault(x=>x is {IsPlayer:true})?.Inventory;
        var lot=inv?.Items.SingleOrDefault(i=>i.Record==Water);
        if(inv is null || lot?.Quantity!=1 || m2?.Storage is not {} grid || Count(grid)!=0 || !m2.Data.IsStorage || !m2.Data.Accepts(Water,FcsRecordType.Item)){
            done=true;log("QA_DEPOT_RESULT transfer preconditions not met");return;}
        bool pass=InventoryTransfer.TryMove(inv,lot,grid,1) && Count(inv)==0 && Count(grid)==1;
        log($"QA_DEPOT_RESULT mode=transfer id={site.Id} pass={pass} owner={site.Owner} town={site.TownSiteIndex} water={Count(grid)}");
        done=true;
    }
}
