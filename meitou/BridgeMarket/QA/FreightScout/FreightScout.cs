using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Construction;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Market;

internal sealed class FreightScout(Action<string> log) : ITickSystem
{
    const string Water="1914-gamedata.base";
    static readonly FieldInfo Towns=typeof(ProductionSystem).GetField("_towns",BindingFlags.Instance|BindingFlags.NonPublic)
      ?? throw new NotSupportedException("Population data field absent");
    bool done;
    public void SlowWorld(World w)
    {
        if(done || w.Tick<180)return;
        if(w.SystemOf<ProductionSystem>() is not {} p || Towns.GetValue(p) is not PopulationData data) return;
        done=true;
        var found=new List<(string Key,string Name,int Site,int Owner,bool Loaded,bool Interior)>();
        foreach(var site in data.Sites)
        foreach(var b in site.Buildings)
        {
            var owner=data.LevelOwnerOf(b,data.FactionOfSite(site.Index));
            bool loaded=w.Fixtures.IsRegistered(site.Index);
            if(loaded && w.Fixtures.IsDestroyed(b))continue;
            void Add(string record,string key,bool interior)
            {
                if(data.Db.Find(record) is not {} r)return;
                var m=MachineData.From(data.Db,r);
                if(owner<0 || owner==w.Player.Faction || m is not {IsStorage:true,IsProducer:false,HasInventory:true} ||
                    !m.Accepts(Water,FcsRecordType.Item))return;
                found.Add((key,r.Name,site.Index,owner,loaded,interior));
            }
            Add(b.BuildingId,b.Key,false);
            foreach(var x in b.LayoutBuildings) Add(x.RecordId,x.Id,!x.Outdoors);
        }
        foreach(var item in found.OrderByDescending(x=>x.Loaded).ThenBy(x=>x.Interior).Take(24))
            log($"QA_FREIGHT_STORAGE mapOnly={!item.Loaded} site={item.Site} owner={item.Owner} key={item.Key} name={item.Name} interior={item.Interior}");
        var shopKeys=w.Squads.All.Where(x=>x.Shop?.Building is not null).Select(x=>x.Shop!.Building!).ToHashSet(StringComparer.Ordinal);
        var selected=found.FirstOrDefault(x=>x.Loaded && x.Owner==23 && x.Name=="General Storage Chest" && !shopKeys.Contains(x.Key.Split('/')[0]));
        if(selected.Key is not null){
            var id=ProductionSystem.TownWorkPrefix+selected.Key;
            var before=w.Machines.Find(id); var target=p.TownWork(w,selected.Key); var owner=p.TownGoods(id);
            var stored=w.Fixtures.Find(selected.Key)?.Contents;
            bool pass=target?.Storage is not null && owner?.Owner==selected.Owner && p.OwnTownMachineOf(w,selected.Key,selected.Owner)==id && w.Buildings.Find(id) is null && target.Storage.Items.Count==0;
            log($"QA_FREIGHT_TOWN_PASS pass={pass} id={id} owner={owner?.Owner} legacyLookup={w.Buildings.Find(id) is not null} existed={before is not null} machineUnits={target?.Storage?.Items.Count} fixtureUnits={stored?.Items.Count} sameGrid={stored is not null && ReferenceEquals(stored,target?.Storage)}");
        }else log("QA_FREIGHT_TOWN_PASS no separate registered chest");
        foreach(var x in found.Where(x=>!x.Loaded && !x.Interior && x.Owner==23).Take(12))log($"QA_FREIGHT_OUTDOOR site={x.Site} key={x.Key} name={x.Name}");
        log($"QA_FREIGHT_END tick={w.Tick} waterDestinations={found.Count} registered={found.Count(x=>x.Loaded)} outdoor={found.Count(x=>!x.Interior)} factions={string.Join(",",found.GroupBy(x=>x.Owner).Select(g=>$"{g.Key}:{g.Count()}"))}");
    }
}
