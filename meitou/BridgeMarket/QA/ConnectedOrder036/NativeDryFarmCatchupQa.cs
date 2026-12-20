using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Construction;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(mode is not ("farm_catchup_control" or "farm_catchup_scoped")||
      Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is not {} save||
      !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits")return;
   var probe=new Probe(save,mode=="farm_catchup_scoped",c.Log);
   if(!ScopedFarmIrrigation.Install(c,probe.ShouldGuard)){c.LogError("FARM_OFFSCREEN_END native signature unavailable");return;}
   c.AddSystem("spec4-native-offscreen-farm",_=>probe,SystemAnchor.End);
 }
 sealed class Probe(string save,bool guard,Action<string> log):ITickSystem
 {
   const string TownReference="1-zone18.35-INGAME";
   string? siteKey,owner;
   Machine? exact;
   long born,farAt;
   float growthA;
   bool done,returnSignal;
   double lastActive;
   float coldGrowth;
   internal bool ShouldGuard(World w,string site)=>guard&&siteKey==site&&
     string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)&&
     w.Buildings.Find(site) is {Complete:true,Destroyed:false} b&&
     w.SystemOf<PopulationSystem>()?.Data.FactionId(b.Owner)==owner;
   void End(string s){log("FARM_OFFSCREEN_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>() is not {} population||w.SystemOf<ConstructionSystem>() is not {} construction||
        w.SystemOf<ProductionSystem>() is not {} production)return;
     var p=population.Data;
     if(siteKey is null)
     {
        if(w.Buildings.Find(TownReference) is not {TownBuilt:true,Complete:true} root||p.FactionId(root.Owner)is not {} faction)
        {if(w.Tick>3500)End("no exact city QA reference");return;}
        var definition=p.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
             .Select(r=>production.Data(r.StringId)).FirstOrDefault(d=>d is {Farm:{DroughtMultiplier:<0.999f},Inputs.Count:>0}&&construction.Data(d.Id) is not null);
        if(definition is null||construction.Data(definition.Id)is not {} k){End("no effective farm with native drought behavior");return;}
        var origin=new Vector2(root.Position.X,root.Position.Z);
        foreach(float radius in new[]{110f,160f,225f,320f})
        foreach(var axis in new[]{Vector2.UnitX,-Vector2.UnitX,Vector2.UnitY,-Vector2.UnitY})
        {
           if(!WalkableSpots.Nearest(w.Walkability,origin+axis*radius,out var q,14)||
              WalkableSpots.GroundLevel(w.Walkability,q) is not {} y||
              w.Buildings.All.Any(b=>Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),q)<55*55))continue;
           var zone=WorldLayout.ZoneOf(q.X,q.Y);
           if(w.ActiveZones?.Contains(zone)!=true)continue;
           var b=new BuildSite{Id=w.Buildings.NewId(zone,p.LevelBuildingIds),Record=k.Id,Name=k.Name,Position=new(q.X,y,q.Y),
              Rotation=Quaternion.Identity,Owner=root.Owner,TownBuilt=true,TownSiteIndex=root.TownSiteIndex,Town=root.Town,
              InNoTown=root.InNoTown,ForeignTown=root.ForeignTown,LevelTown=root.LevelTown,Complete=true,Target=k.Target,Rate=k.Rate,Progress=k.Target,
              Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
           w.Buildings.Add(b);
           if(production.Ensure(w,b) is not {Farm:{},Inputs.Length:>0} m||m.Inputs.Any(x=>x.Count!=0||x.Level>0))
           {End("native QA farm is not dry and active");return;}
           production.UnloadedProduction=false; // QA-only switch, applies equally to both copies.
           exact=m;siteKey=b.Id;owner=faction;born=w.Tick;lastActive=w.GameHours;
           log($"FARM_SCOPE_READY id={siteKey} effectiveFarm={b.Record} nativeOwner={owner} water=0 guard={guard} productionUnloaded={production.UnloadedProduction} editorFixture=True");
           return;
        }
        End("no safe QA farm land");return;
     }
     if(w.Buildings.Find(siteKey) is not {} site||w.Machines.Find(siteKey) is not {Farm:{} f} machine||!ReferenceEquals(machine,exact))
     {End("unloaded or replaced machine has no admissible growth observation");return;}
     bool far=w.ActiveZones?.Contains(site.Zone)==false&&w.LoadedZones?.Contains(site.Zone)==false&&w.RequestedZones?.Contains(site.Zone)==false;
     if(!far)
     {
         if(returnSignal&&w.ActiveZones?.Contains(site.Zone)==true&&w.LoadedZones?.Contains(site.Zone)==true)
         {
            End($"catchup observed=True guarded={guard} hoursAway={w.GameHours-lastActive} growthBefore={coldGrowth} growthAfter={f.Growth} status={f.Status} water={machine.Inputs.Sum(x=>x.Count+x.Level)} output={machine.Output?.Count}");
            return;
         }
         if(farAt==0){lastActive=w.GameHours;coldGrowth=f.Growth;}
         if(farAt==0&&w.Tick-born>4000)End("could not establish true unloaded condition");
         return;
     }
     bool dry=w.Weather?.At(machine.Position.X,machine.Position.Z) is not {Wetness:>0}&&machine.Inputs.All(x=>x.Count==0&&x.Level<=0.00001);
     if(!dry){End("weather or input added actual moisture; not a dry experiment");return;}
     if(farAt==0){farAt=w.Tick;growthA=f.Growth;log($"FARM_OFFSCREEN_BEGIN tick={farAt} growth={growthA} status={f.Status} water=0");}
     if(!returnSignal&&w.GameHours-lastActive>1.12)
     {
        returnSignal=true;
        log($"FARM_CATCHUP_RETURN_NOW tick={w.Tick} hoursAway={w.GameHours-lastActive} beforeNativeReturn={f.Growth} water=0 fullUnloaded=True");
     }
   }
 }
}