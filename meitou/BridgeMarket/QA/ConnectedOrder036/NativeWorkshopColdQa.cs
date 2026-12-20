using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var definition=Environment.GetEnvironmentVariable("LEB_PRODUCER_RECORD");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      !string.IsNullOrWhiteSpace(definition)&&Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("workshop_native" or "workshop_cold"))
       c.AddSystem("spec4-workshop-native-observation",_=>new Probe(c.Log,save,definition,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="workshop_cold"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string definition,bool cold):ITickSystem
 {
   bool done,take,moving,editorQueued,powerQueued;
   Vector3 editorPosition;
   long start,next,takeTick,bagBefore,lastSurvey;
   int outBefore;
   string? siteId;
   void End(string s){log("WORKSHOP_PROD_END "+s);done=true;}
   static long Count(Inventory g,string item)=>g.Items.Where(x=>x.Record==item).Sum(x=>(long)x.Quantity)+
     (g.Backpack?.Contents is {} worn?worn.Items.Where(x=>x.Record==item).Sum(x=>(long)x.Quantity):0);
   public void SlowWorld(World w)
   {
     if(done||w.Tick<(cold?240:600)||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     try { Run(w); }catch(Exception e){End($"type={e.GetType().Name} method={e.TargetSite?.Name}");}
   }
   void Run(World w)
   {
     if(w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<ConstructionSystem>() is not {} c||
        w.SystemOf<PopulationSystem>()?.Data is not {} pd){End("native systems absent");return;}
     if(p.Data(definition) is not {IsProducer:true,Farm:null,Craft:null,Output:{} expected} data||
        pd.Items.Info(expected.Item) is null||data.Inputs.Count!=0||!float.IsFinite(data.Rate)||data.Rate<=0)
        {End("data missing or outside this zero-rated-input control: "+definition);return;}
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||w.Characters.Cold(i) is not {IsPlayer:true,InCombat:false,Inventory:{} bag})return;
     var position=w.Characters.Next[i].Position;
     if(cold){
       var sites=w.Buildings.All.Where(s=>s.Record==definition&&s.Complete&&!s.Destroyed&&s.Owner==w.Player.Faction).Take(2).ToArray();
       if(sites.Length!=1){End("cold source site absent or ambiguous");return;}
       var id=sites[0].Id;
       if(w.Machines.Find(id) is not {Output:{} savedOutput}){End($"cold source machine unregistered site={id}; no hydration");return;}
       long units=Count(bag,expected.Item);
       End($"cold pass={units==4&&savedOutput.Count==0&&w.Player.Money==897} site={id} nativeOutput={savedOutput.Count} fractional={savedOutput.Progress:R} inventory={units} wallet={w.Player.Money}; observation only");
       return;
     }
     if(siteId is null){
       if(!editorQueued){
          if(w.Tick-lastSurvey<360)return;
          lastSurvey=w.Tick;
          var origin=new Vector2(position.X,position.Z);
          foreach(float radius in new[]{80f,125f,175f,230f,320f}){
            for(int step=0;step<12;step++){
               float angle=step*MathF.PI/6;
               var q=origin+new Vector2(MathF.Cos(angle)*radius,MathF.Sin(angle)*radius);
               if(!WalkableSpots.Nearest(w.Walkability,q,out var near,30)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
                  w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true||
                  w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<42*42))continue;
               editorPosition=new Vector3(near.X,y,near.Y);
               var plan=new PlannedBuilding(definition,editorPosition,Quaternion.Identity);
               w.Defer(new DebugPlacePlayerBuildings([plan]){Tick=w.Tick+1});
               editorQueued=true;
               log($"WORKSHOP_PROD_EDITOR_FIXTURE queued tick={w.Tick} pos={editorPosition} record={definition} ownership=player; EDITOR SETUP ONLY, no recipe-output writes");
               break;
            }
            if(editorQueued)break;
          }
          if(!editorQueued&&w.Tick>=2600)End("no verified empty navigable editor plot");
          return;
       }
       var match=w.Buildings.All.Where(x=>x.Record==definition&&x.Owner==w.Player.Faction&&x.Complete&&
                      Vector3.Distance(x.Position,editorPosition)<5).Take(2).ToArray();
       if(match.Length!=1){if(w.Tick-lastSurvey>150)End("native editor fixture absent or ambiguous");return;}
       siteId=match[0].Id;
       log($"WORKSHOP_PROD_EDITOR_SITE native={siteId} rate={data.Rate:R} unattended={data.Unattended} output={expected.Item}; no output seeded");
     }
     if(w.Buildings.Find(siteId) is not {Complete:true,Destroyed:false} site||site.Owner!=w.Player.Faction||
        site.Record!=definition||w.ActiveZones?.Contains(site.Zone)!=true){End("native placed site no longer matched");return;}
     if(w.Machines.Find(site.Id) is not {Output:{} o} machine){End("native machine/output not registered after legal placement");return;}
     if(start==0){
        if(o.Count!=0||!float.IsFinite(o.Progress)||o.Progress<0||o.Progress>0.01f){End($"prepared machine had unexpected initial contents/progress count={o.Count} progress={o.Progress}");return;}
        log($"WORKSHOP_PROD_FIRST tick={w.Tick} whole={o.Count} nativeFirstProgress={o.Progress:R}; no previous stock or injected output");
        start=w.Tick;
        if(!data.Unattended){
          var work=w.GiveOrder(actor,TaskType.OperateMachinery,site:site.Id);
          log($"WORKSHOP_PROD_OPERATE native={work}"); 
        }
     }
     if(w.Tick>=next){
        next=w.Tick+900;
        log($"WORKSHOP_PROD_STATE tick={w.Tick} output={o.Count} progress={o.Progress:R} activeOperator={machine.Operators} yield={machine.Yield:R} health={machine.Health:R} power={machine.Power:R} powerOn={machine.PowerOn} rain={machine.Rain:R} function={data.Function} demand={machine.Demand:R} granted={machine.Granted:R}");
     }
     if(!powerQueued&&w.Tick>=start+900&&machine.Power<0.01f){
       powerQueued=true;
       var generated=pd.Db.Records.Values.Where(r=>r.Type==Meitou.Data.Fcs.FcsRecordType.Building)
           .Select(r=>(r,desc:p.Data(r.StringId))).Where(x=>x.desc is {IsGenerator:true,IsWind:true,PowerOutput:>0})
           .OrderBy(x=>x.desc!.PowerOutput).ThenBy(x=>x.r.StringId,StringComparer.Ordinal).FirstOrDefault();
       if(generated.desc is null){End("native machine has no supply, no verified native wind generator definition");return;}
       var center=new Vector2(site.Position.X,site.Position.Z);
       bool placed=false;
       foreach(var (x,z) in new[]{(60f,25f),(-60f,25f),(60f,-25f),(-60f,-25f),(105f,0f),(0f,105f)}){
          var q=center+new Vector2(x,z);
          if(!WalkableSpots.Nearest(w.Walkability,q,out var spot,30)||WalkableSpots.GroundLevel(w.Walkability,spot) is not {} y||
            w.Buildings.All.Any(b=>Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),spot)<45*45))continue;
          var plan=new PlannedBuilding(generated.r.StringId,new Vector3(spot.X,y,spot.Y),Quaternion.Identity);
          w.Commands.Enqueue(new DebugPlacePlayerBuildings([plan]){Tick=w.Tick+1});
          log($"WORKSHOP_PROD_POWER_FIXTURE tick={w.Tick} placedNativeWindGenerator={generated.r.StringId} power={generated.desc.PowerOutput:R}; native network only, no power override");
          placed=true;break;
       }
       if(!placed){End("native machine unpowered and no safe plot for generator fixture");return;}
     }
     if(take){
       if(o.Count==outBefore-1&&Count(bag,expected.Item)==bagBefore+1){End($"pass=True item={expected.Item} machine={outBefore}->{o.Count} inventory={bagBefore}->{Count(bag,expected.Item)} nativeTake=True");return;}
       if(w.Tick>takeTick+180){End($"native withdrawal stalled at machine={o.Count} recipient={Count(bag,expected.Item)}");return;}
     }
     else if(o.Count>0){
       float gap=Vector3.Distance(position,site.Position);
       if(gap>55){
          if(!moving){
             moving=true;
             var q=new Vector2(site.Position.X+20,site.Position.Z+6);
             if(WalkableSpots.Nearest(w.Walkability,q,out var spot,22)&&WalkableSpots.GroundLevel(w.Walkability,spot) is {} y){
               var move=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:new Vector3(spot.X,y,spot.Y));
               log($"WORKSHOP_PROD_WALK tick={w.Tick} native={move} gap={gap:F1}");
             }
          }
          if(w.Tick-start>=15500)End($"native output witnessed but no nearby recipient: gap={gap:F1} count={o.Count}");
          return;
       }
       outBefore=o.Count;bagBefore=Count(bag,expected.Item);take=true;takeTick=w.Tick;
       w.Defer(new TakeFromMachine(actor,site.Id,Slot:-2,Count:1){Tick=w.Tick+1});
       log($"WORKSHOP_PROD_TAKE tick={w.Tick} gap={gap:F1} machine={outBefore} inventory={bagBefore}");
     }
     else if(w.Tick-start>=15000){End($"no actual output: count={o.Count}, progress={o.Progress:R}");}
   }
 }
}
