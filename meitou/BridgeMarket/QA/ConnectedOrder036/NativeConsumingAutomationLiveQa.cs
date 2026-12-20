using System;
using System.IO;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_consuming_automation_live")
       c.AddSystem("spec4-native-consuming-automation-live",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string ExpectedOutput="584-gamedata.base", QaInput="1965-gamedata.base"; // Qualification targets only.
   string? fed, blank;
   Vector3 fAt,bAt;
   EconomicDefinitions.Recipe? recipe;
   long start,step,next,farStart,firstOutput,lastPut;int stage; float fedAtFar;
   bool done;
   void End(string s){log("OFFAUTO_END "+s);done=true;}
   static long Count(Inventory bag,string sku)=>bag.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity);
   public void SlowWorld(World w) {
      if(done||w.Tick<700||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
         w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<PopulationSystem>()?.Data is not {} data)return;
      var who=w.Players.Seats[0].Selection.FirstOrDefault();
      if(!w.Characters.TryResolveNext(who,out int ix)||w.Characters.Cold(ix) is not {IsPlayer:true,Inventory:{} bag})return;
      var here=w.Characters.Next[ix].Position;
      if(start==0) {
          recipe=EconomicDefinitions.Scan(w)?.Recipes.Where(r=>r.Valid&&r.Kind=="producer"&&r.Lane==EconomicDefinitions.WorkLane.Unattended&&
               r.Output==ExpectedOutput&&r.Inputs.Count==1&&r.Inputs[0].Item==QaInput&&r.Inputs[0].Rate>=1&&
               r.Inputs[0].Rate<=8&&r.Inputs[0].Rate==Math.Truncate(r.Inputs[0].Rate)).FirstOrDefault();
          var gen=data.Db.Records.Values.Where(r=>r.Type==Meitou.Data.Fcs.FcsRecordType.Building)
                  .Select(r=>(r,desc:p.Data(r.StringId))).Where(x=>x.desc is {IsGenerator:true,IsWind:true,PowerOutput:>0})
                  .OrderByDescending(x=>x.desc!.PowerOutput).ThenBy(x=>x.r.StringId,StringComparer.Ordinal).FirstOrDefault();
          if(recipe is null||gen.desc is null||Count(bag,QaInput)!=0){End("pass=False candidate, power or clean input bag missing");return;}
          var empty=new System.Collections.Generic.List<Vector3>();
          var center=new Vector2(here.X,here.Z);
          foreach(float r in new[]{62f,97f,129f,158f,190f})
          for(int k=0;k<12&&empty.Count<3;k++){
             float a=k*MathF.PI/6;var v=center+r*new Vector2(MathF.Cos(a),MathF.Sin(a));
             if(!WalkableSpots.Nearest(w.Walkability,v,out var near,14)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
                w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true||MathF.Abs(y-here.Y)>12||
                empty.Any(x=>Vector2.DistanceSquared(new(x.X,x.Z),near)<56*56)||
                w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<43*43))continue;
             empty.Add(new(near.X,y,near.Y));
          }
          if(empty.Count!=3){End("pass=False lacks three native plots");return;}
          fAt=empty[0];bAt=empty[1];
          w.Commands.Enqueue(new DebugPlacePlayerBuildings([new PlannedBuilding(recipe.Site,fAt,Quaternion.Identity),
             new PlannedBuilding(recipe.Site,bAt,Quaternion.Identity),new PlannedBuilding(gen.r.StringId,empty[2],Quaternion.Identity)]){Tick=w.Tick+1});
          start=step=w.Tick;return;
      }
      if(w.Tick-start>22000){End($"pass=False timeout stage={stage}");return;}
      if(recipe is not {} chosen){End("pass=False lost recipe witness");return;}
      if(fed is null||blank is null){
         var m=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Record==chosen.Site&&s.Complete&&!s.Destroyed).ToArray();
         fed=m.SingleOrDefault(x=>Vector3.Distance(fAt,x.Position)<5)?.Id;
         blank=m.SingleOrDefault(x=>Vector3.Distance(bAt,x.Position)<5)?.Id;
         if(fed is null||blank is null){if(w.Tick-step>300)End("pass=False real structures not created");return;}
      }
      if(w.Buildings.Find(fed) is not {} site||w.Buildings.Find(blank) is not {} control||
         w.Machines.Find(fed) is not {Data.Unattended:true,Output:{} output,Inputs.Length:1} machine||
         w.Machines.Find(blank) is not {Data.Unattended:true,Output:{} emptyOutput,Inputs.Length:1} blankMachine||
         output.Recipe.Item!=ExpectedOutput||emptyOutput.Recipe.Item!=ExpectedOutput||
         !machine.Inputs[0].Takes(QaInput)||!blankMachine.Inputs[0].Takes(QaInput)||
         machine.Operators!=0||blankMachine.Operators!=0||emptyOutput.Count!=0||
         blankMachine.Inputs[0].Count+blankMachine.Inputs[0].Level>0.0001f)
         {End("pass=False native matching bank, empty control or non-operator custody changed");return;}
      var raw=machine.Inputs[0].Count+machine.Inputs[0].Level;
      int units=(int)chosen.Inputs[0].Rate;
      if(stage==0) {
         if(output.Count!=0||raw!=0){End("pass=False prepared machines not empty");return;}
         if(!w.GiveOrder(who,TaskType.MoveCusOrdered,point:fAt).CanRun){End("pass=False observer cannot move to machine for native load");return;}
         stage=1;step=w.Tick;return;
      }
      if(stage==1) {
         if(w.Tick-step>1600){End("pass=False no access to producer");return;}
         if(Vector3.Distance(here,fAt)>55)return;
         var load=data.Items.Create(QaInput,units);
         if(load is null||!bag.Add(load)||Count(bag,QaInput)!=units){End("pass=False physical input fixture refused");return;}
         stage=2;step=w.Tick;return;
      }
      if(stage==2) {
         if(bag.All().FirstOrDefault(x=>x.Record==QaInput) is {} item) {
             if(w.Tick-step>240){End("pass=False native physical inputs did not all transfer");return;}
             if(w.Tick-lastPut>=8){
                lastPut=w.Tick;
                w.Defer(new PutInMachine(who,new InventoryItemToken(-1,item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality),fed,0,Count:Math.Min(units,item.Quantity)){Tick=w.Tick+1});
             }
             return;
         }
         if(raw<=0){End("pass=False emptied bag without verified native machine input");return;}
         if(output.Count>0){End("pass=False recipe finished before departure");return;}
         stage=3;step=w.Tick;
         log($"OFFAUTO_READY site={site.Id} control={control.Id} definitions={chosen.Site} physicalInput={raw:R} plannedUnits={units} targetOutput={output.Count} controlOutput={emptyOutput.Count} power={machine.Power:R} consumedFromRealBag=True");
      }
      bool Far(BuildSite b)=>w.ActiveZones?.Contains(b.Zone)==false&&w.LoadedZones?.Contains(b.Zone)==false&&w.RequestedZones?.Contains(b.Zone)==false;
      bool far=Far(site)&&Far(control);
      if(!far) { if(farStart>0||w.Tick-step>3600)End("pass=False full native unload not maintained");return; }
      if(farStart==0) {
         farStart=w.Tick;fedAtFar=raw;
         log($"OFFAUTO_FULLY_FAR tick={w.Tick} remaining={fedAtFar:R} planned={units} output={output.Count}");
         if(output.Count!=0||fedAtFar<0.20f){End($"pass=False insufficient identifiable unspent input when first fully unloaded remaining={fedAtFar:R} output={output.Count}");return;}
      }
      if(output.Count>1||raw>fedAtFar+0.002f){End("pass=False unexpected additional stock");return;}
      if(output.Count==1&&firstOutput==0)firstOutput=w.Tick;
      if(firstOutput>0&&w.Tick-firstOutput>=3100) {
         End($"pass={raw<=0.03f} sku={ExpectedOutput} offscreenInput={fedAtFar:R}->{raw:R} fedOutput=1 emptyOutput=0 firstAfter={firstOutput-farStart} stoppedWithoutReplacement=True nativeOperators=0 zonesFullyUnloaded=True");return;
      }
      if(w.Tick>=next){next=w.Tick+600;log($"OFFAUTO_TICK far={w.Tick-farStart} input={raw:R} fedOut={output.Count} blankOut={emptyOutput.Count} power={machine.Power:R}");}
   }
 }
}
