using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode is ("tagged_food" or "tagged_nonfood"))
       c.AddSystem("spec4-tagged-stock-two-categories",_=>new Probe(c.Log,save,mode=="tagged_food"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool food):ITickSystem
 {
   const string Marker="bridge-spec4-tagged-qa";
   bool closed;
   Fixture? selected;
   ItemInstance? native;
   int stage;
   long start;
   string? tag,business;
   void End(string s){log("TAGGED_END "+s);closed=true;}
   static ItemInstance? In(Inventory bag,string label)
   {
     var direct=bag.Items.Where(x=>x.TagOf(Marker)==label);
     if(bag.Backpack?.Contents is {} worn)direct=direct.Concat(worn.Items.Where(x=>x.TagOf(Marker)==label));
     return direct.SingleOrDefault();
   }
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<900||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     try { Run(w); }catch(Exception e){End($"fail={e.GetType().Name} phase={stage}");}
   }
   void Run(World w)
   {
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||w.Characters.Cold(i) is not {IsPlayer:true,InCombat:false,Medical:{Dead:false},Inventory:{} bag})return;
     var position=w.Characters.Next[i].Position;
     if(selected is null){
       var counters=w.Squads.All.Where(x=>x.Shop is {Building:{Length:>0}}&&!x.Leader.IsNone&&w.Characters.TryResolveNext(x.Leader,out var t)&&
           w.Characters.Cold(t) is {IsPlayer:false,Medical:{Dead:false}}).ToArray();
       var candidates=counters.SelectMany(x=>x.Shop!.Containers.Select(id=>(shop:x.Shop!,fixture:w.Fixtures.Find(id))))
          .Where(x=>x.fixture?.Contents is not null&&Vector3.Distance(position,x.fixture.Position)<280)
          .OrderBy(x=>Vector3.Distance(position,x.fixture!.Position)).ToArray();
       foreach(var (shop,fixture) in candidates)
       {
          var f=fixture!;var grid=f.Contents!;
          var item=grid.Items.FirstOrDefault(x=>x.IsFood==food&&x.Quantity==1&&PlainGoodsIdentity.Eligible(x)&&
              x.TagOf(Marker)==""&&bag.HasRoomFor(x));
          if(item is null)continue;
          float d=Vector3.Distance(position,f.Position);
          if(d>45)
          {
            var xy=new Vector2(f.Position.X,f.Position.Z);
            if(!WalkableSpots.Nearest(w.Walkability,xy,out var near,24)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y)continue;
            var target=new Vector3(near.X,y,near.Y);
            if(Vector3.Distance(target,f.Position)>45)continue;
            var order=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:target);
            if(!order.CanRun)continue;
          }
          selected=f;native=item;business=shop.Building;
          tag=Guid.NewGuid().ToString("N");start=w.Tick;
          log($"TAGGED_SELECTED category={(food?"food":"nonfood")} record={item.Record} business={business} nativeDistance={d:F1} QA-no-sale");
          break;
       }
       if(selected is null){if(w.Tick>=4200)End("no eligible singleton in a live physical shelf with a reachable approach");return;}
     }
     if(selected.Contents is not {} contents||native is null||tag is null){End("invalid physical scope");return;}
     if(w.Tick-start>6500){End($"approach or return timed out in phase={stage}");return;}
     if(Vector3.Distance(position,selected.Position)>45)return;
     if(stage==0){
        if(!contents.Items.Any(x=>ReferenceEquals(x,native))||native.Quantity!=1||In(contents,tag) is not null||In(bag,tag) is not null)
        {End("native row disappeared or changed before actual physical approach");return;}
        native.SetTag(Marker,tag);
        var moved=ExactCargoTransfer.Try(contents,bag,Marker,tag,1);
        if(moved!=ExactCargoTransfer.Result.Moved){var old=In(contents,tag);old?.SetTag(Marker,"");End($"withdrawal refused {moved}");return;}
        if(In(contents,tag) is not null||In(bag,tag) is not {Quantity:1}){End("withdrawal witnesses inconsistent");return;}
        stage=1;
        log($"TAGGED_MOVED record={native.Record} source=0 carrier=1 nativeDistance={Vector3.Distance(position,selected.Position):F1} QA-no-sale");
        return;
     }
     var returned=ExactCargoTransfer.Try(bag,contents,Marker,tag,1);
     if(returned!=ExactCargoTransfer.Result.Moved||In(bag,tag) is not null||In(contents,tag) is not {Quantity:1} itemBack)
     {End($"return refused {returned}; nothing generated");return;}
     var id=itemBack.Record;itemBack.SetTag(Marker,"");
     End($"pass=True category={(food?"food":"nonfood")} record={id} business={business} physicalOut=1 physicalBack=1; not a purchase");
   }
 }
}
