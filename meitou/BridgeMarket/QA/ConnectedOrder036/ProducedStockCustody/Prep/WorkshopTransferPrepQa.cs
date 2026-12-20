using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

public sealed class WorkshopTransferPrepQa : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="workshop_transfer_prep"&&
      save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits")
       c.AddSystem("workshop-transfer-fixture-prep",_=>new Probe(save,c.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,Action<string> log):ITickSystem
 {
   const string Source="3-zone18.35-INGAME", SourceRecord="65084-Moisture Farming.mod", Product="1914-gamedata.base";
   bool requestedOff,placed,done;
   string? depotRecord, stagingDepot;
   long nextWalk,lastStash;
   long initialBag=-1;
   Vector3 plot;
   void End(bool ok,string s){done=true;log($"WORKSHOP_PREP_END pass={ok} {s}");}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<80||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.Tick>3500){End(false,"fixture timed out; no stock injected");return;}
     if(w.Buildings.Find(Source) is not {Complete:true,Destroyed:false} producer||
        producer.Record!=SourceRecord||producer.Owner!=w.Player.Faction||
        w.Machines.Find(Source) is not {Craft:null,Data.Unattended:true,Output:{} output} machine||
        output.Recipe.Item!=Product)return;
     if(output.Count!=1){End(false,$"exact saved source must have one unit, got {output.Count}");return;}
     if(machine.PowerOn){
        if(!requestedOff){requestedOff=true;w.Defer(new SetMachinePower(Source,PowerOn:false){Tick=w.Tick+1});}
        return;
     }
     if(w.ActiveZones?.Contains(producer.Zone)!=true)return;
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||
        w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag} cold||cold.LastingId.Value==0)return;
     var units=bag.All().Where(x=>x.Record==Product).Sum(x=>(long)x.Quantity);
     if(initialBag<0)initialBag=units;
     if(w.SystemOf<ConstructionSystem>() is not {} construction||w.SystemOf<PopulationSystem>()?.Data is not {} pop||
        w.SystemOf<ProductionSystem>() is not {} ps)return;
     if(!placed){
       var d=pop.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
         .Select(r=>ps.Data(r.StringId)).FirstOrDefault(x=>x is {IsStorage:true}&&x.TakesByHand(Product,FcsRecordType.Item));
       if(d is null){End(false,"no compatible receiving building record");return;}
       depotRecord=d.Id;
       var origin=new Vector2(producer.Position.X,producer.Position.Z);
       foreach(float radius in new[]{66f,95f,130f,195f}){
        for(int k=0;k<8;k++){
          var center=origin+radius*new Vector2(MathF.Cos(k*MathF.PI/4),MathF.Sin(k*MathF.PI/4));
          if(!WalkableSpots.Nearest(w.Walkability,center,out var pt,25)||WalkableSpots.GroundLevel(w.Walkability,pt) is not {} y||
             w.ActiveZones?.Contains(WorldLayout.ZoneOf(pt.X,pt.Y))!=true||
             w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),pt)<44*44))continue;
          plot=new Vector3(pt.X,y,pt.Y);
          var plan=new PlannedBuilding(depotRecord,plot,Quaternion.Identity);
          var native=construction.PlaceSites(w,[plan],complete:true)[0];
          if(native is null)w.Commands.Enqueue(new DebugPlacePlayerBuildings([plan]){Tick=w.Tick+1});
          placed=true;
          log($"WORKSHOP_PREP_PLACED fixtureOnly=True nativePlacement={native is not null} noStockSeed=True");
          return;
        }
       }
       return;
     }
     var sites=w.Buildings.All.Where(s=>s.Record==depotRecord&&s.Complete&&!s.Destroyed&&s.Owner==w.Player.Faction&&
                                Vector3.Distance(s.Position,plot)<5).Take(2).ToArray();
     if(sites is not [var site]||w.Machines.Find(site.Id) is not {Data.IsStorage:true,ShopStock:false,Storage:{} store} depot)return;
     if(site.Id==stagingDepot||!depot.Data.TakesByHand(Product,FcsRecordType.Item)){End(false,"new player depot was not separate or compatible");return;}
     if(initialBag>0&&stagingDepot is null){
        long staged=store.All().Where(x=>x.Record==Product).Sum(x=>(long)x.Quantity);
        if(staged+units!=initialBag||store.All().Any(x=>x.Record!=Product)){End(false,"fixture preload staging did not conserve physical stock");return;}
        if(units==0){
           stagingDepot=site.Id;placed=false;nextWalk=0;
           log($"WORKSHOP_PREP_BASELINE_STASH conserved={staged} separateDepot={stagingDepot} fixtureOnly=True");return;
        }
        var at=w.Characters.Next[i].Position;
        if(Vector3.Distance(at,site.Position)>42||MathF.Abs(at.Y-site.Position.Y)>16||
           !string.Equals(w.Walkability.InteriorNear(at,8),w.Walkability.InteriorNear(site.Position,8),StringComparison.Ordinal)){
           if(w.Tick>=nextWalk&&cold.OrderQueue.Count==0&&w.Walkability.FloorNear(site.Position.X,site.Position.Z,site.Position.Y,18) is {} floor){
              nextWalk=w.Tick+300;
              w.GiveOrder(actor,Meitou.Data.Gameplay.Ai.TaskType.MoveCusOrdered,point:floor);
           }
           return;
        }
        if(w.Tick-lastStash<120)return;
        var item=bag.All().First(x=>x.Record==Product);
        var token=new Meitou.Simulation.Items.InventoryItemToken(-1,item.Record,item.Section,item.X,item.Y,item.Quantity,item.Quality)
            {ModTag=item.ModTag,Tags=item.Tags};
        w.Defer(new PutInMachine(actor,token,site.Id,Slot:-1,X:-1,Count:item.Quantity){Tick=w.Tick+1});
        lastStash=w.Tick;return;
     }
     if(units!=0||store.All().Any()){End(false,"positive fixture not initially empty");return;}
     var from=w.Characters.Next[i].Position;
     var p=producer.Position;
     log($"WORKSHOP_PREP_FIXTURE depot={site.Id} depotRecord={site.Record} carrier={cold.LastingId.Value} producer={Source} producerRecord={SourceRecord} product={Product}");
     log(FormattableString.Invariant($"WORKSHOP_PREP_PRODUCER_POS {p.X:R} {p.Z:R} {p.Y:R}"));
     End(true,$"source=1 carrier=0 depot=0 powerOn={machine.PowerOn} gap={Vector3.Distance(from,p):F1} fixtureOnly=True");
   }
 }
}
