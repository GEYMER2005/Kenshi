using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.Save;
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
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" && mode is ("npc_flat_processor_full"))
     c.AddSystem("bridge-a1-processor-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Mine="1-zone18.35-INGAME", Stone="1515-gamedata.base", Processor="1863-gamedata.base", Product="580-gamedata.base";
   CharacterId actor=CharacterId.None;
   string? site;
   long start, firstOperating, next, workTicks;
   bool done;
   string? priorTask;
   void End(string s){log("A1_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.Buildings.Find(Mine) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Complete:true} b){End("no scoped mine");return;}
     if(start==0)
     {
       if(w.Tick<3000)return;
       bool control=false;
       actor=w.LastingIds.Find(new(control?5287076364527075332UL:5287076364527075330UL));
       if(!w.Characters.TryResolveNext(actor,out var ix)||w.Characters.Cold(ix) is not {InCombat:false} worker||worker.IsPlayer!=control||(!control&&worker.Faction!=23))
       {if(w.Tick>=4200)End("native actors not ready");return;}
       if(w.SystemOf<ConstructionSystem>() is not {} c||c.Data(Processor) is not {} k||
          w.SystemOf<PopulationSystem>()?.Data is not {LevelBuildingIds:{}} pd||
          w.SystemOf<ProductionSystem>() is not {} p){End("missing production types");return;}
       var startAt=w.Characters.Next[ix].Position;
       var here=new Vector2(startAt.X,startAt.Z);
       foreach(var dist in new[]{95f,135f,180f,220f,270f,325f,415f})
       foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY,new Vector2(.707f,.707f),new Vector2(-.707f,.707f),new Vector2(.707f,-.707f),new Vector2(-.707f,-.707f)})
       {
         if(site is not null)continue;
         if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
           WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
           MathF.Abs(y-startAt.Y)>8||
           w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<55*55))continue;
         bool approachFlat=true;
         for(int f=1;f<=8;f++){
           var between=Vector2.Lerp(here,near,f/8f);
           if(!w.Walkability.TryStand(between.X,between.Y,y,out float measured)||MathF.Abs(measured-y)>8){approachFlat=false;break;}
         }
         if(!approachFlat)continue;
         // Explicit QA fixture only: finished and empty processor, not autonomous construction.
         var proc=new BuildSite{Id=w.Buildings.NewId(WorldLayout.ZoneOf(near.X,near.Y),pd.LevelBuildingIds),
          Record=k.Id,Name=k.Name,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
          Owner=b.Owner,TownBuilt=true,TownSiteIndex=b.TownSiteIndex,Town=b.Town,InNoTown=b.InNoTown,ForeignTown=b.ForeignTown,
          LevelTown=b.LevelTown,Complete=true,Target=k.Target,Rate=k.Rate,Progress=k.Target,
          Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
         w.Buildings.Add(proc);
         if(p.Ensure(w,proc) is not {Data.Unattended:false,Output:{Count:0} output} mach||
           mach.Inputs.Length!=1||!mach.Inputs[0].Takes(Stone)||mach.Inputs[0].Count!=0||
           output.Recipe.Item!=Product){End("processor fixture did not match real recipe");return;}
         var input=mach.Inputs[0];
         var expected=mode=="npc_permanent_empty"?0:2;
         if(input.Recipe.Capacity!=20||input.Rate!=2||output.Recipe.Capacity!=10){End("unexpected raw recipe");return;}
         // Test-only initial recipe load. No direct stock or recipe writes after t0.
         input.Count=expected;
         site=proc.Id;start=w.Tick;
         var taskBefore=worker.Running?.Row;
         var o=PermaJobs.Add(worker,TaskType.OperateMachinery,new PermaJob(TaskType.OperateMachinery,site));
         if(!o){End("native job appointment rejected; not issuing a direct order");return;}
         log(FormattableString.Invariant($"A1_START mode={mode} tick={w.Tick} hours={w.GameHours:F5} site={site} actor={actor} player={worker.IsPlayer} faction={worker.Faction} owner={proc.Owner} seededFinished=True chosenSameNativeFloor=True seededCrudeInput={expected} rate={input.Rate} machineRate={mach.Data.Rate} power={mach.Power} maxOps={mach.Data.MaxOperators} yield={mach.Yield} taskBefore={taskBefore} appointment={o} exactScopeOwner={proc.Owner==worker.Faction}"));
       }
       if(site is null)End("no walkable QA footprint");
       return;
     }
     if(site is null||w.Machines.Find(site) is not {Output:{} o2} m||
       !w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not {} a){End("no runtime actor or processor");return;}
     bool work=a.Operating&&a.Running is {Row:TaskType.OperateMachinery,Site:var chosen}&&chosen==site&&a.Running?.Source.ToString()=="Job"&&m.Operators==1;
     if(work){++workTicks;if(firstOperating==0)firstOperating=w.Tick;}
     string name=a.Running?.Row.ToString()??"none";
     string sample=FormattableString.Invariant($"mode={mode} tick={w.Tick} hours={w.GameHours:F5} job={name} source={a.Running?.Source} jobSite={a.Running?.Site} asleep={Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,slot)} operateSite={a.OperateSite} ops={m.Operators} actual={a.Operating} gap={Vector3.Distance(w.Characters.Next[slot].Position,m.Position):F1} firstOperating={firstOperating} workTicks={workTicks} in={m.Inputs[0].Count} level={m.Inputs[0].Level} out={o2.Count} progress={o2.Progress}");
     if(o2.Count>0||mode=="npc_permanent_empty"&&w.Tick-start>=900||
        firstOperating==0&&w.Tick-start>=3600||w.Tick-start>=32500){End(sample);return;}
     if(name!=priorTask||w.Tick>=next){priorTask=name;next=w.Tick+600;log("A1_SAMPLE "+sample);}
   }
 }
}

