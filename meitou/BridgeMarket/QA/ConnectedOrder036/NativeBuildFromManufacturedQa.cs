using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_build_from_manufactured")
       c.AddSystem("spec4-build-from-manufactured",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Product="580-gamedata.base";
   bool closed,workerOrdered;
   string? siteId;
   long started,priorScan,next;
   static long Count(Inventory g)=>g.All().Where(x=>x.Record==Product).Sum(x=>(long)x.Quantity);
   void End(string s){log("BUILD_FROM_REAL_END "+s);closed=true;}
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<ConstructionSystem>() is not {} c||w.SystemOf<PopulationSystem>()?.Data is not {} pd)
     {End("systems missing");return;}
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(actor,out var i)||actor.IsNone||
        w.Characters.Cold(i) is not {IsPlayer:true,InCombat:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag})return;
     if(w.Player.Money!=897){End("wallet changed in the test world");return;}
     var position=w.Characters.Next[i].Position;
     if(siteId is null){
       if(Count(bag)!=1){End("the exact cold witness did not have one manufactured item");return;}
       if(w.Tick-priorScan<300)return;priorScan=w.Tick;
       var catalog=pd.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
         .Select(r=>(r.StringId,Data:c.Data(r.StringId))).Where(x=>x.Data is {IsInteriorFurniture:false,IsNode:false} d&&
         d.Materials.Count==1&&d.Materials[0].Item==Product&&d.Materials[0].Required==1).Take(120).ToArray();
       string owner=pd.PlayerFaction>=0?pd.FactionRecord(pd.PlayerFaction).Id:"";
       if(catalog.Length==0||owner.Length==0){End("no native exterior construction accepts the exact single manufactured item");return;}
       var towns=w.Buildings.Towns.Select(x=>PlacementTown.Outpost(new Vector2(x.Position.X,x.Position.Z),x.Radius,x.Owner==w.Player.Faction))
          .Concat(pd.Sites.Select(s=>new PlacementTown(s.Town,new Vector2(s.Position.X,s.Position.Z)))).ToArray();
       var around=new Vector2(position.X,position.Z);
       foreach(float r in new[]{24f,35f,50f,80f,130f,195f}){
        for(int step=0;step<12;step++){
          var center=around+r*new Vector2(MathF.Cos(step*MathF.PI/6),MathF.Sin(step*MathF.PI/6));
          if(!WalkableSpots.Nearest(w.Walkability,center,out var pt,25)||WalkableSpots.GroundLevel(w.Walkability,pt) is not {} y||
             w.ActiveZones?.Contains(WorldLayout.ZoneOf(pt.X,pt.Y))!=true||
             w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),pt)<44*44))continue;
          foreach(var item in catalog){
             if(PlacementRules.TownBlock(item.Data!,pt,towns,owner)!=PlacementFailure.None)continue;
             var plan=new PlannedBuilding(item.StringId,new Vector3(pt.X,y,pt.Y),Quaternion.Identity);
             if(c.PlaceSites(w,[plan],complete:false)[0] is not {} built)continue;
             if(built.Complete||built.Owner!=w.Player.Faction||built.Materials.Length!=1||built.Materials[0].Required!=1||
                built.Materials[0].Delivered!=0||built.Materials[0].Item!=Product){End("unexpected native blueprint materials/owner");return;}
             siteId=built.Id;started=w.Tick;
             log($"BUILD_FROM_REAL_GHOST tick={w.Tick} native={built.Record} holder={built.Owner} delivered=0 required=1 complete=False noEditor=True");
             return;
          }
        }
       }
       if(w.Tick>=4200)End("native ordinary construction found no matching legal clear plot");
       return;
     }
     if(w.Buildings.Find(siteId) is not {Destroyed:false} site||site.Owner!=w.Player.Faction||site.Materials.Length!=1)
     {End("native site identity changed");return;}
     if(!workerOrdered){
       workerOrdered=true;
       var order=w.GiveOrder(actor,TaskType.Build,site:site.Id);
       log($"BUILD_FROM_REAL_WORK native={order}");
       if(!order.CanRun){End("native build order refused");return;}
     }
     if(w.Tick>=next){next=w.Tick+600; log($"BUILD_FROM_REAL_STATE tick={w.Tick} complete={site.Complete} delivered={site.Materials[0].Delivered} carrier={Count(bag)} progress={site.Progress:R}");}
     if(site.Complete&&site.Materials[0].Delivered==1&&Count(bag)==0){End($"pass=True actualNativeBuilding={site.Record} usedManufactured=1 siteDelivered=1 inventory=1->0 walletUnchanged=True noEditor=True");return;}
     if(w.Tick-started>=12500)End($"build did not finish in time, delivered={site.Materials[0].Delivered} inventory={Count(bag)} complete={site.Complete}");
   }
 }
}
