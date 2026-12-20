using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Numerics;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode is ("trader_sector_census" or "trader_sector_observe"))
       c.AddSystem("spec4-trader-native-sectors",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   List<PopulationSystem.SpawnTraceEntry>? trace;
   Dictionary<(string,string),int> tally=new();
   Dictionary<string,PopulationSystem.SpawnTraceEntry> pending=new();
   HashSet<(string,string)> targets=new();long stop;
   int sectorBirths,matched,verified;
   bool closed;
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<700||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||w.SystemOf<PopulationSystem>() is not {} p)return;
     var who=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(who,out int observed))return;
     var at=w.Characters.Next[observed].Position;
     if(stop==0) {
       var records=NativeWanderingMerchants.Read(w).Entries.Where(e=>e.Source=="positive-native-homeless").ToArray();
       targets=records.Select(e=>(e.Origin,e.Template)).ToHashSet();
       if(targets.Count==0||p.Data.Biomes is not {} map){closed=true;log("TRADER_SECTOR_END no data");return;}
       if(mode=="trader_sector_census"){
         var ids=records.Select(e=>e.Origin).ToHashSet(StringComparer.Ordinal);
         var town=PopulationSystem.TownZones(p.Data);
         foreach(var t in w.Buildings.Towns)town.Add(WorldLayout.ZoneOf(t.Position.X,t.Position.Z));
         Dictionary<string,List<(Vector2 point,ZoneCoordinate zone)>> points=new(StringComparer.Ordinal);
         for(int cz=0;cz<WeatherAreas.Cells;cz++)for(int cx=0;cx<WeatherAreas.Cells;cx++){
           int i=map.GroupOf(cx,cz);if(i<0||!ids.Contains(map.Groups[i].Id))continue;
           var zone=new ZoneCoordinate(cx,cz);if(town.Contains(zone))continue;
           var(a,b,c,d)=WeatherAreas.CellRect(cx,cz);float x=(a+c)*0.5f,z=(b+d)*0.5f;
           if(!map.IsPainted(x,z)||WorldLayout.ZoneOf(x,z)!=zone)continue;
           var id=map.Groups[i].Id;
           if(!points.TryGetValue(id,out var list))points.Add(id,list=new());
           list.Add((new(x,z),zone));
         }
         foreach(var (id,list) in points.OrderBy(a=>a.Key))
         foreach(var (point,zone) in list.OrderBy(x=>Vector2.DistanceSquared(x.point,new(at.X,at.Z))).Take(5)){
            var local=records.Where(e=>e.Origin==id).Select(e=>e.Template).Distinct();
            log($"TRADER_SECTOR_POINT biome={id} zone={zone} x={(int)point.X} z={(int)point.Y} totalCandidateGroupCells={list.Count} templates={string.Join(",",local)} active={w.ActiveZones?.Contains(zone)} loaded={w.LoadedZones?.Contains(zone)} requested={w.RequestedZones?.Contains(zone)}");
         }
         closed=true;log($"TRADER_SECTOR_END mode=map positivePools={targets.Count} nativeMapCandidateGroups={points.Count} noWrites=True");return;
       }
       if(p.SpawnTrace is not null){closed=true;log("TRADER_SECTOR_END refuses replacing another trace");return;}
       p.SpawnTrace=trace=new();stop=w.Tick+14500;
       log($"TRADER_SECTOR_ARM whence={at.X:F0},{at.Z:F0} targets={targets.Count} observeOnly=True");
     }
     if(trace is not {} own||!ReferenceEquals(p.SpawnTrace,own)){closed=true;log("TRADER_SECTOR_END trace ownership lost");return;}
     foreach(var row in own){
        if(!row.Source.StartsWith("sector:",StringComparison.Ordinal))continue;
        sectorBirths++;
        var biome=p.Data.BiomeGroupAt(new(row.X,row.Z));
        if(biome is null)continue;
        var key=(biome,row.TemplateId);
        tally[key]=tally.GetValueOrDefault(key)+1;
        if(!targets.Contains(key))continue;
        matched++;pending[row.SquadId.ToString()]=row;
        log($"TRADER_SECTOR_BIRTH tick={row.Tick} origin={biome} native={row.TemplateId} squad={row.SquadId} position={row.X:F0},{row.Z:F0} source={row.Source}");
     }
     own.Clear();
     foreach(var (key,row) in pending.ToArray()){
        if(w.Squads.Find(row.SquadId) is not {} squad||squad.TemplateId!=row.TemplateId||squad.Shop is not {Building:null} shop||
          !w.Characters.IsAlive(squad.Leader)||!w.Characters.TryResolveNext(squad.Leader,out int leader)||
          w.Characters.Cold(leader) is not {IsPlayer:false} cold)continue;
        var native=shop.Stock.Items.Sum(x=>x.Quantity);
        if(native<=0)continue;
        verified++;pending.Remove(key);
        log($"TRADER_SECTOR_STOCK tick={w.Tick} npc={cold.LastingId.Value} qty={native} tradeSquad={row.SquadId} cats={squad.Money} nativeTemplate={squad.TemplateId} naturalBirthTrace=True");
     }
     if(w.Tick<stop&&verified==0)return;
     foreach(var group in tally.GroupBy(x=>x.Key.Item1).OrderByDescending(x=>x.Sum(y=>y.Value)).Take(12))
       log($"TRADER_SECTOR_CONTROL biome={group.Key} nativeBirths={group.Sum(x=>x.Value)} templates={group.Count()}");
     p.SpawnTrace=null;trace=null;closed=true;log($"TRADER_SECTOR_END mode=observe totalActualBirths={sectorBirths} matchingBorn={matched} physicallyStocked={verified} noSpawningNoCommands=True");
   }
 }
}
