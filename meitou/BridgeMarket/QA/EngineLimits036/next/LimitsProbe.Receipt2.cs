using System;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;

public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var parts=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")?.Split(':');
   if(save is not null && Path.IsPathFullyQualified(save) && Path.GetFileName(save)=="Bridge-QA-Limits" &&
      parts is ["job_receipt",var a,var b,var x,var y]&&ulong.TryParse(a,out var worker)&&ulong.TryParse(b,out var payer)&&
      long.TryParse(x,out var expectedPayer)&&long.TryParse(y,out var expectedWorker)&&worker!=payer&&worker!=0&&payer!=0)
      c.AddSystem("civic-receipt-cold-probe",_=>new Probe(c.Log,save,worker,payer,expectedPayer,expectedWorker),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,ulong worker,ulong payer,long expectedPayer,long expectedWorker):ITickSystem
 {
   bool done;
   long start;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     var wid=w.LastingIds.Find(new(worker));var pid=w.LastingIds.Find(new(payer));
     var workerSquad=wid.IsNone?null:w.Squads.All.SingleOrDefault(x=>x.Members.Contains(wid));
     var payerSquad=pid.IsNone?null:w.Squads.All.SingleOrDefault(x=>x.Members.Contains(pid));
     var m=w.Machines.Find("1-zone18.35-INGAME");
     if(workerSquad is null||payerSquad is null||workerSquad==payerSquad||
        !w.Characters.TryResolveNext(wid,out var slot)||w.Characters.Cold(slot) is not {} cold)
     {
       if(w.Tick<4200)return;
       log($"QANEXT_RECEIPT_END unresolved tick={w.Tick} workerLive={workerSquad is not null} payerLive={payerSquad is not null} machine={m is not null}");
       done=true;return;
     }
     var b=w.Buildings.Find("1-zone18.35-INGAME");
     var sample=$"tick={w.Tick} payer={payer}:{payerSquad.Money} worker={worker}:{workerSquad.Money} expected={expectedPayer}/{expectedWorker} balanceOk={payerSquad.Money==expectedPayer&&workerSquad.Money==expectedWorker} siteExists={b is not null} townOwner={b?.Owner} townComplete={b?.Complete} machine={m is not null} output={m?.Output?.Count} fractional={m?.Output?.Progress} task={cold.Running?.Row} working={cold.Operating} operators={m?.Operators}";
     if(start==0){start=w.Tick;log("QANEXT_RECEIPT_START "+sample);return;}
     if(w.Tick-start>=600){log("QANEXT_RECEIPT_END "+sample);done=true;}
   }
 }
}
