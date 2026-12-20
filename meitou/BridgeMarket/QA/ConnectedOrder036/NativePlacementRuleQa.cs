using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Population;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var definition=Environment.GetEnvironmentVariable("LEB_PRODUCER_RECORD");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      !string.IsNullOrWhiteSpace(definition)&&Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("placement_rules" or "placement_ghost"))
       c.AddSystem("spec4-native-placement-rules-observation",_=>new Probe(c.Log,save,definition,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="placement_ghost"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string definition,bool ghost):ITickSystem
 {
   bool done;
   long lastTry;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>()?.Data is not {} p||w.SystemOf<ConstructionSystem>() is not {} c||c.Data(definition) is not {} building)
     {done=true;log("PLACEMENT_END definition or level towns unavailable");return;}
     var towns=w.Buildings.Towns.Select(x=>PlacementTown.Outpost(new Vector2(x.Position.X,x.Position.Z),x.Radius,x.Owner==w.Player.Faction))
       .Concat(p.Sites.Select(s=>new PlacementTown(s.Town,new Vector2(s.Position.X,s.Position.Z)))).ToArray();
     string owner=p.PlayerFaction>=0?p.FactionRecord(p.PlayerFaction).Id:"";
     if(owner.Length==0){done=true;log("PLACEMENT_END no player-owner record");return;}
     if(ghost){
          if(w.Tick-lastTry<300)return;
          lastTry=w.Tick;
          var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
          if(!w.Characters.TryResolveNext(actor,out var i))return;
          var p3=w.Characters.Next[i].Position;
          var centre=new Vector2(p3.X,p3.Z);
          int active=0, allowed=0;
          foreach(float r in new[]{18,30,55,90,145,250}){
           for(int step=0;step<12;step++){
             var t=centre+r*new Vector2(MathF.Cos(step*MathF.PI/6),MathF.Sin(step*MathF.PI/6));
             if(!WalkableSpots.Nearest(w.Walkability,t,out var q,26)||WalkableSpots.GroundLevel(w.Walkability,q) is not {} y||
                w.ActiveZones?.Contains(WorldLayout.ZoneOf(q.X,q.Y))!=true)continue;
             active++;
             if(PlacementRules.TownBlock(building,q,towns,owner)!=PlacementFailure.None)continue;
             allowed++;
             var at=new Vector3(q.X,y,q.Y);
             if(w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),q)<44*44))continue;
             if(c.PlaceSites(w,[new PlannedBuilding(definition,at,Quaternion.Identity)],complete:false)[0] is not {} site)continue;
             done=true;
             bool okay=!site.Complete&&site.Owner==w.Player.Faction&&site.Materials.Any(x=>x.Required>x.Delivered);
             log($"PLACEMENT_END ghost pass={okay} actualOwner={site.Owner} complete={site.Complete} materialRequired={site.Materials.Sum(x=>x.Required)} materialDelivered={site.Materials.Sum(x=>x.Delivered)} noEditor=True");
             return;
           }
          }
          if(w.Tick>=4200){done=true; log($"PLACEMENT_END legal active plot not obtained active={active} townRuleAllowed={allowed}");}
          return;
     }
     done=true;
     var center=new Vector2(-66800,18400); // previous failed QA plot only
     float[] radii=[30,75,130,190,270];
     var points=radii.SelectMany(r=>Enumerable.Range(0,12).Select(step=>center+r*new Vector2(MathF.Cos(step*MathF.PI/6),MathF.Sin(step*MathF.PI/6)))).ToArray();
     var failures=points.GroupBy(pt=>PlacementRules.TownBlock(building,pt,towns,owner)).Select(g=>g.Key+":"+g.Count());
     log($"PLACEMENT_TOWN_RULE priorPoints={points.Length} codeTally={string.Join(",",failures)} createsPlayerTown={building.CreatesPlayerTown}");
     var perimeter=new[]{480f,720f,1050f,1500f,2300f,3300f,4700f,6700f,9000f}.SelectMany(r=>Enumerable.Range(0,30)
             .Select(step=>center+r*new Vector2(MathF.Cos(step*MathF.PI/15),MathF.Sin(step*MathF.PI/15))))
         .Where(pt=>PlacementRules.TownBlock(building,pt,towns,owner)==PlacementFailure.None)
         .OrderBy(x=>Vector2.DistanceSquared(x,center)).Take(4).ToArray();
     foreach(var q in perimeter)log(FormattableString.Invariant($"PLACEMENT_CANDIDATE x={q.X:F2} z={q.Y:F2} nativeTownRuleAllows=True localTerrainNotYetChecked=True"));
     log($"PLACEMENT_END candidates={perimeter.Length} noBuildingsPlaced=True");
   }
 }
}
