using System;
using System.Collections.Generic;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

namespace LivingEconomyBridge.ConnectedOrder;

/// Source candidates, not an instruction to spawn, draft an actor or generate
/// goods. The world-state predicates are the same predicates the engine uses.
internal static class NativeWanderingMerchants
{
    internal sealed record Entry(string Source,string Origin,string Faction,string Template,int Weight,int NativeVendorRoles);
    internal sealed record Report(IReadOnlyList<Entry> Entries,bool EffectiveBiomes,string Caveat);
    internal static Report Read(World w)
    {
        if(w.SystemOf<PopulationSystem>() is not {} population)return new([],false,"population systems unavailable");
        var p=population.Data;var db=p.Db;
        var rows=new List<Entry>();var templates=new Dictionary<string,SquadTemplate?>(StringComparer.Ordinal);
        void Add(string source,string origin,string owner,string id,int weight)
        {
            if(weight<=0||string.IsNullOrWhiteSpace(id))return;
            if(!templates.TryGetValue(id,out var t))
            {
                var rec=db.Find(id);
                t=rec is not null&&SquadFactory.IsTemplate(rec)?SquadTemplate.From(rec):null;
                templates[id]=t;
            }
            if(t is not {HasShop:true}||!t.WorldState.All(r=>IWorldStates.Passes(population.States,db,r.Id,r.V0)))return;
            rows.Add(new(source,origin,owner,id,weight,t.Vendors.Count));
        }
        if(p.Biomes is {} native)
        {
            foreach(var group in native.Groups)
            if(group.HomelessSpawnAmount>0&&float.IsFinite(group.HomelessSpawnAmount))
               foreach(var link in group.HomelessSpawns)Add("positive-native-homeless",group.Id,"",link.Id,link.V0);
        }
        foreach(var site in p.Sites)
        {
           if(population.StatusOf(site.Index).ToString()!="Loaded"||p.FactionId(p.FactionOfSite(site.Index)) is not {} owned||
              population.Settings.RoamingShare<=0)continue;
           foreach(var link in site.Town.RoamingSquads)Add("loaded-town-roaming-pool",site.Town.Id,owned,link.Id,link.V0);
        }
        return new(rows.OrderBy(x=>x.Source,StringComparer.Ordinal).ThenBy(x=>x.Origin,StringComparer.Ordinal)
                       .ThenBy(x=>x.Template,StringComparer.Ordinal).ToArray(),p.Biomes is not null,
            "possible templates only; sector caps, route, provenance and cargo need separate native attestation");
    }
}