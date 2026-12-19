using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Production;

namespace LivingEconomyBridge.Meitou;

// Isolated scenario: no water, item, money or crop is seeded.
internal sealed class FarmWaterProof(Action<string> log,string save) : ITickSystem
{
    const string Well="1924-gamedata.base", Farm="56912-rebirth.mod", Wind="42188-rebirth.mod", Water="1914-gamedata.base";
    string? wellId=Environment.GetEnvironmentVariable("BRIDGE_QA_FARM_EXISTING_WELL"),farmId=Environment.GetEnvironmentVariable("BRIDGE_QA_FARM_EXISTING_FIELD");
    ulong workerId;
    int owner;
    ScopedAutoHaul? route;
    long maxWell,maxFarm,minAfterFarm=long.MaxValue, last;
    bool seenWaterInWorker,sawNativeFetch,done;

    internal static void Register(ModContext c)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_QA_FARM_SAVE") is not {Length:>0} p ||
           !Path.IsPathFullyQualified(p) || !Path.GetFileName(p).StartsWith("Bridge-QA-",StringComparison.Ordinal))return;
        c.AddSystem("farm-native-water-proof",_=>new FarmWaterProof(c.Log,p),SystemAnchor.End);
    }

    static long Count(Inventory grid)=>grid.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)+
        (grid.Backpack?.Contents?.Items.Where(i=>i.Record==Water).Sum(i=>(long)i.Quantity)??0);
    void Fail(string detail){done=true;log("QA_FARM_END pass=False "+detail);}

    public void SlowWorld(World w)
    {
        if(done || w.Tick<300 || w.Settings.Server is not null || w.Players.Seats.Count!=1 ||
           !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase) ||
           w.SystemOf<ConstructionSystem>() is not {} construction ||
           w.SystemOf<ProductionSystem>() is not {} production)return;
        if(wellId is not null && farmId is not null && workerId==0)
        {
            if(w.Players.Seats[0].Selection.Distinct().ToArray() is not [var priorWorker] ||
               !w.Characters.TryResolveNext(priorWorker,out int priorSlot) ||
               w.Characters.Cold(priorSlot) is not {IsPlayer:true,Inventory:{} priorBag} priorActor ||
               w.Buildings.Find(wellId) is not {Complete:true,Record:Well} priorWell ||
               w.Buildings.Find(farmId) is not {Complete:true,Record:Farm} priorFarm ||
               priorWell.Owner!=priorActor.Faction || priorFarm.Owner!=priorActor.Faction ||
               production.Ensure(w,priorWell) is not {Output:{} priorOutput} ||
               production.Ensure(w,priorFarm) is not {} priorField)return;
            if(Count(priorBag)!=0 || priorField.Inputs.Where(x=>x.Takes(Water)).Sum(x=>x.Count)!=0 ||
               priorOutput.Recipe.Item!=Water || priorOutput.Count<2){Fail("saved native setup no longer eligible");return;}
            owner=priorActor.Faction;workerId=w.LastingIds.GetOrGive(priorWorker).Value;
            log($"QA_FARM_REUSE realWellUnits={priorOutput.Count} farmWater=0 workerWater=0 same={workerId}");
        }
        if(wellId is null || farmId is null)
        {
            if(w.Players.Seats[0].Selection.Distinct().ToArray() is not [var player] ||
               !w.Characters.TryResolveNext(player,out int slot) ||
               w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag} actor)return;
            if(Count(bag)!=0){Fail("fixture buyer starts with water; isolation refused");return;}
            var center=w.Characters.Next[slot].Position;
            var near=new Vector2(center.X,center.Z);
            var positions=new System.Collections.Generic.List<Vector3>();
            foreach(float distance in new[]{45f,65f,95f,130f,155f})
                for(int direction=0;direction<12;direction++)
                {
                    float angle=direction*MathF.Tau/12;
                    var point=near+new Vector2(MathF.Cos(angle),MathF.Sin(angle))*distance;
                    if(WalkableSpots.Nearest(w.Walkability,point,out var at,28) &&
                       WalkableSpots.GroundLevel(w.Walkability,at) is {} y &&
                       MathF.Abs(y-center.Y)<20)
                    {
                        var result=new Vector3(at.X,y,at.Y);
                        if(!positions.Any(x=>Vector3.DistanceSquared(x,result)<9))positions.Add(result);
                    }
                }
            var sites=(from first in positions
                       from second in positions let d=Vector3.Distance(first,second)
                       where d>40 && d<86
                       from power in positions
                       where Vector3.Distance(first,power)>35 && Vector3.Distance(second,power)>35 &&
                             Vector3.Distance(first,power)<115 && Vector3.Distance(second,power)<115
                       select (first,second,power)).Take(1).ToArray();
            if(sites is not [(var firstSite,var secondSite,var powerSite)]){
                if(w.Tick>2000)Fail("no safe walkable farm fixture layout");return;}
            var prior=w.Buildings.All.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            construction.Inputs(w,[new DebugPlacePlayerBuildings([
                 new PlannedBuilding(Well,firstSite,Quaternion.Identity),
                 new PlannedBuilding(Farm,secondSite,Quaternion.Identity),
                 new PlannedBuilding(Wind,powerSite,Quaternion.Identity)]){Tick=w.Tick}]);
            var added=w.Buildings.All.Where(x=>!prior.Contains(x.Id)&&x.Complete&&x.Owner==actor.Faction).ToArray();
            var well=added.SingleOrDefault(x=>x.Record==Well);var farm=added.SingleOrDefault(x=>x.Record==Farm);
            if(well is null || farm is null || added.Count(x=>x.Record==Wind)!=1 ||
               production.Ensure(w,well) is not {Output:{} o} || o.Recipe.Item!=Water || o.Count!=0 ||
               production.Ensure(w,farm) is not {} f || !f.Inputs.Any(x=>x.Takes(Water)) ||
               f.Inputs.Where(x=>x.Takes(Water)).Sum(x=>x.Count)!=0){
                Fail("expected an empty native well and farm under the same owner");return;}
            wellId=well.Id;farmId=farm.Id;owner=actor.Faction;workerId=w.LastingIds.GetOrGive(player).Value;
            log($"QA_FARM_EMPTY well={wellId} farm={farmId} worker={workerId} wellCount=0 farmWater=0 workerWater=0");
            return;
        }
        var id=w.LastingIds.Find(new LastingId(workerId));
        if(!w.Characters.TryResolveNext(id,out int index) ||
           w.Characters.Cold(index) is not {IsPlayer:true,Inventory:{} cargo} current ||
           current.Faction!=owner ||
           w.Machines.Find(wellId) is not {Output:{} source} ||
           w.Machines.Find(farmId) is not {} destination)return;
        int wellUnits=source.Count;
        long farmUnits=destination.Inputs.Where(x=>x.Takes(Water)).Sum(x=>(long)x.Count);
        long carrying=Count(cargo);
        maxWell=Math.Max(maxWell,wellUnits);
        maxFarm=Math.Max(maxFarm,farmUnits);
        if(maxFarm>0)minAfterFarm=Math.Min(minAfterFarm,farmUnits);
        if(route is null && wellUnits>1)
        {
            route=new ScopedAutoHaul([new AutoHaulRule(save,workerId,farmId,Water)],log);
            route.Ready(w,true);
            log($"QA_FARM_NATURAL_PRODUCTION units={wellUnits} tick={w.Tick}");
        }
        if(route is not null)
        {
            route.SlowWorld(w);
            if(current.HaulSite==wellId && current.HaulFetch==Water)sawNativeFetch=true;
            if(carrying>0 && wellUnits<maxWell && !seenWaterInWorker){
                seenWaterInWorker=true;log($"QA_FARM_REAL_CARGO well={wellUnits} baselineMax={maxWell} carrier={carrying} tick={w.Tick}");}
        }
        if(w.Tick-last>=1500){last=w.Tick;log($"QA_FARM_TRACE tick={w.Tick} well={wellUnits} bag={carrying} farm={farmUnits} fetch={sawNativeFetch} phase={current.HaulSite}/{current.HaulFetch}");}
        if(seenWaterInWorker && sawNativeFetch && maxFarm>0 && minAfterFarm<maxFarm)
        {
            done=true;log($"QA_FARM_END pass=True wellProduced={maxWell} sameWorker={workerId} peakFarm={maxFarm} afterConsumption={farmUnits}");
        }
    }
}
