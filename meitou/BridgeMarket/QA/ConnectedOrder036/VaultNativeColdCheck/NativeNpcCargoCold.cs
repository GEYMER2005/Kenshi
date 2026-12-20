using System;
using System.IO;
using System.Linq;
using System.Numerics;
using LivingEconomyBridge.Meitou;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;

public sealed class NativeNpcCargoCold : IMod {
 public void Initialize(ModContext ctx){
   var p=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var m=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(p is not null&&Path.IsPathFullyQualified(p)&&Path.GetFileName(p)=="Bridge-QA-Limits"&&m is ("npc_cargo_write" or "npc_cargo_cold"))
     ctx.AddSystem("native-npc-cargo-cold",_=>new Check(ctx.Log,p,m),SystemAnchor.End);
 }
 sealed class Check(Action<string> log,string save,string mode):ITickSystem {
   const string Marker="bridge-qa-npc-escrow";
   const string Mark="0a4ebe1fc9c14c9a9fc0649451809c89";
   const string Item="1015-gamedata.base"; // Existing two-unit lot in this specific copied scenario.
   readonly int accountable=23; // Native Squin business's owner in this scenario, not a feature-wide restriction.
   bool done;
   void End(bool ok,string msg){if(done)return;done=true;log($"NPC_CARGO_END pass={ok} {msg}");}
   public void SlowWorld(World w) {
     if(done||w.Tick<500||w.Settings.Server is not null||w.Players.Seats.Count!=1||w.Start.SaveFolder!=save)return;
     var buyer=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(buyer,out var b)||w.Characters.Cold(b) is not {IsPlayer:true,Inventory:{} bag})return;
     int Count(Inventory g)=>g.Items.Where(x=>x.Record==Item).Sum(x=>x.Quantity);
     int Tagged(Inventory g)=>g.All().Where(x=>x.Record==Item&&x.TagOf(Marker)==Mark).Sum(x=>x.Quantity);
     if(mode=="npc_cargo_cold"){
       if(!ulong.TryParse(Environment.GetEnvironmentVariable("BRIDGE_QA_EXPECT_NATIVE_CUSTODIAN"),out ulong stable)||stable==0)
       {End(false,"stable custodian missing");return;}
       var id=w.LastingIds.Find(new(stable));
       if(id.IsNone||!w.Characters.TryResolveNext(id,out var k)||w.Characters.Cold(k) is not {IsPlayer:false,Inventory:{} contents} person)
       {if(w.Tick>3500)End(false,$"same custodian not active stable={stable}");return;}
       long unique=w.Squads.All.SelectMany(x=>x.Members).Append(buyer).Distinct().Count(y=>
          w.Characters.TryResolveNext(y,out var ix)&&w.Characters.Cold(ix)?.Inventory is {} i&&Tagged(i)>0);
       End(w.Characters.IsAlive(id)&&person.Faction==accountable&&person.LastingId.Value==stable&&Tagged(contents)==2&&unique==1&&Count(bag)==0&&w.Player.Money==95,
          $"stable={stable} tagQty={Tagged(contents)} duplicateHolders={unique-1} coldNative=True source={Count(bag)} cash={w.Player.Money} noHydration=True");
       return;
     }
     if(w.Player.Money!=95||Count(bag)!=2||Tagged(bag)!=0){End(false,"wrong existing QA starting bag/wallet");return;}
     var actual=bag.Items.Where(x=>x.Record==Item).ToArray();
     Vector3 buyerAt=w.Characters.Next[b].Position;
     var candidate=w.Squads.All.Where(x=>x.Faction==accountable&&x.Shop is null&&x.Ai?.Contract is null)
       .SelectMany(x=>x.Members).Distinct().Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out var n)?n:-1))
       .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is
          {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Jobs.Count:0,Medical:{Dead:false,Incapacitated:false},Inventory:{}} person&&
         person.OrderQueue.Count==0&&person.Carrying.IsNone&&person.CarriedBy.IsNone&&person.Faction==accountable&&
         !CarrySystem.Asleep(w.Characters,x.Slot)&&Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,buyerAt)<=75*75)
       .OrderBy(x=>Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,buyerAt)).Select(x=>(x.Id,x.Slot,Inv:w.Characters.Cold(x.Slot)!.Inventory!))
       .FirstOrDefault(x=>Tagged(x.Inv)==0&&CanCarry(x.Inv,actual));
     if(candidate.Inv is null){if(w.Tick>3500)End(false,"no awake native nontrade same-faction porter within physical contact");return;}
     ulong newStable=w.LastingIds.GetOrGive(candidate.Id).Value;
     int before=Count(candidate.Inv);
     foreach(var item in actual){
       var moved=item.Copy();
       moved.SetTag(Marker,Mark);
       if(!InventoryTransfer.TryInsertExact(candidate.Inv,moved,item.Quantity)){End(false,"native carry placement diverged");return;}
       bag.Remove(item);
     }
     End(newStable!=0&&Count(bag)==0&&Tagged(candidate.Inv)==2&&Count(candidate.Inv)==before+2&&w.Player.Money==95,
         $"stable={newStable} faction={accountable} tagQty={Tagged(candidate.Inv)} source={Count(bag)} cash={w.Player.Money} nativeExisting=True");
   }
   static bool CanCarry(Inventory to,ItemInstance[] items){
       var trial=to.Copy();
       foreach(var x in items){
           var tagged=x.Copy();tagged.SetTag(Marker,Mark);
           if(!InventoryTransfer.TryInsertExact(trial,tagged,x.Quantity))return false;
       }
       return true;
   }
 }
}
