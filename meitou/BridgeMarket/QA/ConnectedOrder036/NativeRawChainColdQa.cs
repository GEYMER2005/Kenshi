using System;
using System.IO;
using System.Linq;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(save is not null&&Path.IsPathFullyQualified(save)&&Path.GetFileName(save)=="Bridge-QA-Limits"&&
      Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="native_chain_cold"&&
      int.TryParse(Environment.GetEnvironmentVariable("LEB_CHAIN_EXPECTED_UNITS"),out var units)&&units>0)
       c.AddSystem("spec4-native-material-cold",_=>new Probe(c.Log,save,units),SystemAnchor.End);
 }
 sealed class Probe(Action<string> log,string save,int units):ITickSystem
 {
   const string Mine="1509-gamedata.base", Process="1863-gamedata.base", Raw="1515-gamedata.base", Output="580-gamedata.base";
   bool closed;
   public void SlowWorld(World w)
   {
     if(closed||w.Tick<240||w.Settings.Server is not null||w.Players.Seats.Count!=1||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     var actor=w.Players.Seats[0].Selection.Distinct().FirstOrDefault();
     if(!w.Characters.TryResolveNext(actor,out var i)||actor.IsNone||
        w.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag})return;
     var sites=w.Buildings.All.Where(s=>s.Owner==w.Player.Faction&&s.Complete&&!s.Destroyed&&w.ActiveZones?.Contains(s.Zone)==true).ToArray();
     var mine=sites.Where(s=>s.Record==Mine).ToArray();
     var machine=sites.Where(s=>s.Record==Process).ToArray();
     if(mine.Length!=1||machine.Length!=1||w.Machines.Find(mine[0].Id) is not {Output:{}} src||
        w.Machines.Find(machine[0].Id) is not {Output:{}} dst||dst.Inputs.Length!=1){
        if(w.Tick>3500){closed=true;log("CHAIN_FINAL_COLD unregistered native fixtures; no actions");}
        return;
     }
     var material=bag.All().Where(x=>x.Record==Output).Sum(x=>(long)x.Quantity);
     var raw=bag.All().Where(x=>x.Record==Raw).Sum(x=>(long)x.Quantity);
     var remainder=dst.Inputs[0].Level+dst.Inputs[0].Count;
     bool pass=material==units&&raw==0&&src.Output!.Count==0&&dst.Output!.Count==0&&remainder<=0.015f&&w.Player.Money==897;
     closed=true;log($"CHAIN_FINAL_COLD pass={pass} material={material} raw={raw} source={src.Output!.Count} machine={dst.Output!.Count} remainingInput={remainder:R} wallet={w.Player.Money}; observation only");
   }
 }
}
