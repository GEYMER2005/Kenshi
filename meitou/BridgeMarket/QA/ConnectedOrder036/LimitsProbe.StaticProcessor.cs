using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="static_player")
       c.AddSystem("spec4-static-processor-probe",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   const string Rec="1863-gamedata.base", Stone="1515-gamedata.base";
   CharacterId actor=CharacterId.None;
   string? site,prior;
   long start,next,first,workTicks;
   bool done;
   void End(string s){log("A1_STATIC_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<600||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||w.SystemOf<ProductionSystem>() is not {} p)return;
     var options=pd.Sites.SelectMany(t=>t.Buildings.Where(bb=>bb.BuildingId==Rec).Select(bb=>(t,bb))).ToArray();
     if(start==0)
     {
       if(w.Tick<1800)return;
       var matches=options.Where(x=>w.ActiveZones?.Contains(x.bb.Zone)==true).ToArray();
       if(matches.Length==0){if(w.Tick>=4200)End("no native processor in loaded zones; available="+string.Join(",",options.Select(x=>x.t.Record.Name).Distinct().Take(8)));return;}
       actor=w.LastingIds.Find(new(5287076364527075332UL));
       if(!w.Characters.TryResolveNext(actor,out var ix)||w.Characters.Cold(ix) is not {IsPlayer:true,InCombat:false} a){if(w.Tick>=4200)End("controlled actor not ready");return;}
       var pos=w.Characters.Next[ix].Position;
       foreach(var (town,bb) in matches.OrderBy(x=>Vector3.DistanceSquared(x.bb.Position,pos)))
       {
         var owner=pd.FactionOfSite(town.Index);
         if(p.TownWork(w,bb.Key) is not {Output:{Count:0,Progress:0} o} machine||
             machine.Inputs.Length!=1||machine.Inputs[0].Count!=0||machine.Inputs[0].Level!=0||
             !machine.Inputs[0].Takes(Stone)||machine.Inputs[0].Rate!=2||machine.Operators!=0)continue;
         site=machine.Site;start=w.Tick;
         // Known independent QA control: prepare exactly two raw units before the measured order.
         machine.Inputs[0].Count=2;
         var order=w.GiveOrder(actor,TaskType.OperateMachinery,site:site);
         log(FormattableString.Invariant($"A1_STATIC_START tick={w.Tick} hours={w.GameHours:F5} site={site} town={town.Record.Name} owner={owner} actor={actor} faction={a.Faction} dist={Vector3.Distance(bb.Position,pos):F1} rate={machine.Data.Rate} maxOps={machine.Data.MaxOperators} power={machine.Power} initialInput=2 native={order}"));
         return;
       }
       if(w.Tick>=4200)End("no empty native device and measurable recipe; candidates="+matches.Length);
       return;
     }
     if(site is null||w.Machines.Find(site) is not {Output:{} o2} m||
         !w.Characters.TryResolveNext(actor,out var slot)||w.Characters.Cold(slot) is not {} ch){End("lost native actor/device");return;}
     bool work=ch.Operating&&ch.Running is {Row:TaskType.OperateMachinery,Site:var own}&&own==site;
     if(work){++workTicks;if(first==0)first=w.Tick;}
     string phase=ch.Running?.Row.ToString()??"none";
     string s=FormattableString.Invariant($"tick={w.Tick} hour={w.GameHours:F5} role={phase} jobSite={ch.Running?.Site} operateSite={ch.OperateSite} ops={m.Operators} atWork={ch.Operating} gap={Vector3.Distance(w.Characters.Next[slot].Position,m.Position):F1} firstOperating={first} workTicks={workTicks} in={m.Inputs[0].Count} level={m.Inputs[0].Level} out={o2.Count} progress={o2.Progress}");
     if(o2.Count>0||first==0&&w.Tick-start>=4800||w.Tick-start>=26400){End(s);return;}
     if(phase!=prior||w.Tick>=next){prior=phase;next=w.Tick+600;log("A1_STATIC_SAMPLE "+s);}
   }
 }
}
