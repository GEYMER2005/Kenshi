using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using LivingEconomyBridge.Meitou;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class ScopedFoodSelectionQa : IMod {
 static readonly MethodInfo? Best=typeof(FeedSystem).GetMethod("Best",BindingFlags.NonPublic|BindingFlags.Static,
    null,[typeof(List<ItemInstance>),typeof(int),typeof(RaceData),typeof(bool)],null);
 static readonly MethodInfo? EatNow=typeof(FeedSystem).GetMethod("EatNow",BindingFlags.NonPublic|BindingFlags.Static,
    null,[typeof(World),typeof(int)],null);
 const string Namespace="bridge-qa-exact-food-custody";
 const string Label="69738fe2dcf64dbe92275d4a828cd241";
 static ItemInstance? protectedRef;
 static int actualFilterRuns;
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(p is null||!Path.IsPathFullyQualified(p)||Path.GetFileName(p)!="Bridge-QA-Limits"||
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="native_exact_food_selector")return;
   var pre=typeof(ScopedFoodSelectionQa).GetMethod(nameof(Filter),BindingFlags.NonPublic|BindingFlags.Static);
   if(Best?.ReturnType!=typeof(ItemInstance)||EatNow?.ReturnType!=typeof(void)||pre is null){
      ctx.LogError("FOOD_GUARD_END pass=False native selector or bite entry unavailable");return;
   }
   ctx.Harmony.Patch(Best,prefix:new HarmonyMethod(pre));
   ctx.AddSystem("test-exact-food-selection-only",_=>new Check(ctx.Log,p),SystemAnchor.End);
 }
 static void Filter(ref List<ItemInstance> __0){
   if(protectedRef is not {} wanted||wanted.TagOf(Namespace)!=Label||!__0.Any(x=>ReferenceEquals(x,wanted)))return;
   __0=__0.Where(x=>!ReferenceEquals(x,wanted)).ToList();
   actualFilterRuns++;
 }
 sealed class Check(Action<string> log,string save):ITickSystem {
   bool done;
   void End(bool ok,string details){done=true;protectedRef=null;log($"FOOD_GUARD_END pass={ok} {details}");}
   public void SlowWorld(World w){
     if(done||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save||
        w.SystemOf<PopulationSystem>()?.Data is not {} census)return;
     var shops=w.Squads.All.Where(x=>x.Shop?.Building=="18.35:17-rebirth-INGAME").Take(2).ToArray();
     if(shops is not [{Shop:{} market} shop]||!w.Characters.TryResolveNext(shop.Leader,out int leader))return;
     var products=market.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).Where(g=>g is not null).SelectMany(g=>g!.Items
        .Where(i=>i.ItemFunction==FeedSystem.FoodFunction&&i.Quantity==1&&i.Contents is null&&i.Mark==StolenMark.None&&i.Charges>0)
        .Select(i=>(Grid:g!,Native:i))).GroupBy(x=>x.Native.Record).Where(g=>g.Count()>=2)
        .Select(g=>g.Take(2).ToArray()).FirstOrDefault();
     if(products is null){if(w.Tick>3500)End(false,"physical same-SKU food selection QA setup unavailable");return;}
     var local=w.Characters.Next[leader].Position;
     var candidates=w.Squads.All.Where(x=>x.Faction==shop.Faction&&x.Shop is null&&x.Ai?.Contract is null).SelectMany(x=>x.Members).Distinct()
       .Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out var slot)?slot:-1))
       .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is
        {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false,HasStatsObject:true},Race:{IsRobot:false},Inventory:{} box} c&&
         c.OrderQueue.Count==0&&c.Mouth is null&&!box.All().Any(i=>i.ItemFunction is (FeedSystem.FoodFunction or FeedSystem.RawFoodFunction))&&
         Vector3.Distance(w.Characters.Next[x.Slot].Position,local)<180&&!CarrySystem.Asleep(w.Characters,x.Slot))
       .OrderBy(x=>Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,local)).ToArray();
     if(candidates.Length==0){if(w.Tick>3600)End(false,"no healthy existing nonplayer QA carrier near real food");return;}
     var actor=candidates[0];
     var p=w.Characters.Cold(actor.Slot)!;var inv=p.Inventory!;
     var trial=inv.Copy();
     if(!products.All(x=>InventoryTransfer.TryInsertExact(trial,x.Native,1))){
        End(false,"physical QA food bags could not hold both native items");return;}
     foreach(var q in products)
        if(!InventoryTransfer.TryMove(q.Grid,q.Native,inv,1)){End(false,"real food transfer from licensed QA shop refused");return;}
     var lot=inv.All().Where(x=>x.Record==products[0].Native.Record&&x.ItemFunction==FeedSystem.FoodFunction).ToArray();
     if(lot.Length!=2||Best is null||EatNow is null||p.Race is null||p.Medical is not {} med){
        End(false,$"two exact native food items unavailable after setup count={lot.Length}");return;}
     protectedRef=null;
     if(Best.Invoke(null,[lot.ToList(),FeedSystem.FoodFunction,null,false]) is not ItemInstance preferred||
        !lot.Any(x=>ReferenceEquals(x,preferred))){End(false,"native no-guard selection control failed");return;}
     var usual=lot.Single(x=>!ReferenceEquals(x,preferred));
     preferred.SetTag(Namespace,Label);
     int protectedUnits=preferred.Quantity;
     float protectedCharge=preferred.Charges, usualCharge=usual.Charges;
     protectedRef=preferred;
     bool onlyP=Best.Invoke(null,[new System.Collections.Generic.List<ItemInstance>{preferred},FeedSystem.FoodFunction,null,false]) is null;
     bool choosesU=ReferenceEquals(Best.Invoke(null,[lot.ToList(),FeedSystem.FoodFunction,null,false]),usual);
     med.Hunger=2.0f;med.Fed=0f; // explicit QA appetite setup; no production hunger changes.
     EatNow.Invoke(null,[w,actor.Slot]);
     bool regular=(!inv.All().Contains(usual)||usual.Charges<usualCharge)&&med.Fed>0;
     bool secured=inv.All().Contains(preferred)&&preferred.Quantity==protectedUnits&&preferred.Charges==protectedCharge;
     End(onlyP&&choosesU&&regular&&secured,
         $"nativeActor={actor.Id} realFood={preferred.Record} exactConsignmentUnchanged={secured} normalFoodDidGetEaten={regular} protectedOnlyDeclined={onlyP} selectorSeparation={choosesU} filterRuns={actualFilterRuns} QAAppetite=True notGlobal=True");
   }
 }
}
