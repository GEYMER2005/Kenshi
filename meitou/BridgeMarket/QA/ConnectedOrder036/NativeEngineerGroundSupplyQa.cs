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
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("builder_ground_control" or "builder_ground_active"))
       c.AddSystem("spec4-builder-supply-probe",_=>new Probe(c.Log,save,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="builder_ground_active"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool assign):ITickSystem
 {
   const string Mine="1-zone18.35-INGAME", Storage="5351-furniture_otto.mod", Mat="580-gamedata.base";
   CharacterId builder=CharacterId.None;
   GroundItem? staged;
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
       var current=w.Characters.Next[slot].Position;
       var here=new Vector2(current.X,current.Z);
       var stack=bag.Items.Concat(bag.Backpack?.Contents?.Items??[]).SingleOrDefault(x=>x.Record==Mat&&x.Quantity==1);
       if(stack is null||stack.Mark!=StolenMark.None||w.GroundItems.All.Count>=w.GroundItems.Limit){End("no unique unmarked existing unit or ground at cap");return;}
       foreach(var dist in new[]{24f,35f,46f})
       foreach(var axis in new[]{Vector2.UnitX,Vector2.UnitY,-Vector2.UnitX,-Vector2.UnitY})
       {
         if(staged is not null)continue;
         if(!WalkableSpots.Nearest(w.Walkability,here+dist*axis,out var near,9)||
           WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(current.Y-y)>12||
           Vector2.DistanceSquared(here,near)<15*15||
           w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<27*27))continue;
         if(!bag.RemoveOne(stack)){End("source could not relinquish existing unit");return;}
         var point=MovementSystem.ItemApproach(w,new Vector3(near.X,y,near.Y));
         w.GroundItems.Drop(stack,point,0f);
         staged=w.GroundItems.All.SingleOrDefault(g=>ReferenceEquals(g.Item,stack));
         if(staged is null||Count(bag)!=0){End("ground handoff verification failed");return;}
         start=w.Tick;
         bool native=assign&&PermaJobs.Add(w.Characters.Cold(slot)!,TaskType.JobBuilder,PermaJob.Untargeted(TaskType.JobBuilder));
         if(assign&&!native){End("native declined appointment");return;}
         log(FormattableString.Invariant($"A3_START tick={w.Tick} hours={w.GameHours:F5} site={Mine} owner={b.Owner} exactExistingMaterial=True ground=1 bag=0 siteMats=2/3 builderToDrop={Vector3.Distance(current,point):F1} nativeAppointment={native} control={!assign}"));
       }
       if(staged is null)End("no flat reachable ground at measured radius");
       return;
     }
     if(staged is null||
         !w.Characters.TryResolveNext(builder,out var idx)||w.Characters.Cold(idx) is not {Inventory:{} items} n){End("lost exact depot/builder");return;}
     int s=w.GroundItems.All.Any(g=>g.Id==staged.Id)?1:0,i=Count(items);string phase=$"{n.Running?.Row}:{s}:{i}:{b.Materials[0].Delivered}";
     jobObserved|=n.Running?.Source.ToString()=="Job";
     physicalPickup|=s==0&&i==1&&b.Materials[0].Delivered==2;
     string sample=FormattableString.Invariant($"tick={w.Tick} owner={b.Owner} ground={s} bag={i} siteMats={b.Materials[0].Delivered}/3 progress={b.Progress} done={b.Complete} nativeTask={n.Running?.Row} taskSource={n.Running?.Source} jobObserved={jobObserved} physicalPickup={physicalPickup} working={n.BuildSite}");
     if(b.Complete||w.Tick-start>=7200){End(sample);return;}
     if(phase!=prior||w.Tick>=next){prior=phase;next=w.Tick+600;log("A3_SAMPLE "+sample);}
   }
 }
}