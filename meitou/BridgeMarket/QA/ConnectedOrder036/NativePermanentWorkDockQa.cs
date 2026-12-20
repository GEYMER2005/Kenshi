using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Reflection;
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
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" && mode is ("npc_dock_processor"))
     c.AddSystem("bridge-a1-processor-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Mine="1-zone18.35-INGAME", Stone="1515-gamedata.base", Processor="1863-gamedata.base", Product="580-gamedata.base";
   CharacterId actor=CharacterId.None;
   string? site;
   long start, firstOperating, next, workTicks;
   bool done, correction;
   static readonly MethodInfo? NativeAt=typeof(ProductionSystem).GetMethod("AtSite",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(World),typeof(CharacterHot).MakeByRefType(),typeof(BuildSite),typeof(Machine)],null);
   static readonly MethodInfo? NativeGoal=typeof(ProductionSystem).GetMethod("GoalOf",BindingFlags.Instance|BindingFlags.NonPublic,null,[typeof(World),typeof(BuildSite),typeof(Machine),typeof(Vector3)],null);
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
       var here=new Vector2(b.Position.X,b.Position.Z);
       foreach(var dist in new[]{130f,180f,220f,280f})
       foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
       {
         if(site is not null)continue;
         if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
           WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
           w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<85*85))continue;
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
         log(FormattableString.Invariant($"A1_START mode={mode} tick={w.Tick} hours={w.GameHours:F5} site={site} actor={actor} player={worker.IsPlayer} faction={worker.Faction} owner={proc.Owner} seededFinished=True seededCrudeInput={expected} rate={input.Rate} machineRate={mach.Data.Rate} power={mach.Power} maxOps={mach.Data.MaxOperators} yield={mach.Yield} taskBefore={taskBefore} appointment={o} exactScopeOwner={proc.Owner==worker.Faction}"));
       }
       if(site is null)End("no walkable QA footprint");
       return;
     }
     if(site is null||w.Machines.Find(site) is not {Output:{} o2} m||
       !w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not {} a){End("no runtime actor or processor");return;}
     if(!correction&&w.Tick-start>=3100&&firstOperating==0)
     {
       correction=true;
       if(NativeAt is not {} atMethod||NativeGoal is not {} goalMethod||w.SystemOf<ProductionSystem>() is not {} native||w.Buildings.Find(site) is not {} found)
       {End("native reach instrumentation unsupported");return;}
       var current=w.Characters.Next[slot];
       bool Now(CharacterHot h)=>atMethod.Invoke(native,[w,h,found,m]) is true;
       var at=goalMethod.Invoke(native,[w,found,m,current.Position]);
       log($"A1_DOCK_OLD tick={w.Tick} pos={current.Position} goal={at} inNativeReach={Now(current)} usingRange={m.Data.UseRange} siteHeight={found.Position.Y} actualHeight={current.Position.Y} flags={current.Flags} pathFailed={a.PathFailed} workers={m.Operators}");
       var center=new Vector2(found.Position.X,found.Position.Z);
       var candidates=new System.Collections.Generic.List<Vector3>();
       foreach(float radius in new[]{18f,28f,39f,48f,58f,72f,89f})
       for(int n=0;n<16;n++)
       {
           float theta=n*MathF.PI/8;
           var wanted=center+new Vector2(MathF.Cos(theta)*radius,MathF.Sin(theta)*radius);
           if(!WalkableSpots.Nearest(w.Walkability,wanted,out var q,13)||
              WalkableSpots.GroundLevel(w.Walkability,q) is not {} y)continue;
           var point=new Vector3(q.X,y,q.Y);
           var probe=current;probe.Position=point;probe.Flags=0;
           if(Now(probe))candidates.Add(point);
       }
       if(candidates.Count==0){End("no standable point passes the real native reach predicate");return;}
       var dock=candidates.OrderBy(p=>Vector3.DistanceSquared(current.Position,p)).First();
       var order=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:dock);
       log($"A1_DOCK_MOVE tick={w.Tick} point={dock} testedNativeReach=True candidateCount={candidates.Count} native={order}; no direct machinery order or operating write");
     }
     bool work=a.Operating&&a.Running is {Row:TaskType.OperateMachinery,Site:var chosen}&&chosen==site&&a.Running?.Source.ToString()=="Job"&&m.Operators==1;
     if(work){++workTicks;if(firstOperating==0)firstOperating=w.Tick;}
     string name=a.Running?.Row.ToString()??"none";
     string sample=FormattableString.Invariant($"mode={mode} tick={w.Tick} hours={w.GameHours:F5} job={name} source={a.Running?.Source} jobSite={a.Running?.Site} asleep={Meitou.Simulation.Carrying.CarrySystem.Asleep(w.Characters,slot)} operateSite={a.OperateSite} ops={m.Operators} actual={a.Operating} gap={Vector3.Distance(w.Characters.Next[slot].Position,m.Position):F1} firstOperating={firstOperating} workTicks={workTicks} in={m.Inputs[0].Count} level={m.Inputs[0].Level} out={o2.Count} progress={o2.Progress}");
     if(o2.Count>0||mode=="npc_permanent_empty"&&w.Tick-start>=900||
        firstOperating==0&&w.Tick-start>=7400||w.Tick-start>=16200){End(sample);return;}
     if(name!=priorTask||w.Tick>=next){priorTask=name;next=w.Tick+600;log("A1_SAMPLE "+sample);}
   }
 }
}

