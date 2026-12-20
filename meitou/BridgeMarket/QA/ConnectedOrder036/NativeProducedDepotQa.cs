using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay.Ai;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&mode is ("material_store" or "material_store_cold"))
       c.AddSystem("spec4-store-produced-item",_=>new Probe(c.Log,save,mode=="material_store_cold"),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,bool cold):ITickSystem,IModSaveData
 {
   const string Product="580-gamedata.base";
   sealed record Receipt(string Site,string Record,int Owner,long Wallet);
   Receipt? receipt;
   bool placed,ordered,put,done;
   long start,putAt;
   string? recordSite;
   Vector3 plot;
   public void Read(Stream input)
   {try{receipt=System.Text.Json.JsonSerializer.Deserialize<Receipt>(input);}catch(System.Text.Json.JsonException){receipt=null;}}
   public void Write(Stream output)=>System.Text.Json.JsonSerializer.Serialize(output,receipt);
   void End(string s){log("MATERIAL_DEPOT_END "+s);done=true;}
   static long Count(Inventory g)=>g.All().Where(x=>x.Record==Product).Sum(x=>(long)x.Quantity);
   public void SlowWorld(World w)
   {
     if(done||w.Tick<(cold?240:600)||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<ProductionSystem>() is not {} p||w.SystemOf<ConstructionSystem>() is not {} c||w.SystemOf<PopulationSystem>()?.Data is not {} data)
     {End("systems missing");return;}
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(actor,out var i)||actor.IsNone||
        w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag})return;
     if(cold){
       if(receipt is not {} r){End("no persisted storage witness");return;}
       if(w.Buildings.Find(r.Site) is not {Complete:true,Destroyed:false} found||found.Owner!=r.Owner||found.Record!=r.Record||
          w.Machines.Find(r.Site) is not {Storage:{}} saved||saved.Storage is not {} grid)
       {if(w.Tick>3500)End("native storage not yet observed; no hydration");return;}
       long units=Count(grid);
       bool pass=units==1&&Count(bag)==0&&w.Player.Money==r.Wallet;
       End($"cold pass={pass} sameNativeSite={r.Site} depot={units} carrier={Count(bag)} wallet={w.Player.Money}; observation only");
       return;
     }
     if(w.Player.Money!=897){End("stored test-wallet balance changed independently");return;}
     var here=w.Characters.Next[i].Position;
     if(!placed){
       var actual=bag.All().Where(x=>x.Record==Product).ToArray();
       if(actual.Sum(x=>x.Quantity)!=1||actual.Length!=1){End("need exactly one physically manufactured good in carrier");return;}
       var item=actual[0];
       var d=data.Db.Records.Values.Where(r=>r.Type==FcsRecordType.Building).OrderBy(r=>r.StringId,StringComparer.Ordinal)
         .Select(r=>p.Data(r.StringId)).Where(m=>m is {IsStorage:true}&&m.TakesByHand(item.Record,item.Type)).FirstOrDefault();
       if(d is null){End("no discovered compatible native storage");return;}
       recordSite=d.Id;
       var origin=new Vector2(here.X,here.Z);
       foreach(float radius in new[]{66f,95f,130f,195f}){
        for(int k=0;k<8;k++){
          var center=origin+radius*new Vector2(MathF.Cos(k*MathF.PI/4),MathF.Sin(k*MathF.PI/4));
          if(!WalkableSpots.Nearest(w.Walkability,center,out var pt,25)||WalkableSpots.GroundLevel(w.Walkability,pt) is not {} y||
             w.ActiveZones?.Contains(WorldLayout.ZoneOf(pt.X,pt.Y))!=true||
             w.Buildings.All.Any(x=>Vector2.DistanceSquared(new(x.Position.X,x.Position.Z),pt)<44*44))continue;
          plot=new Vector3(pt.X,y,pt.Y);
          var plan=new PlannedBuilding(recordSite,plot,Quaternion.Identity);
          var native=c.PlaceSites(w,[plan],complete:true)[0];
          if(native is null)w.Commands.Enqueue(new DebugPlacePlayerBuildings([plan]){Tick=w.Tick+1});
          placed=true;start=w.Tick;
          log($"MATERIAL_DEPOT_FIXTURE record={recordSite} naturalPlacement={native is not null} using empty completed QA storage, no items seeded");
          return;
        }
       }
       if(w.Tick>3500)End("no accessible empty point for QA store");
       return;
     }
     if(w.Tick-start>8500){End("physical store timeout");return;}
     var site=w.Buildings.All.Where(s=>s.Record==recordSite&&s.Complete&&!s.Destroyed&&s.Owner==w.Player.Faction&&
                               Vector3.Distance(s.Position,plot)<5).SingleOrDefault();
     if(site is null||w.Machines.Find(site.Id)?.Storage is not {} storage)return;
     if(put){
       if(Count(bag)==0&&Count(storage)==1){
          receipt=new Receipt(site.Id,site.Record,site.Owner,w.Player.Money);
          End($"stored pass=True depot=0->1 carrier=1->0 wallet={w.Player.Money} nativePut=True");
       } else if(w.Tick-putAt>180)End("native storage handoff refused or did not reconcile");
       return;
     }
     if(Count(storage)!=0||Count(bag)!=1){End("unexpected physical starting custody");return;}
     float gap=Vector3.Distance(here,site.Position);
     if(gap>55){
       if(!ordered){
         ordered=true;
         var n=new Vector2(site.Position.X+20,site.Position.Z+8);
         if(!WalkableSpots.Nearest(w.Walkability,n,out var q,30)||WalkableSpots.GroundLevel(w.Walkability,q) is not {} h)
         {End("no native walkable receiving dock");return;}
         var move=w.GiveOrder(actor,TaskType.MoveCusOrdered,point:new Vector3(q.X,h,q.Y));
         log($"MATERIAL_DEPOT_WALK native={move} beforeGap={gap:F1}");
       }
       return;
     }
     var current=bag.All().Single(x=>x.Record==Product);
     var token=new InventoryItemToken(-1,current.Record,current.Section,current.X,current.Y,current.Quantity,current.Quality);
     w.Defer(new PutInMachine(actor,token,site.Id,-1,X:-1,Count:1){Tick=w.Tick+1});
     put=true;putAt=w.Tick;
     log($"MATERIAL_DEPOT_DROP tick={w.Tick} gap={gap:F1} source=1 depot=0");
   }
 }
}
