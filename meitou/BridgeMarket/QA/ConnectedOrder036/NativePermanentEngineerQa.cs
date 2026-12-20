using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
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
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("builder_job_control" or "builder_job_active"))
       c.AddSystem("spec4-builder-supply-probe",_=>new Probe(c.Log,save,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="builder_job_active"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool assign):ITickSystem
 {
   const string Mine="1-zone18.35-INGAME", Storage="5351-furniture_otto.mod", Mat="580-gamedata.base";
   CharacterId builder=CharacterId.None;
   string? depot;
   long start,next;
   string? prior;
   bool done,jobObserved,physicalPickup;
   static int Count(Inventory b)=>b.Items.Where(x=>x.Record==Mat).Sum(x=>x.Quantity)+(b.Backpack?.Contents?.Items.Where(x=>x.Record==Mat).Sum(x=>x.Quantity)??0);
   void End(string s){log("A3_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.Buildings.Find(Mine) is not {TownBuilt:true,TownSiteIndex:247,Owner:23,Record:"1509-gamedata.base"} b||
       b.Materials.Length!=1||b.Materials[0].Item!=Mat){End("no exact city project");return;}
     if(start==0)
     {
       if(w.Tick<3000)return;
       builder=w.LastingIds.Find(new(5287076364527075330UL));
       if(!w.Characters.TryResolveNext(builder,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:false,Faction:23,Inventory:{} bag}){if(w.Tick>=4200)End("missing same NPC");return;}
       if(b.Complete||b.Materials[0].Delivered!=2||b.Materials[0].Required!=3||Count(bag)!=1){End("source not exact carried-material fixture");return;}
       if(w.SystemOf<ConstructionSystem>() is not {} c||c.Data(Storage) is not {} k||
          w.SystemOf<PopulationSystem>()?.Data is not {LevelBuildingIds:{}} pd||
          w.SystemOf<ProductionSystem>() is not {} p){End("storage record unavailable");return;}
       var current=w.Characters.Next[slot].Position;
       var here=new Vector2(b.Position.X,b.Position.Z);
       foreach(var dist in new[]{125f,165f,205f})
       foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
       {
         if(depot is not null)continue;
         if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,14)||
           WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
           w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<85*85))continue;
         var bin=new BuildSite{Id=w.Buildings.NewId(WorldLayout.ZoneOf(near.X,near.Y),pd.LevelBuildingIds),
          Record=k.Id,Name=k.Name,Position=new(near.X,y,near.Y),Rotation=Quaternion.Identity,
          Owner=b.Owner,TownBuilt=true,TownSiteIndex=b.TownSiteIndex,Town=b.Town,InNoTown=b.InNoTown,ForeignTown=b.ForeignTown,
          LevelTown=b.LevelTown,Complete=true,Target=k.Target,Rate=k.Rate,Progress=k.Target,
          Materials=k.Materials.Select(m=>new MaterialSlot(m.Item,m.Required){Delivered=m.Required}).ToArray()};
         w.Buildings.Add(bin);
         if(p.Ensure(w,bin) is not {Data.IsStorage:true,Storage:{} inv} m||
            !m.Data.Accepts(Mat,FcsRecordType.Item)||Count(inv)!=0){End("prepared building is not eligible empty storage");return;}
         var invSource=bag.Items.Any(x=>x.Record==Mat)?bag:bag.Backpack?.Contents;
         var item=invSource?.Items.SingleOrDefault(x=>x.Record==Mat&&x.Quantity==1);
         if(item is null||invSource is null){End("nonexclusive actual material");return;}
         var moved=item.Copy();moved.Section="main";
         if(!inv.Copy().Add(moved.Copy())||!inv.Add(moved)){End("storage cannot stably fit");return;}
         invSource.Remove(item);
         if(Count(inv)!=1||Count(bag)!=0){End("post-preparation conservation failed");return;}
         depot=bin.Id;start=w.Tick;
         bool native=assign&&PermaJobs.Add(w.Characters.Cold(slot)!,TaskType.JobBuilder,PermaJob.Untargeted(TaskType.JobBuilder));
         if(assign&&!native){End("native declined appointment");return;}
         log(FormattableString.Invariant($"A3_START tick={w.Tick} hours={w.GameHours:F5} site={Mine} owner={b.Owner} depot={depot} exactExistingMaterial=True store=1 bag=0 siteMats=2/3 builderToStorage={Vector3.Distance(current,bin.Position):F1} nativeAppointment={native} control={!assign} sourceTown={bin.Town} projectTown={b.Town} existingTask={w.Characters.Cold(slot)?.Running?.Row}"));
       }
       if(depot is null)End("no scoped QA storage footprint");
       return;
     }
     if(depot is null||w.Machines.Find(depot)?.Storage is not {} box||
         !w.Characters.TryResolveNext(builder,out var idx)||w.Characters.Cold(idx) is not {Inventory:{} items} n){End("lost exact depot/builder");return;}
     int s=Count(box),i=Count(items);string phase=$"{n.Running?.Row}:{s}:{i}:{b.Materials[0].Delivered}";
     jobObserved|=n.Running?.Source.ToString()=="Job";
     physicalPickup|=s==0&&i==1&&b.Materials[0].Delivered==2;
     string sample=FormattableString.Invariant($"tick={w.Tick} owner={b.Owner} store={s} bag={i} siteMats={b.Materials[0].Delivered}/3 progress={b.Progress} done={b.Complete} nativeTask={n.Running?.Row} taskSource={n.Running?.Source} jobObserved={jobObserved} physicalPickup={physicalPickup} working={n.BuildSite}");
     if(b.Complete||w.Tick-start>=7200){End(sample);return;}
     if(phase!=prior||w.Tick>=next){prior=phase;next=w.Tick+600;log("A3_SAMPLE "+sample);}
   }
 }
}