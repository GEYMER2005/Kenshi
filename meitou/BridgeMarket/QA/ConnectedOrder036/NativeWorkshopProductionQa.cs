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
      !string.IsNullOrWhiteSpace(definition)&&Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="workshop_native")
       c.AddSystem("spec4-workshop-native-observation",_=>new Probe(c.Log,save,definition),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string definition):ITickSystem
 {
   bool done,ordered,take;
   long start,next,takeTick,bagBefore;
   int outBefore;
   string? siteId;
   void End(string s){log("WORKSHOP_PROD_END "+s);done=true;}
   static long Count(Inventory g,string item)=>g.Items.Where(x=>x.Record==item).Sum(x=>(long)x.Quantity)+
     (g.Backpack?.Contents is {} worn?worn.Items.Where(x=>x.Record==item).Sum(x=>(long)x.Quantity):0);
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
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
     if(siteId is null){
       if(!ordered){
         ordered=true;
         foreach(var (x,z) in new[]{(16f,18f),(-16f,18f),(16f,-18f),(-16f,-18f),(45f,18f),(-45f,18f)}){
           var target=new Vector2(position.X+x,position.Z+z);
           if(!WalkableSpots.Nearest(w.Walkability,target,out var near,14)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y)continue;
           if(w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true)continue;
           var plot=new Vector3(near.X,y,near.Y);
           var plan=new PlannedBuilding(definition,plot,Quaternion.Identity);
           if(c.PlaceSites(w,[plan],complete:true)[0] is not {} prepared)continue;
           siteId=prepared.Id;
           log($"WORKSHOP_PROD_FIXTURE complete={prepared.Complete} owner={prepared.Owner} definition={definition} nativeSkill={data.Stat} rate={data.Rate:R} unattended={data.Unattended} output={expected.Item}; no output seeded");
           break;
         }
       }
       if(siteId is null){End("no native legal placement on QA plot");return;}
     }
     if(w.Buildings.Find(siteId) is not {Complete:true,Destroyed:false} site||site.Owner!=w.Player.Faction||
        site.Record!=definition||w.ActiveZones?.Contains(site.Zone)!=true){End("native placed site no longer matched");return;}
     if(w.Machines.Find(site.Id) is not {Output:{} o} machine){End("native machine/output not registered after legal placement");return;}
     if(start==0){
        if(o.Count!=0||o.Progress!=0){End($"fixture not virgin count={o.Count} progress={o.Progress}");return;}
        start=w.Tick;
        if(!data.Unattended){
          var work=w.GiveOrder(actor,TaskType.OperateMachinery,site:site.Id);
          log($"WORKSHOP_PROD_OPERATE native={work}"); 
        }
     }
     if(w.Tick>=next){next=w.Tick+900;log($"WORKSHOP_PROD_STATE tick={w.Tick} output={o.Count} progress={o.Progress:R} activeOperator={machine.Operators} actorRole={w.Characters.Cold(i)?.Running?.Row}");}
     if(take){
       if(o.Count==outBefore-1&&Count(bag,expected.Item)==bagBefore+1){End($"pass=True item={expected.Item} machine={outBefore}->{o.Count} inventory={bagBefore}->{Count(bag,expected.Item)} nativeTake=True");return;}
       if(w.Tick>takeTick+180){End($"native withdrawal stalled at machine={o.Count} recipient={Count(bag,expected.Item)}");return;}
     }
     else if(o.Count>0){
       float gap=Vector3.Distance(position,site.Position);
       if(gap>55){End($"native output witnessed but actor too far to withdraw: gap={gap:F1} count={o.Count}");return;}
       outBefore=o.Count;bagBefore=Count(bag,expected.Item);take=true;takeTick=w.Tick;
       w.Defer(new TakeFromMachine(actor,site.Id,Slot:-2,Count:1){Tick=w.Tick+1});
       log($"WORKSHOP_PROD_TAKE tick={w.Tick} gap={gap:F1} machine={outBefore} inventory={bagBefore}");
     }
     else if(w.Tick-start>=15000){End($"no actual output: count={o.Count}, progress={o.Progress:R}");}
   }
 }
}
