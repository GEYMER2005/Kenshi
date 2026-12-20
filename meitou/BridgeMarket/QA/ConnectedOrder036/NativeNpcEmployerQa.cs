using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode is ("npc_contract_probe" or "npc_contract_cold"))
       c.AddSystem("spec4-npc-employer-probe",_=>new Probe(c.Log,save,mode=="npc_contract_cold"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool cold):ITickSystem,IModSaveData
 {
   const string NativeBodyguard="5090-gamedata.base";
   sealed record Receipt(ulong Employer,ulong Worker,long EmployerCats,long WorkerCats);
   Receipt? claim;
   bool closed;
   long wroteAt;
   public void Read(Stream input)
   {try{claim=System.Text.Json.JsonSerializer.Deserialize<Receipt>(input);}catch(System.Text.Json.JsonException){claim=null;}}
   public void Write(Stream output)=>System.Text.Json.JsonSerializer.Serialize(output,claim);
   void End(string s){log("NPC_CONTRACT_END "+s);closed=true;}
   static bool Candidate(World w,Squad s)
   {
      return !s.Leader.IsNone&&w.Characters.TryResolveNext(s.Leader,out var i)&&
         w.Characters.Cold(i) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,Medical:{Dead:false,Incapacitated:false}};
   }
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<1200||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||pd.Ai.Package(NativeBodyguard) is null){End("native contract package not resolved");return;}
     if(claim is {} a){
       var e=w.LastingIds.Find(new(a.Employer));var h=w.LastingIds.Find(new(a.Worker));
       var active=w.Squads.All.Where(x=>Candidate(w,x)).ToArray();
       var employer=active.SingleOrDefault(x=>x.Leader==e);var worker=active.SingleOrDefault(x=>x.Leader==h);
       if(employer is null||worker is null){if(w.Tick>3500)End("native actor unavailable; no reassignment");return;}
       var board=worker.Ai;
       bool correct=board?.Contract?.Id==NativeBodyguard&&board.MissionTarget==e;
       bool unchanged=employer.Money==a.EmployerCats&&worker.Money==a.WorkerCats;
       if(correct||cold||w.Tick-wroteAt>=780)
           End($"pass={correct&&unchanged} cold={cold} nativePackage={board?.Contract?.Id} nativeTargetMatches={board?.MissionTarget==e} employerNpc=True workerNpc=True payerBeforeAfter={a.EmployerCats}/{employer.Money} workerBeforeAfter={a.WorkerCats}/{worker.Money}; behavior only, not a payment or hire decision");
       return;
     }
     if(cold){End("no persisted scoped probe receipt");return;}
     var buyer=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(buyer,out var at))return;
     var here=w.Characters.Next[at].Position;
     var eligible=w.Squads.All.Where(x=>Candidate(w,x)&&Vector3.Distance(here,w.Characters.Next[x.Leader.Slot].Position)<850).ToArray();
     var boss=eligible.Where(x=>x.Shop is not null).OrderBy(x=>Vector3.Distance(here,w.Characters.Next[x.Leader.Slot].Position)).FirstOrDefault();
     if(boss is null){if(w.Tick>3000)End("no safe local NPC employer in the test scope");return;}
     var hand=eligible.Where(x=>x.Id!=boss.Id&&x.Faction==boss.Faction&&x.Shop is null&&x.Ai is {Contract:null}&&x.Members.Count<=3&&
         w.Characters.Cold(x.Leader.Slot)?.Running?.Row.ToString() is ("RelaxInTownPackage" or "StayInHome" or "Shopping"))
       .OrderBy(x=>Vector3.Distance(w.Characters.Next[boss.Leader.Slot].Position,w.Characters.Next[x.Leader.Slot].Position)).FirstOrDefault();
     if(hand is null){if(w.Tick>3500)End("no safe unrelated live leisure role in scope");return;}
     ulong eId=w.LastingIds.GetOrGive(boss.Leader).Value,hId=w.LastingIds.GetOrGive(hand.Leader).Value;
     if(eId==0||hId==0||eId==hId){End("stable identity missing");return;}
     claim=new(eId,hId,boss.Money,hand.Money);wroteAt=w.Tick;
     w.Commands.Enqueue(new StartContract(hand.Id,NativeBodyguard,3,boss.Leader){Tick=w.Tick+1});
     log($"NPC_CONTRACT_REQUEST tick={w.Tick} npcEmployer={eId} npcWorker={hId} durationHours=3 purpose=contract-engine-control");
   }
 }
}
