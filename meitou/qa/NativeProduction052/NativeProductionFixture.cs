using System;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class NativeProductionFixture : IMod
{
 public void Initialize(ModContext ctx)=>ctx.AddSystem("production-test-fixture", _=>new Fixture(ctx.Log), SystemAnchor.End);
 sealed class Fixture(Action<string> log) : ITickSystem
 {
   bool done;
   string? site;
   long next;
   CharacterId actor;
   public void SlowWorld(World w)
   {
     if(done && site is not null && w.Tick>=next &&
        w.Machines.Find(site) is {Output:{} o} machine &&
        w.Characters.TryResolveNext(actor,out var i) && w.Characters.Cold(i) is {} who){
        next=w.Tick+300;
        log(FormattableString.Invariant($"NATIVE-PROD-SAMPLE tick={w.Tick} in={machine.Inputs[0].Count} level={machine.Inputs[0].Level:F6} out={o.Count} progress={o.Progress:F6} operator={machine.Operators} active={who.Operating} job={who.Running?.Source}:{who.Running?.Row}:{who.Running?.Site}"));
     }
     if(done||w.Tick<2||w.Start.SaveFolder?.EndsWith("Bridge-QA-Visible-Haul-Ready", StringComparison.OrdinalIgnoreCase)!=true)return;
     var source=w.Buildings.Find("2-zone20.30-INGAME");
     if(source is null||w.SystemOf<ConstructionSystem>() is not {} c||c.Data("1863-gamedata.base") is not {} k||
          w.SystemOf<PopulationSystem>()?.Data is not {LevelBuildingIds:{}} pd||
          w.SystemOf<ProductionSystem>() is not {} p)return;
     var id=w.Squads.All.SelectMany(s=>s.Members).FirstOrDefault(ch=>w.Characters.TryResolveNext(ch,out var ix)&&w.Characters.Cold(ix) is {IsPlayer:true});
     if(!w.Characters.TryResolveNext(id,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true} a) return;
     log($"NATIVE-PROD-ACTOR {id} owner={a.Faction} jobs={a.Jobs.Count} queued={a.OrderQueue.Count} operating={a.Operating} running={a.Running?.Row}");
     var at=w.Characters.Next[slot].Position;
     var here=new Vector2(at.X,at.Z);
     foreach(var dist in new[]{125f,145f,165f,185f,220f})
     foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
     {
       if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
          WalkableSpots.GroundLevel(w.Walkability,near) is not {} y|| MathF.Abs(y-at.Y)>15||
          w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<85*85))continue;
       var proc=new BuildSite{Id=w.Buildings.NewId(WorldLayout.ZoneOf(near.X,near.Y),pd.LevelBuildingIds),
        Record=k.Id,Name=k.Name,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
        Owner=a.Faction,TownBuilt=true,TownSiteIndex=source.TownSiteIndex,Town=0,InNoTown=true,ForeignTown=Hand.NoTown,
        LevelTown=source.LevelTown,Complete=true,Target=k.Target,Rate=k.Rate,Progress=k.Target,
        Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
       w.Buildings.Add(proc);done=true;site=proc.Id;actor=id;
       if(p.Ensure(w,proc) is not {Data.Unattended:false,Output:{Count:0} output} mach||
          mach.Inputs.Length!=1||!mach.Inputs[0].Takes("1515-gamedata.base")||mach.Inputs[0].Count!=0||
          output.Recipe.Item!="580-gamedata.base"){log("NATIVE-PROD-FIXTURE unexpected recipe");return;}
       // Test-only initial known raw stock. This fixture never issues a job or writes progress or output.
       mach.Inputs[0].Count=2;
       var move=w.GiveOrder(id,TaskType.MoveCusOrdered,point:at);
       log($"NATIVE-PROD-PREP idle arrival requested: {move}");
       log($"NATIVE-PROD-READY {proc.Id} {a.Faction} raw=2 out=0 power={mach.Power}");
       return;
     }
   }
 }
}
