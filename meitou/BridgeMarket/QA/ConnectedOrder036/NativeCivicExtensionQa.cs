using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="five_native_template_extend")
       c.AddSystem("spec4-five-live-orders-preflight",_=>new Probe(c.Log,save),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save):ITickSystem
 {
   long start,next;
   int peakCases,peakCrew,readyChecks;
   long lastReadyAt;
   bool attempted;
   readonly List<int> born=new();
   bool done;
   public void SlowWorld(World w)
   {
     if(done||w.Tick<1500||w.Tick<next||w.Settings.Server is not null||w.Players.Seats.Count!=1||
       !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)||
       w.SystemOf<PopulationSystem>() is not {} pop||pop.Data is not {} p)return;
     var who=w.Players.Seats[0].Selection.FirstOrDefault();
     if(!w.Characters.TryResolveNext(who,out int observed))return;
     var position=w.Characters.Next[observed].Position;
     start=start==0?w.Tick:start;next=w.Tick+300;
     var live=w.Squads.All.Where(s=>s.Shop is not null&&w.Characters.IsAlive(s.Leader)&&w.Characters.TryResolveNext(s.Leader,out _))
         .Select(s=>(Squad:s,Pos:w.Characters.Next[s.Leader.Slot].Position))
         .Where(x=>Vector3.DistanceSquared(x.Pos,position)<1400*1400).ToArray();
     foreach(var group in live.GroupBy(x=>x.Squad.Faction))
     {
         var civic=w.Squads.All.Where(s=>s.Faction==group.Key&&s.Shop is null&&s.Ai?.Contract is null)
           .SelectMany(s=>s.Members).Distinct().Select(id=>(Id:id,Slot:w.Characters.TryResolveNext(id,out int k)?k:-1))
           .Where(x=>x.Slot>=0&&w.Characters.IsAlive(x.Id)&&w.Characters.Cold(x.Slot) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                       Medical:{Dead:false,Incapacitated:false},Inventory:{},Jobs.Count:0} c&&
                   c.Faction==group.Key&&c.OrderQueue.Count==0&&c.Running?.Row.ToString() is ("RelaxInTownPackage" or "Shopping" or "StayInHome")&&
                   !CarrySystem.Asleep(w.Characters,x.Slot)&&Vector3.DistanceSquared(w.Characters.Next[x.Slot].Position,position)<900*900).ToArray();
         foreach(var candidate in civic) {
            var owner=w.Squads.All.FirstOrDefault(x=>x.Members.Contains(candidate.Id));
            if(w.Characters.Cold(candidate.Slot) is not {} ch)continue;
            log($"C3_CIVIL_TEMPLATE tick={w.Tick} npc={candidate.Id} stable={ch.LastingId.Value} owner={p.FactionId(group.Key)} template={owner?.TemplateId} task={ch.Running?.Row}");
         }
         foreach(var merchant in group)
         {
            var shop=merchant.Squad.Shop!;
            var grids=shop.Containers.Select(k=>w.Fixtures.Find(k)?.Contents).ToArray();
            if(grids.Length==0||grids.Any(g=>g is null)||grids.Distinct(ReferenceEqualityComparer.Instance).Count()!=grids.Length)continue;
            var raw=grids.OfType<Inventory>().SelectMany(g=>g.Items).Where(i=>i.Mark==StolenMark.None&&PlainGoodsIdentity.Eligible(i))
                     .GroupBy(i=>i.Record).Select(g=>g.ToArray())
                     .Where(g=>g.Sum(i=>i.Quantity)>=2&&g.All(i=>PlainGoodsIdentity.CanCompare(i,g[0]))).ToArray();
            int terrain=0;
            var point=new Vector2(merchant.Pos.X,merchant.Pos.Z);
            var ground=new List<Vector2>();
            foreach(float r in new[]{90f,145f,210f,290f})
            for(int step=0;step<12;step++)
            {
               float a=step*MathF.PI/6;
               var q=point+new Vector2(MathF.Cos(a),MathF.Sin(a))*r;
               if(!WalkableSpots.Nearest(w.Walkability,q,out var near,14)||
                  WalkableSpots.GroundLevel(w.Walkability,near) is not {} y||MathF.Abs(y-merchant.Pos.Y)>20||
                  ground.Any(g=>Vector2.DistanceSquared(g,near)<39*39)||
                  w.Buildings.All.Any(b=>Vector2.DistanceSquared(new(b.Position.X,b.Position.Z),near)<37*37))continue;
               ground.Add(near);terrain++;
            }
            if(!attempted&&raw.Length>=5&&terrain>=5&&civic.Length is >=8 and <10) {
               var exemplar=civic.Select(x=>(candidate:x,native:w.Characters.Cold(x.Slot)))
                   .Where(x=>x.native?.Running?.Row.ToString()=="RelaxInTownPackage")
                   .Select(x=>w.Squads.All.SingleOrDefault(s=>s.Members.Contains(x.candidate.Id)))
                   .Where(s=>s is not null&&s.Town>=0&&s.Town==merchant.Squad.Town)
                   .GroupBy(s=>s!.TemplateId).Select(g=>g.First()!).OrderBy(s=>s.TemplateId,StringComparer.Ordinal).ToArray();
               if(exemplar.Length>0) {
                 attempted=true;
                 var need=Math.Min(2,10-civic.Length);
                 for(int j=0;j<need;j++) {
                    var q=ground[j];var src=exemplar[0];
                    int id=pop.SpawnPlatoon(w,src.Faction,src.TemplateId,src.Town,q,8,22,money:0,maxMembers:1);
                    log($"C3_EXTEND_BIRTH tick={w.Tick} result={id} nativeOwner={p.FactionId(src.Faction)} town={src.Town} reusedRelaxTemplate={src.TemplateId} qaBirth=True");
                    if(id>=0&&!born.Contains(id))born.Add(id);
                 }
               }
            }
            if(raw.Length>=5&&terrain>=5&&civic.Length>=10&&born.Count>0) {
               var eligible=civic.Select(x=>x.Id).ToHashSet();
               var observations=born.Select(id=>w.Platoons.Find(id)).Where(x=>x?.State==PlatoonState.Loaded)
                    .Select(x=>w.Squads.Find(x!.SquadId)).Where(x=>x is not null&&eligible.Contains(x.Leader)).Count();
               if(observations==born.Count&&lastReadyAt!=w.Tick){
                   lastReadyAt=w.Tick;readyChecks++;
                   log($"C3_EXTEND_READY tick={w.Tick} nativeWorkers={civic.Length} qaBornEligible={observations} plots={terrain} goods={raw.Length} activeOrders=0");
                   if(readyChecks>=2){
                       done=true;log($"C3_EXTEND_END pass=True readyCrew={civic.Length} qaSpawned={born.Count} nobodyForced=True activeOrders=0");return;
                   }
               }
            }
            int possible=Math.Min(Math.Min(raw.Length,civic.Length/2),terrain);
            peakCases=Math.Max(peakCases,possible);peakCrew=Math.Max(peakCrew,civic.Length);
            log($"C3_PREFLIGHT_REAL tick={w.Tick} seller={shop.Building} owner={p.FactionId(group.Key)} matchedRealCategories={raw.Length} freeExistingNpc={civic.Length} qaCandidateFootprints={terrain} prospectiveCases={possible} countDoesNotProveActive=True");
         }
       }
       if(w.Tick-start>=7800){done=true;log($"C3_EXTEND_END pass=False possibleSetupMax={peakCases} peakEligibleCrew={peakCrew} qaSpawned={born.Count} activeOrders=0");}
   }
 }
}