using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Simulation.Population;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE") is ("native_raw_chain" or "native_raw_resume"))
       c.AddSystem("spec4-native-raw-chain",_=>new Probe(c.Log,save,Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_raw_resume"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool resume):ITickSystem
 {
   const string Mine="1509-gamedata.base", Process="1863-gamedata.base", Raw="1515-gamedata.base", Output="580-gamedata.base";
   bool closed,fixtures,approachingMine;
   int stage, inputRequests;
   long start,phaseAt,next,initialWallet,initialFinished,lastPut;
   Vector3 mineAt,processAt;
   string? mineId, processId;
   static long Count(Inventory bag,string sku)=>bag.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity);
   static bool Near(Vector3 a,Vector3 b)=>Vector3.Distance(a,b)<=55;
   void Change(int x,long tick){stage=x;phaseAt=tick;}
   static Vector3? Dock(World w,Vector3 station,Vector3 current)
   {
      var center=new Vector2(station.X,station.Z);
      var choices=new System.Collections.Generic.List<Vector3>();
      foreach(float r in new[]{18f,28f,38f}){
         for(int step=0;step<10;step++){
            float a=step*MathF.PI/5;
            if(!WalkableSpots.Nearest(w.Walkability,center+new Vector2(MathF.Cos(a)*r,MathF.Sin(a)*r),out var q,14)||
               WalkableSpots.GroundLevel(w.Walkability,q) is not {} y)continue;
            var target=new Vector3(q.X,y,q.Y);
            if(Vector3.Distance(station,target)<=44)choices.Add(target);
         }
      }
      return choices.OrderBy(x=>Vector3.DistanceSquared(current,x)).Select(x=>(Vector3?)x).FirstOrDefault();
   }
   void End(string s){log("CHAIN_END "+s);closed=true;}
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     try { Run(w); }catch(Exception e){End($"type={e.GetType().Name} stage={stage} detail={e.Message}");}
   }
   void Run(World w)
   {
     if(w.SystemOf<ProductionSystem>() is not {} p){End("native production missing");return;}
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(actor,out var i)||actor.IsNone||
        w.Characters.Cold(i) is not {IsPlayer:true,InCombat:false,Medical:{Dead:false},Inventory:{} bag})return;
     var here=w.Characters.Next[i].Position;
     if(resume&&!fixtures){
       var plots=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Complete&&!s.Destroyed&&
         w.ActiveZones?.Contains(s.Zone)==true).ToArray();
       var m=plots.Where(s=>s.Record==Mine).Take(2).ToArray();
       var f=plots.Where(s=>s.Record==Process).Take(2).ToArray();
       if(m.Length!=1||f.Length!=1){if(w.Tick>3500)End("cannot uniquely resolve persisted mine/processor");return;}
       if(w.Machines.Find(m[0].Id) is not {Output:{Count:>=1 and <=2}} mineSaved||
          w.Machines.Find(f[0].Id) is not {Output:{Count:0,Progress:0}} processSaved||
          processSaved.Inputs.Length!=1||processSaved.Inputs[0].Count!=0||processSaved.Inputs[0].Level!=0||
          Count(bag,Raw)!=0||mineSaved.Output!.Recipe.Item!=Raw)
          {if(w.Tick>3500)End("native saved raw checkpoint missing or inconsistent");return;}
       mineId=m[0].Id;processId=f[0].Id;mineAt=m[0].Position;processAt=f[0].Position;fixtures=true;
       start=w.Tick;phaseAt=w.Tick;stage=1;initialWallet=w.Player.Money;initialFinished=Count(bag,Output);
       if(mineSaved.Output.Count<2&&w.Characters.Cold(i)?.OperateSite!=mineId)
         log($"CHAIN_RESUME_ORDER native={w.GiveOrder(actor,TaskType.OperateMachinery,site:mineId)}");
       log($"CHAIN_COLD_SOURCE tick={w.Tick} persistedOre={mineSaved.Output.Count} progress={mineSaved.Output.Progress:R} rawBag=0 processor=0; no fixture/output writes");
       return;
     }
     if(!fixtures){
       if(Count(bag,Raw)!=0){End("starter raw stock not empty; no seeding allowed");return;}
       if(w.SystemOf<PopulationSystem>()?.Data is not {} nativeData||p.Data(Mine) is not {Resource:>0} mineData)
       {End("native geological resource not discoverable");return;}
       var geology=new ResourceField(nativeData.Db,nativeData.Biomes,nativeData.ResourceNodes);
       var center=new Vector2(here.X,here.Z);
       var plans=new System.Collections.Generic.List<Vector3>(); 
       foreach(float radius in new[]{80f,125f,175f,230f,320f,450f,600f,820f,1050f})
       {
         for(int step=0;step<16;step++){
           float angle=step*MathF.PI/8;
           var q=center+new Vector2(MathF.Cos(angle)*radius,MathF.Sin(angle)*radius);
           if(!WalkableSpots.Nearest(w.Walkability,q,out var near,30)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
              w.ActiveZones?.Contains(WorldLayout.ZoneOf(near.X,near.Y))!=true||
              w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),near)<42*42))continue;
           plans.Add(new Vector3(near.X,y,near.Y));
         }
         if(plans.Any(x=>geology.Yield(mineData.Resource,x)>=0.25f)&&plans.Count>=4)break;
       }
       if(plans.Count<2){End("no two empty native fixture points");return;}
       var prospects=plans.Select(x=>(Point:x,Yield:geology.Yield(mineData.Resource,x)))
          .Where(x=>x.Yield>0.15f).OrderByDescending(x=>x.Yield).ThenBy(x=>Vector3.DistanceSquared(x.Point,here)).ToArray();
       if(prospects.Length==0){End($"native geology found no suitable nonzero deposit among {plans.Count} active fixture points");return;}
       bool havePair=false;
       foreach(var prospect in prospects){
          var candidates=plans.Where(x=>Vector3.Distance(x,prospect.Point) is >=75 and <=260).OrderBy(x=>Vector3.Distance(x,prospect.Point)).Take(1).ToArray();
          if(candidates.Length!=1)continue;
          mineAt=prospect.Point;processAt=candidates[0];havePair=true;
          log($"CHAIN_PROSPECT tick={w.Tick} resource={mineData.Resource} nativeYield={prospect.Yield:R} samples={plans.Count}");
          break;
       }
       if(!havePair){End("no nearby processor plot for any verified nonzero deposit");return;}
       initialWallet=w.Player.Money;initialFinished=Count(bag,Output);
       w.Commands.Enqueue(new DebugPlacePlayerBuildings([new PlannedBuilding(Mine,mineAt,Quaternion.Identity),new PlannedBuilding(Process,processAt,Quaternion.Identity)]){Tick=w.Tick+1});
       fixtures=true;start=w.Tick;
       log($"CHAIN_FIXTURE tick={w.Tick} editor-completed two empty player sites; no inputs or output written; separation={Vector3.Distance(mineAt,processAt):F1}");
       return;
     }
     if(w.Tick-start>=32000){End($"timeout stage={stage} rawCarrier={Count(bag,Raw)} finishedDelta={Count(bag,Output)-initialFinished}");return;}
     if(mineId is null||processId is null){
       var match=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Complete&&!s.Destroyed).ToArray();
       var m=match.Where(s=>s.Record==Mine&&Vector3.Distance(s.Position,mineAt)<5).Take(2).ToArray();
       var f=match.Where(s=>s.Record==Process&&Vector3.Distance(s.Position,processAt)<5).Take(2).ToArray();
       if(m.Length!=1||f.Length!=1){if(w.Tick-start>=180)End("native fixtures not uniquely ready");return;}
       mineId=m[0].Id;processId=f[0].Id;
     }
     if(w.Machines.Find(mineId) is not {Output:{} ore} mine||w.Machines.Find(processId) is not {Output:{} product} processor||
       processor.Inputs.Length!=1||processor.Inputs[0] is not {} input||!input.Takes(Raw)||
       ore.Recipe.Item!=Raw||product.Recipe.Item!=Output||Math.Abs(input.Rate-2)>0.001f||
       w.Player.Money!=initialWallet){End("actual recipe, owner or purse diverged");return;}
     float fed=input.Count+input.Level;
     if(w.Tick>=next){next=w.Tick+600;log($"CHAIN_STATE tick={w.Tick} stage={stage} ore={ore.Count}:{ore.Progress:R} rawBag={Count(bag,Raw)} in={fed:R} product={product.Count}:{product.Progress:R} role={w.Characters.Cold(i)?.Running?.Row}");}
     if(stage<3&&(fed!=0||product.Count!=0)){End("uncommanded processor input/output appeared");return;}
     switch(stage){
        case 0:
           if(mine.Yield<=0.15f){End($"registered mine failed prospective yield check: {mine.Yield:R}");return;}
           if(ore.Count!=0||Count(bag,Raw)!=0){End("mine or player already held raw stock");return;}
           var mineOrder=w.GiveOrder(actor,TaskType.OperateMachinery,site:mineId);
           log($"CHAIN_MINE_ORDER tick={w.Tick} native={mineOrder} yield={mine.Yield:R}");
           if(!mineOrder.CanRun){End("native mine order refused");return;}
           Change(1,w.Tick);return;
        case 1:
           if(ore.Count<2)return;
           if(!Near(here,mineAt)){
              if(!approachingMine){
                 approachingMine=true;phaseAt=w.Tick;
                 if(Dock(w,mineAt,here) is not {} dock){End("actual stone exists but no traversable mine dock");return;}
                 var walk=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:dock);
                 log($"CHAIN_MINE_DOCK native={walk} from={Vector3.Distance(here,mineAt):F1} target={Vector3.Distance(dock,mineAt):F1}");
              }
              if(w.Tick-phaseAt>4700)End("could not approach mined stock by native route");
              return;
           }
           if(ore.Count!=2||Count(bag,Raw)!=0){End("unexpected raw lot before withdrawal");return;}
           w.Defer(new TakeFromMachine(actor,mineId,Slot:-2,Count:2){Tick=w.Tick+1});
           Change(2,w.Tick);return;
        case 2:
           if(Count(bag,Raw)!=2||ore.Count!=0){if(w.Tick-phaseAt>180)End("native ore withdrawal did not reach actual inventory from machine");return;}
           log($"CHAIN_RAW_RECEIPT tick={w.Tick} ore=2->0 carrier=0->2");
           if(Dock(w,processAt,here) is not {} processDock){End("mined stone physically carried but no traversable processor dock");return;}
           var approach=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:processDock);
           if(!approach.CanRun){End("native approach to processor refused");return;}
           Change(3,w.Tick);return;
        case 3:
           if(!Near(here,processAt))return;
           if(Count(bag,Raw)==0&&fed==2){
              log($"CHAIN_INPUT_RECEIPT tick={w.Tick} carrier=2->0 nativeProcessor=0->2");
              var work=w.GiveOrder(actor,TaskType.OperateMachinery,site:processId);
              if(!work.CanRun){End("native processor work refused");return;}
              Change(4,w.Tick);return;
           }
           if(Count(bag,Raw)+fed!=2||product.Count!=0){End("unaccounted input during real handoff");return;}
           if(w.Tick-lastPut<6)return;
           if(inputRequests>=4){End("native machine rejected physical input repeatedly");return;}
           var existing=bag.All().FirstOrDefault(x=>x.Record==Raw);
           if(existing is null){End("missing raw item token");return;}
           var tok=new InventoryItemToken(-1,existing.Record,existing.Section,existing.X,existing.Y,existing.Quantity,existing.Quality);
           w.Defer(new PutInMachine(actor,tok,processId,0,Count:Math.Min(2,existing.Quantity)){Tick=w.Tick+1});
           inputRequests++;lastPut=w.Tick;return;
        case 4:
           if(fed>2||Count(bag,Raw)!=0){End("external material entered processor");return;}
           if(product.Count==0)return;
           if(product.Count!=1||fed>0.015f||!Near(here,processAt)){End($"unexpected mass balance or path in product count={product.Count} input={fed:R}");return;}
           w.Defer(new TakeFromMachine(actor,processId,Slot:-2,Count:1){Tick=w.Tick+1});
           Change(5,w.Tick);return;
        case 5:
           if(product.Count==0&&Count(bag,Output)==initialFinished+1){End($"pass=True minedAndCarried=2 processedInput={fed:R} nativeOutput=1->0 finishedBag={initialFinished}->{Count(bag,Output)} walletUnchanged=True");return;}
           if(w.Tick-phaseAt>180)End("real native product not physically withdrawn");return;
     }
   }
 }
}
