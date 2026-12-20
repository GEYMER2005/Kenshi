using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.Gameplay.Construction;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using LivingEconomyBridge.ConnectedOrder;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_two_ingredient_craft")
       c.AddSystem("spec4-native-two-ingredient-craft",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):IItemCreatedObserver
 {
   const string ExpectedFixture="515-gamedata.base"; // Requested native medical product, not part of runtime recipe logic.
   string? site; EconomicDefinitions.Recipe? selected;
   Vector3 point;
   long start,step,next,initialOutput,initialMoney; int stage, crafted, operatorTicks;
   string[] ingredients=[]; int[] amounts=[],slots=[]; int[] given=[];
   bool closed; CharacterId watched=CharacterId.None;
   static long Count(Inventory bag,string sku)=>bag.All().Where(x=>x.Record==sku).Sum(x=>(long)x.Quantity);
   static float CountMachine(Machine m,int slot)=>m.Inputs[slot].Count+m.Inputs[slot].Level;
   void To(int n,long tick){stage=n;step=tick;}
   void End(string s){closed=true;log("CRAFT_END "+s);}
   bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&
     string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
   public void Created(World w,in ItemCreated native) {
      if(Scope(w)&&selected is {Output:{} id}&&native.Kind==ItemCreatedKind.Crafted&&native.Item.Record==id){crafted+=native.Item.Quantity;}
   }
   public void SlowWorld(World w) {
      if(closed||w.Tick<900||!Scope(w))return;
      try{Run(w);}catch(Exception e){End($"pass=False stage={stage} type={e.GetType().Name} error={e.Message}");}
   }
   void Run(World w) {
      if(w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<PopulationSystem>()?.Data is not {} data){End("pass=False no engine");return;}
      var actor=w.Players.Seats[0].Selection.FirstOrDefault();
      if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var ix)||w.Characters.Cold(ix) is not {IsPlayer:true,Inventory:{} bag})return;
      var here=w.Characters.Next[ix].Position;
      if(start==0) {
         var options=(EconomicDefinitions.Scan(w)?.Recipes??[]).Where(r=>r.Valid&&r.Kind=="craft"&&r.Output is not null&&
           r.Output!="580-gamedata.base"&&r.Inputs.Count==2&&r.Inputs.Select(x=>x.Item).Distinct().Count()==2&&
           r.Inputs.All(x=>x.Rate>0&&x.Rate<=6)).OrderByDescending(r=>r.Output==ExpectedFixture)
           .ThenBy(r=>r.NativeHours).ToArray();
         bool Unlocked(EconomicDefinitions.Recipe r)=>p.Data(r.Site)?.Craft is {} b&&b.Options.FirstOrDefault(o=>o.Key==r.NativeRecipe) is {} opt&&p.CanCraft(w,b,opt);
         log($"CRAFT_SCAN candidates={options.Length} expectedMedical={options.Count(x=>x.Output==ExpectedFixture)} unlocked={options.Count(Unlocked)}");
         selected=options.FirstOrDefault(Unlocked);
         if(selected is null){
           var research=ResearchData.LoadAll(data.Db);
           foreach(var r in options){
              var bench=p.Data(r.Site)?.Craft;
              var opt=bench?.Options.FirstOrDefault(o=>o.Key==r.NativeRecipe);
              if(bench is null||opt is null||opt.Model is not null||opt.Level>bench.TechLevel)continue;
              var init=research.FirstOrDefault(x=>x.EnableCrafts.Any(e=>e.Kind==opt.Kind&&e.Id==opt.Item&&e.Repetition==0));
              if(init is null||!w.Research.Complete(data.Db,init.Id)||!Unlocked(r))continue;
              log($"CRAFT_QA_RESEARCH scope=isolated selectedNativeResearch={init.Id} stillUsesNativeCraft=True");
              selected=r;break;
           }
         }
         if(selected?.Output is not {} output){End("pass=False medical 2-input candidate not visible or requires research");return;}
         var center=new Vector2(here.X,here.Z);
         bool found=false;
         foreach(var radius in new[]{90f,145f,190f,250f})
         for(int k=0;k<12&&!found;k++){
            float a=k*MathF.PI/6;var v=center+radius*new Vector2(MathF.Cos(a),MathF.Sin(a));
            if(!WalkableSpots.Nearest(w.Walkability,v,out var near,14)||WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||
               MathF.Abs(y-here.Y)>8||w.Buildings.All.Any(b=>Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),near)<42*42))continue;
            point=new(near.X,y,near.Y);found=true;
         }
         if(!found){End("pass=False no walkable bench site");return;}
         ingredients=selected.Inputs.Select(x=>x.Item).ToArray(); amounts=selected.Inputs.Select(x=>(int)Math.Ceiling(x.Rate)).ToArray();
         given=new int[amounts.Length];initialOutput=Count(bag,output);initialMoney=w.Player.Money;watched=actor;
         if(ingredients.Any(s=>Count(bag,s)!=0)){End("pass=False need clean ingredient starting bag");return;}
         var gridCenter=new Vector2(point.X,point.Z);
         var supply=data.Db.Records.Values.Where(r=>r.Type==Meitou.Data.Fcs.FcsRecordType.Building)
           .Select(r=>(r,desc:p.Data(r.StringId))).Where(x=>x.desc is {IsGenerator:true,IsWind:true,PowerOutput:>0})
           .OrderByDescending(x=>x.desc!.PowerOutput).ThenBy(x=>x.r.StringId,StringComparer.Ordinal).FirstOrDefault();
         Vector3? gen=null;
         foreach(var (dx,dz) in new[]{(60f,25f),(-60f,25f),(60f,-25f),(-60f,-25f),(105f,0f),(0f,105f),(0f,-110f)}) {
           if(!WalkableSpots.Nearest(w.Walkability,gridCenter+new Vector2(dx,dz),out var spot,30)||
             WalkableSpots.GroundLevel(w.Walkability,spot) is not {} y||
             Vector2.DistanceSquared(spot,gridCenter)<45*45||
             w.Buildings.All.Any(b=>Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),spot)<45*45))continue;
           gen=new(spot.X,y,spot.Y);break;
         }
         if(supply.desc is null||gen is not {} g){End("pass=False no native wind generator or walkable site");return;}
         w.Commands.Enqueue(new DebugPlacePlayerBuildings([new PlannedBuilding(selected.Site,point,Quaternion.Identity),
            new PlannedBuilding(supply.r.StringId,g,Quaternion.Identity)]){Tick=w.Tick+1});
         log($"CRAFT_NATIVE_POWER generator={supply.r.StringId} rated={supply.desc.PowerOutput:R} noPowerOverride=True");
         start=w.Tick;To(1,w.Tick);
         log($"CRAFT_FIXTURE recipe={selected.NativeRecipe} bench={selected.Site} input={string.Join(",",selected.Inputs.Select(x=>$"{x.Item}:{x.Rate}"))} output={output} hours={selected.NativeHours} QACompletedBench=True");
         return;
      }
      if(w.Tick-start>42500){End($"pass=False timeout stage={stage} ticks={w.Tick-start} operatorTicks={operatorTicks}");return;}
      if(selected?.Output is not {} sku||watched!=actor||w.Player.Money!=initialMoney){End("pass=False player identity or cash diverged");return;}
      if(site is null){
         var matches=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Record==selected.Site&&s.Complete&&!s.Destroyed&&Vector3.Distance(point,s.Position)<5).Take(2).ToArray();
         if(matches.Length!=1){if(w.Tick-step>240)End("pass=False QA bench not created");return;}
         site=matches[0].Id;
      }
      if(w.Machines.Find(site) is not {Craft:{} stat} machine){if(w.Tick-step>300)End("pass=False no native queue");return;}
      if(w.Tick>=next){next=w.Tick+900;log($"CRAFT_STATE tick={w.Tick} stage={stage} queue={stat.Queue.Count} progress={(stat.Queue.Count==0?0:stat.Queue[0].Progress):R} done={stat.Done.Count} ops={machine.Operators} input={string.Join(",",machine.Inputs.Select(x=>x.Count+x.Level))}");}
      switch(stage) {
         case 1:
            if(stat.Queue.Count!=0||stat.Done.Count!=0){End("pass=False nonempty original bench");return;}
            w.Defer(new QueueCraft(site,selected.NativeRecipe,1){Tick=w.Tick+1});
            To(2,w.Tick);return;
         case 2:
            if(stat.Queue.Count!=1){if(w.Tick-step>180)End("pass=False recipe rejected by actual owner research");return;}
            slots=ingredients.Select(k=>Array.FindIndex(machine.Inputs,i=>i.Takes(k)&&i.Rate>0)).ToArray();
            if(slots.Any(i=>i<0)||slots.Distinct().Count()!=2||slots.Select((v,k)=>Math.Abs(machine.Inputs[v].Rate-selected.Inputs[k].Rate)>0.001f).Any(v=>v)){
                End("pass=False native bound recipe not the discovered physical ingredients");return;
            }
            if(!w.GiveOrder(actor,TaskType.MoveCusOrdered,point:point).CanRun){End("pass=False could not approach");return;}
            To(3,w.Tick);return;
         case 3:
         case 5:
            if(Vector3.Distance(here,point)>56)return;
            int k=stage==3?0:1;
            if(given[k]==0) {
               // Only fixture ingredient; operating, consumption, output and withdrawal are native.
               var item=data.Items.Create(ingredients[k],amounts[k]);
               if(item is null||!bag.Add(item)){End("pass=False input lot did not fit");return;}
               var token=bag.All().First(x=>x.Record==ingredients[k]);
               w.Defer(new PutInMachine(actor,new InventoryItemToken(-1,token.Record,token.Section,token.X,token.Y,token.Quantity,token.Quality),
                 site,slots[k],Count:amounts[k]){Tick=w.Tick+1});
               given[k]=1;step=w.Tick;return;
            }
            if(Count(bag,ingredients[k])!=0||CountMachine(machine,slots[k])<=0) {
                if(w.Tick-step>180)End("pass=False physical input not received by native bench");return;
            }
            var order=w.GiveOrder(actor,TaskType.OperateMachinery,site:site);
            log($"CRAFT_OPERATOR_ORDER inputSlot={k} accepted={order.CanRun} result={order} stageInventory={string.Join(",",machine.Inputs.Select(x=>x.Count+x.Level))}");
            if(!order.CanRun&&k==1){End("pass=False full native operator task refused "+order);return;}
            To(k==0?4:6,w.Tick);return;
         case 4:
            if(stat.Done.Count!=0||crafted!=0||CountMachine(machine,slots[1])>0.0001f){End("pass=False output/bad input appeared in incomplete recipe");return;}
            if(machine.Operators>0)operatorTicks++;
            if(w.Tick-step<3900)return;
            
            log($"CRAFT_MISSING_CONTROL operatorTicks={operatorTicks} missing={ingredients[1]} actualDone=0 sourceBagAndBenchAudited=True");
            To(5,w.Tick);return;
         case 6:
            if(stat.Done.Count==0)return;
            var made=stat.Done.Select((x,i)=>(x,i)).Where(x=>x.x.Record==sku).ToArray();
            if(made.Length!=1||stat.Queue.Count!=0||slots.Select((slot,k)=>Math.Abs(CountMachine(machine,slot)-(amounts[k]-selected.Inputs[k].Rate))>0.025f).Any(x=>x)||Count(bag,sku)!=initialOutput||crafted!=1||
                Vector3.Distance(here,point)>56){End($"pass=False queue={stat.Queue.Count} output={stat.Done.Count} observedCrafted={crafted} nativeActorRange={Vector3.Distance(here,point):F1}");return;}
            w.Defer(new TakeFromMachine(actor,site,Slot:-2,Index:made[0].i,Count:1){Tick=w.Tick+1});
            To(7,w.Tick);return;
         case 7:
            if(stat.Done.Count==0&&Count(bag,sku)==initialOutput+1){End($"pass=True recipe={selected.NativeRecipe} output={sku} liveCrafted={crafted} normalRuntimeWithdrawal=True walletUnchanged=True exactMissingControl=True nativeActor={w.LastingIds.GetOrGive(actor).Value} bagBefore={initialOutput} bagAfter={Count(bag,sku)}");return;}
            if(w.Tick-step>180)End("pass=False output not physically withdrawn");return;
      }
   }
 }
}
