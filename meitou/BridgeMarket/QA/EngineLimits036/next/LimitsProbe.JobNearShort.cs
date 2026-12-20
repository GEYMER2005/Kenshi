using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      mode is "job_offer" or "job_empty" or "job_day" or "job_day_empty")
      c.AddSystem("civic-work-probe",_=>new Probe(c.Log,save,mode),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string mode):ITickSystem
 {
   const string Mine="1509-gamedata.base", Stone="1515-gamedata.base";
   const int Fee=20;
   long start, nextPrint;
   string? siteId;
   CharacterId candidate=CharacterId.None, sponsor=CharacterId.None;
   ulong sid, payerSid;
   long startEmployer,startWorker;
   int consecutive, maximumOperators, workingSamples;
   bool tested,done,clockPrepared;
   bool Day=>mode is "job_day" or "job_day_empty";
   bool Pay=>mode is "job_offer" or "job_day";
   void End(string s){log("QANEXT_JOB_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(Day&&!clockPrepared){var old=w.GameHours; w.GameHours=Math.Floor(old/24)*24+10; clockPrepared=true;log($"QANEXT_JOB_CLOCK prepOnly=true before={old} after={w.GameHours}");}
     if(!tested)
     {
       if(w.Tick<3000)return;
       var sites=w.Buildings.All.Where(s=>s.LevelPlacement is null && s.Record==Mine && s.Complete &&
         w.ActiveZones?.Contains(WorldLayout.ZoneOf(s.Position.X,s.Position.Z))==true).ToArray();
       if(sites.Length!=1){if(w.Tick>=4200)End($"need one loaded completed mine, found {sites.Length}");return;}
       var site=sites[0];
       if(w.SystemOf<ProductionSystem>()?.Ensure(w,site) is not {Data.Unattended:false,Output:{Count:0} output} mine ||
         output.Recipe.Item!=Stone || mine.Operators!=0){if(w.Tick>=4200)End("fixture must be fresh attended mine with zero output and zero operators");return;}
       var options=w.Squads.All.Where(s=>s.Shop is null).SelectMany(s=>s.Members.Where(w.Characters.IsAlive).Select(id=>(s,id)))
         .Select(x=>w.Characters.TryResolveNext(x.id,out var slot)&&w.Characters.Cold(slot) is {IsPlayer:false,InCombat:false} cold&&
           (site.Owner==w.Player.Faction||cold.Faction==site.Owner)
           ? (ok:true,x.s,x.id,Dist:Vector3.Distance(w.Characters.Next[slot].Position,site.Position))
           : (ok:false,x.s,x.id,Dist:float.MaxValue)).Where(x=>x.ok&&x.Dist<950).OrderBy(x=>x.Dist).ToArray();
       if(options.Length<2){if(w.Tick>=4200)End($"not enough loaded NPCs near the mine eligible={options.Length}");return;}
       foreach(var worker in options.OrderBy(x=>Day?0:x.s.Members.Count==1?0:1).ThenBy(x=>x.Dist))
       {
         var payers=options.Where(x=>x.s!=worker.s).OrderByDescending(x=>x.s.Money>=Fee).ToArray();
         if(payers.Length==0)continue;
         var employer=payers[0];
         if(worker.s.Money<0||worker.s.Money>int.MaxValue-Fee)continue;
         // Test-only opening balance, before t0. Do not label the grant as gameplay.
         if(!Pay)employer.s.Money=0;
         else if(employer.s.Money<Fee)employer.s.Money=100;
         if(employer.s.Money>int.MaxValue)continue;
         candidate=worker.id;sponsor=employer.id;
         sid=w.LastingIds.GetOrGive(candidate).Value; payerSid=w.LastingIds.GetOrGive(sponsor).Value;
         siteId=site.Id;start=w.Tick;tested=true;
         startEmployer=employer.s.Money;startWorker=worker.s.Money;
         string admission=employer.s.Money<Fee?"refused-funds":w.GiveOrder(candidate,TaskType.OperateMachinery,site:site.Id).ToString();
         log($"QANEXT_JOB_START mode={mode} tick={start} site={site.Id} townBuilt={site.TownBuilt} owner={site.Owner} playerFaction={w.Player.Faction} candidate={sid} sponsor={payerSid} distance={worker.Dist:F1} recipients={worker.s.Members.Count} purse={startEmployer}/{startWorker} nativeOrder={admission}");
         return;
       }
       if(w.Tick>=4200)End("no distinct acceptable native NPC purses");
       return;
     }
     if(siteId is null||w.Machines.Find(siteId) is not {Output:{} o} machine){End("lost machine");return;}
     if(!w.Characters.TryResolveNext(candidate,out var slot)||w.Characters.Cold(slot) is not {IsPlayer:false} npc||
         !w.Characters.TryResolveNext(sponsor,out var ps)||w.Characters.Cold(ps)?.IsPlayer!=false){End("lost live actor, not evidence of death");return;}
     var workerSquad=w.Squads.All.SingleOrDefault(x=>x.Members.Contains(candidate));
     var payerSquad=w.Squads.All.SingleOrDefault(x=>x.Members.Contains(sponsor));
     if(workerSquad is null||payerSquad is null||workerSquad==payerSquad||workerSquad.Money!=startWorker||payerSquad.Money!=startEmployer){End("purse ownership or balance changed outside probe, not settled");return;}
     var engaged=npc.Running is {Row:TaskType.OperateMachinery,Site:var ownSite}&&ownSite==siteId&&machine.Operators==1;
     if(engaged){++workingSamples;++consecutive;}else consecutive=0;
     maximumOperators=Math.Max(maximumOperators,machine.Operators);
     string sample=$"mode={mode} tick={w.Tick} hours={w.GameHours:F5} site={siteId} npc={sid} running={npc.Running?.Row} working={engaged} operators={machine.Operators} maxOps={maximumOperators} productiveSamples={workingSamples} dist={Vector3.Distance(w.Characters.Next[slot].Position,machine.Position):F1} output={o.Count} fraction={o.Progress} funds={payerSquad.Money}/{workerSquad.Money}";
     if(o.Count>0)
     {
       if(!Pay||o.Count!=1||consecutive<2||payerSquad.Money<Fee){End("unattributed/no-funds "+sample);return;}
       payerSquad.Money-=Fee;workerSquad.Money+=Fee;
       End($"one-payment from={startEmployer} to={payerSquad.Money} creditBefore={startWorker} creditAfter={workerSquad.Money} "+sample);return;
     }
     if(w.Tick-start>=4200){End(sample);return;}
     if(w.Tick>=nextPrint){nextPrint=w.Tick+600; log("QANEXT_JOB_SAMPLE "+sample);}
   }
 }
}
