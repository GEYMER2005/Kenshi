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
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
namespace LivingEconomyBridge.Qa;

public sealed class NativeOffscreenLoom052 : IMod
{
 public void Initialize(ModContext c)
 {
   if(!Scope.TryOpen(out string phase,out string save)) return;
   if(phase=="cold")
   {
      if(!Scope.TryId("LEB052_LOOM_FED",out string fed)||!Scope.TryId("LEB052_LOOM_EMPTY",out string blank)||fed==blank)return;
      c.AddSystem("leb052-offscreen-loom-cold",_=>new Cold(c.Log,save,fed,blank),SystemAnchor.End);
      return;
   }
   c.AddSystem("leb052-offscreen-loom-warm",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem, IWorldReady
 {
   const string Loom="62379-rebirth.mod";
   const string ExpectedOutput="584-gamedata.base", QaInput="1965-gamedata.base"; // Qualification targets only.
   string? fed, blank;
   Vector3 fAt,bAt;
   bool enabled;
   public void Ready(World w,bool fromSave) => enabled=!fromSave && string.IsNullOrEmpty(w.Start.SaveFolder) && !Directory.Exists(save);
   long start,step,next,farStart,firstOutput,lastPut;int stage; float fedAtFar;
   bool done;
   void End(string s){log("OFFAUTO052_END "+s);done=true;}
   static long Count(Inventory bag,string sku)=>bag.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity);
   public void SlowWorld(World w) {
      if(!enabled||done||w.Tick<700||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<PopulationSystem>()?.Data is not {} data)return;
      var who=w.Players.Seats[0].Selection.FirstOrDefault();
      if(!w.Characters.TryResolveNext(who,out int ix)||w.Characters.Cold(ix) is not {IsPlayer:true,Inventory:{} bag})return;
      var here=w.Characters.Next[ix].Position;
      if(start==0) {
          if(p.Data(Loom) is not {IsProducer:true,Unattended:true}){End("pass=False exact vanilla loom not eligible");return;}
          var gen=data.Db.Records.Values.Where(r=>r.Type==Meitou.Data.Fcs.FcsRecordType.Building)
                  .Select(r=>(r,desc:p.Data(r.StringId))).Where(x=>x.desc is {IsGenerator:true,IsWind:true,PowerOutput:>0})
                  .OrderByDescending(x=>x.desc!.PowerOutput).ThenBy(x=>x.r.StringId,StringComparer.Ordinal).FirstOrDefault();
          if(gen.desc is null||Count(bag,QaInput)!=0){End("pass=False candidate, power or clean input bag missing");return;}
          var empty=new System.Collections.Generic.List<Vector3>();
          var center=new Vector2(here.X,here.Z);
          foreach(float r in new[]{62f,97f,129f,158f,190f})
          for(int k=0;k<12&&empty.Count<3;k++){
             float a=k*MathF.PI/6;var v=center+r*new Vector2(MathF.Cos(a),MathF.Sin(a));
             if(!WalkableSpots.Nearest(w.Walkability,v,out var near,14)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
                w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true||WorldLayout.ZoneOf(near.X,near.Y)!=WorldLayout.ZoneOf(here.X,here.Z)||MathF.Abs(y-here.Y)>12||
                empty.Any(x=>Vector2.DistanceSquared(new(x.X,x.Z),near)<56*56)||
                w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<43*43))continue;
             empty.Add(new(near.X,y,near.Y));
          }
          if(empty.Count!=3){End("pass=False lacks three native plots");return;}
          fAt=empty[0];bAt=empty[1];
          w.Commands.Enqueue(new DebugPlacePlayerBuildings([new PlannedBuilding(Loom,fAt,Quaternion.Identity),
             new PlannedBuilding(Loom,bAt,Quaternion.Identity),new PlannedBuilding(gen.r.StringId,empty[2],Quaternion.Identity)]){Tick=w.Tick+1});
          start=step=w.Tick;return;
      }
      if(w.Tick-start>22000){End($"pass=False timeout stage={stage}");return;}

      if(fed is null||blank is null){
         var m=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Record==Loom&&s.Complete&&!s.Destroyed).ToArray();
         fed=m.SingleOrDefault(x=>Vector3.Distance(fAt,x.Position)<5)?.Id;
         blank=m.SingleOrDefault(x=>Vector3.Distance(bAt,x.Position)<5)?.Id;
         if(fed is null||blank is null){if(w.Tick-step>300)End("pass=False real structures not created");return;}
      }
      if(w.Buildings.Find(fed) is not {} site||w.Buildings.Find(blank) is not {} control||site.Zone!=control.Zone||
         site.Owner!=w.Player.Faction||control.Owner!=w.Player.Faction||
         w.Machines.Find(fed) is not {Data.Unattended:true,Output:{} output,Inputs.Length:1} machine||
         w.Machines.Find(blank) is not {Data.Unattended:true,Output:{} emptyOutput,Inputs.Length:1} blankMachine||
         output.Recipe.Item!=ExpectedOutput||emptyOutput.Recipe.Item!=ExpectedOutput||
         !machine.Inputs[0].Takes(QaInput)||!blankMachine.Inputs[0].Takes(QaInput)||
         machine.Operators!=0||blankMachine.Operators!=0||emptyOutput.Count!=0||
         blankMachine.Inputs[0].Count+blankMachine.Inputs[0].Level>0.0001f)
         {End("pass=False native matching bank, empty control or non-operator custody changed");return;}
      var raw=machine.Inputs[0].Count+machine.Inputs[0].Level;
      const int units=3;
      if(machine.Inputs[0].Rate!=units||blankMachine.Inputs[0].Rate!=units){End("pass=False vanilla loom input recipe differs");return;}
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
         if(raw<2.5f||raw>3.001f){End($"pass=False emptied bag without sufficient verified native machine input raw={raw:R}");return;}
         if(output.Count>0){End("pass=False recipe finished before departure");return;}
         stage=3;step=w.Tick;
         log(FormattableString.Invariant($"OFFAUTO052_READY site={site.Id} control={control.Id} definitions={Loom} physicalInput={raw:R} plannedUnits={units} targetOutput={output.Count} controlOutput={emptyOutput.Count} power={machine.Power:R} controlPower={blankMachine.Power:R} returnX={fAt.X:R} returnZ={fAt.Z:R} consumedFromRealBag=True stagedBagNotSupply=True"));
      }
      bool Far(BuildSite b)=>w.ActiveZones?.Contains(b.Zone)==false&&w.LoadedZones?.Contains(b.Zone)==false&&w.RequestedZones?.Contains(b.Zone)==false;
      bool far=Far(site)&&Far(control);
      if(farStart>0&&(!p.UnloadedProduction||machine.Power<=0||blankMachine.Power<=0)){End("pass=False unloaded production or power was lost");return;}
      if(!far) { if(farStart>0||w.Tick-step>3600)End("pass=False full native unload not maintained");return; }
      if(farStart==0) {
         if(!p.UnloadedProduction||machine.Power<=0||blankMachine.Power<=0){End("pass=False native unloaded production disabled or no power");return;}
         farStart=w.Tick;fedAtFar=raw;
         log(FormattableString.Invariant($"OFFAUTO052_FULLY_FAR tick={w.Tick} remaining={fedAtFar:R} planned={units} output={output.Count} active=False loaded=False requested=False"));
         if(output.Count!=0||fedAtFar<0.20f){End($"pass=False insufficient identifiable unspent input when first fully unloaded remaining={fedAtFar:R} output={output.Count}");return;}
      }
      if(output.Count>1||raw>fedAtFar+0.002f){End("pass=False unexpected additional stock");return;}
      if(output.Count==1&&firstOutput==0)firstOutput=w.Tick;
      if(firstOutput>0&&w.Tick-firstOutput>=3100) {
         End($"pass={raw<=0.03f} fed={fed} empty={blank} sku={ExpectedOutput} offscreenInput={fedAtFar:R}->{raw:R} fedOutput=1 emptyOutput=0 firstAfter={firstOutput-farStart} stoppedWithoutReplacement=True nativeOperators=0 zonesFullyUnloaded=True");return;
      }
      if(w.Tick>=next){next=w.Tick+600;log(FormattableString.Invariant($"OFFAUTO052_TICK far={w.Tick-farStart} input={raw:R} fedOut={output.Count} blankOut={emptyOutput.Count} power={machine.Power:R}"));}
   }
 }
}
