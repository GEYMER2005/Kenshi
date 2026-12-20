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
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" && mode is "chain_feed" or "chain_empty")
     c.AddSystem("civic-one-input-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Mine="1-zone18.35-INGAME", Stone="1515-gamedata.base", Processor="1863-gamedata.base", Product="580-gamedata.base";
   CharacterId courier=CharacterId.None, worker=CharacterId.None;
   string? site;
   long start, movedAt, next;
   bool done, put, ordered;
   void End(string s){log("SURVEY_CHAIN_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.Buildings.Find(Mine) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Complete:true} b){End("no scoped mine");return;}
     if(start==0)
     {
       if(w.Tick<3000)return;
       courier=w.LastingIds.Find(new(5287076364527075332UL));worker=w.LastingIds.Find(new(5287076364527075330UL));
       if(!w.Characters.TryResolveNext(courier,out var own)||!w.Characters.TryResolveNext(worker,out var npc)||
          w.Characters.Cold(own) is not {IsPlayer:true,Inventory:{}}||
          w.Characters.Cold(npc) is not {IsPlayer:false,InCombat:false,Faction:23}){if(w.Tick>=4200)End("native actors not ready");return;}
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
          Owner=b.Owner,TownBuilt=true,TownSiteIndex=b.TownSiteIndex,Town=0,InNoTown=true,ForeignTown=Hand.NoTown,
          LevelTown=b.LevelTown,Complete=true,Target=k.Target,Rate=k.Rate,Progress=k.Target,
          Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
         w.Buildings.Add(proc);
         if(p.Ensure(w,proc) is not {Data.Unattended:false,Output:{Count:0} output} mach||
           mach.Inputs.Length!=1||!mach.Inputs[0].Takes(Stone)||mach.Inputs[0].Count!=0||
           output.Recipe.Item!=Product){End("processor fixture did not match real recipe");return;}
         site=proc.Id;start=w.Tick;
         var move=w.GiveOrder(courier,TaskType.MoveCusOrdered,point:proc.Position);
         log($"SURVEY_CHAIN_START mode={mode} tick={w.Tick} site={site} seededFinished=True input=0 output=0 owner={proc.Owner} move={move}");
       }
       if(site is null)End("no walkable QA footprint");
       return;
     }
     if(site is null||w.Machines.Find(site) is not {Output:{} o} machine||
       !w.Characters.TryResolveNext(courier,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:true,Inventory:{} bag}){End("no runtime courier or processor");return;}
     var inv=bag.All().Select((x,i)=>(x,i)).Where(x=>x.x.Record==Stone).ToArray();
     int count=inv.Sum(x=>x.x.Quantity);
     var gap=Vector3.Distance(w.Characters.Next[slot].Position,machine.Position);
     var input=machine.Inputs[0];
     if(!put&&gap<=58)
     {
       put=true;movedAt=w.Tick;
       if(count!=1||inv.Length!=1){End("native custody not exclusive");return;}
       if(mode=="chain_feed")
       {
          var (item,index)=inv[0];var tok=new InventoryItemToken(index,item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality);
          w.Defer(new PutInMachine(courier,tok,site,0,Count:1){Tick=w.Tick+1});
       }
       log($"SURVEY_CHAIN_TRANSIT mode={mode} tick={w.Tick} bag={count} gap={gap:F1} input={input.Count} out={o.Count}");
       return;
     }
     if(put&&!ordered)
     {
       if(mode=="chain_feed"&&(count!=0||input.Count!=1)){if(w.Tick-movedAt>=120)End($"mode={mode} input_not_received bag={count} in={input.Count} gap={gap:F1}");return;}
       ordered=true;
       var o2=w.GiveOrder(worker,TaskType.OperateMachinery,site:site);
       log($"SURVEY_CHAIN_RECEIPT mode={mode} tick={w.Tick} native={o2} bag={count} in={input.Count} level={input.Level} out={o.Count}");
     }
     if(w.Tick<next)return;next=w.Tick+600;
     var sample=FormattableString.Invariant($"mode={mode} tick={w.Tick} bag={count} in={input.Count} level={input.Level} out={o.Count} fraction={o.Progress} operators={machine.Operators} courierGap={gap:F1}");
     if(w.Tick-start>=3600||o.Count>0)End(sample);else if(ordered)log("SURVEY_CHAIN_SAMPLE "+sample);
   }
 }
}
