using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   var record=Environment.GetEnvironmentVariable("LEB_BUILT_RECORD");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      !string.IsNullOrWhiteSpace(record)&&Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_build_cold")
       c.AddSystem("spec4-material-build-cold",_=>new Probe(c.Log,save,record),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,string record):ITickSystem
 {
   const string Product="580-gamedata.base";
   bool closed;
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<240||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(actor,out var i)||actor.IsNone||
        w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag})return;
     var here=w.Characters.Next[i].Position;
     var sites=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Record==record&&!s.Destroyed&&
         w.ActiveZones?.Contains(s.Zone)==true&&Vector3.Distance(here,s.Position)<400).Take(2).ToArray();
     if(sites.Length!=1){
        if(w.Tick>3500){closed=true;log("BUILD_COLD_END exact native building unresolved; observation only");}return;
     }
     var at=sites[0];long inBag=bag.All().Where(x=>x.Record==Product).Sum(x=>(long)x.Quantity);
     bool pass=at.Complete&&at.Materials.Length==1&&at.Materials[0].Item==Product&&at.Materials[0].Delivered==1&&inBag==0&&w.Player.Money==897;
     closed=true;log($"BUILD_COLD_END pass={pass} building={at.Record} nativeSite={at.Id} complete={at.Complete} delivered={at.Materials.Sum(x=>x.Delivered)} inventory={inBag} wallet={w.Player.Money}; observation only");
   }
 }
}
