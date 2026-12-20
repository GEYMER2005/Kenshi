using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.World;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Observation of physical merchant grids. Separate physical lots; no SKU whitelist,
/// stock or price overrides, and no inferred rights to debit or move a lot.
internal static class WorldStockObservation
{
    internal sealed record ObservedLot(int ContainerIndex,int Slot,ItemInstance Evidence);
    internal sealed record Counter(string Building,string Owner,int ExpectedContainers,
        int ObservedContainers,IReadOnlyList<ObservedLot> Lots,bool Complete,string Reason);
    internal static IReadOnlyList<Counter> Scan(World w)
    {
        if(w.SystemOf<PopulationSystem>()?.Data is not {} data||w.ActiveZones is not {} zones)return [];
        var result=new List<Counter>();
        foreach(var candidates in w.Squads.All.Where(s=>s.Shop is {Building:{Length:>0}}).GroupBy(s=>s.Shop!.Building,StringComparer.Ordinal))
        {
            var building=candidates.Key;
            if(string.IsNullOrEmpty(building))continue;
            var fronts=candidates.Where(x=>!x.Leader.IsNone&&w.Characters.IsAlive(x.Leader)&&
                w.Characters.TryResolveNext(x.Leader,out var i)&&w.Characters.Cold(i) is {IsPlayer:false} cold&&
                cold.Medical is {Dead:false}&&cold.Faction==x.Faction&&zones.Contains(WorldLayout.ZoneOf(w.Characters.Next[i].Position.X,w.Characters.Next[i].Position.Z))).Take(2).ToArray();
            if(fronts.Length==0)continue;
            if(fronts.Length!=1){result.Add(new(building,"",0,0,[],false,"ambiguous loaded sellers"));continue;}
            var head=fronts[0];var shop=head.Shop!;var faction=data.FactionId(head.Faction);
            if(string.IsNullOrEmpty(faction)||shop.Containers.Count is <=0 or >1024)
            {result.Add(new(building,faction??"",shop.Containers.Count,0,[],false,"unknown native physical containers"));continue;}
            var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance) { shop.Stock };
            var lots=new List<ObservedLot>();int visited=0;string? problem=null;
            for(int i=0;i<shop.Containers.Count;i++)
            {
                if(w.Fixtures.Find(shop.Containers[i])?.Contents is not {} grid){problem="missing physical container";continue;}
                if(!grids.Add(grid)){problem="shared or duplicated grid";continue;}
                visited++;
                for(int slot=0;slot<grid.Items.Count;slot++)
                {
                    var item=grid.Items[slot];
                    if(string.IsNullOrWhiteSpace(item.Record)||item.Quantity<=0||data.Items.Info(item.Record) is null)
                    {problem="unresolved or invalid physical item";continue;}
                    // Keep the entire native lot snapshot, not grouped by record/display name.
                    lots.Add(new(i,slot,item.Copy()));
                }
            }
            result.Add(new(building,faction,shop.Containers.Count,visited,lots.AsReadOnly(),problem is null,
                problem??"complete observed shelf; commercial rights not inferred"));
        }
        return result.AsReadOnly();
    }
}
