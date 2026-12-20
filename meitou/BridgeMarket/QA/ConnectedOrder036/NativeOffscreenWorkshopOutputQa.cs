using System;
using System.IO;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
public sealed class LimitsProbe : IMod
{
 public void Initialize(ModContext c)
 {
   var mode=Environment.GetEnvironmentVariable("LEB_LIMIT_MODE");
   if(mode is not ("workshop_far_native" or "workshop_far_cold")||
      Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is not {} save||
      !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits")return;
   c.AddSystem("spec4-unattended-native-far-output",_=>new Probe(save,mode=="workshop_far_cold",c.Log),SystemAnchor.End);
 }
 sealed class Probe(string save,bool cold,Action<string> log):ITickSystem
 {
   const string Site="3-zone18.35-INGAME",Producer="65084-Moisture Farming.mod";
   bool armed,done;
   long start,farAt,next;
   int prior;
   void End(string s){log("OFFSCREEN_WORKSHOP_END "+s);done=true;}
   public void SlowWorld(World w)
   {
     if(done||w.Tick<150||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
        w.Buildings.Find(Site) is not {Complete:true,Destroyed:false,Record:Producer} site||site.Owner!=w.Player.Faction||
        w.Machines.Find(Site) is not {Data.Unattended:true,Output:{},Inputs.Length:0} m||m.Output is not {} output||
        p.Items.Info(output.Recipe.Item) is null)
     {if(w.Tick>3500)End("pass=False exact valid registered native workshop producer unknown");return;}
     if(cold)
     {
        var native=SaveGame.Load(save);
        bool inDisk=false;
        if(native.Zones.TryGetValue(site.Zone,out var z)&&z.BuildingList?.Instances.SingleOrDefault(x=>x.Id==site.Id&&x.Target==site.Record) is {} f)
           inDisk=z.File.Records.Where(x=>f.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
                 .SelectMany(x=>SaveInventory.Read(z.File,x)).Where(x=>x.Section=="out"&&x.BaseId==output.Recipe.Item).Sum(x=>x.Quantity)>=1;
        End($"cold pass={inDisk&&output.Count>=1} physicalOutput={output.Count} nativeDiskOutput={inDisk} produced={output.Recipe.Item} noHydration=True");return;
     }
     if(!armed)
     {
        if(w.ActiveZones?.Contains(site.Zone)!=true||output.Count!=0||m.Operators!=0)
        {End($"pass=False starting scope or zero stock not exact output={output.Count} operators={m.Operators}");return;}
        armed=true;start=w.Tick;
        log($"OFFSCREEN_WORKSHOP_READY nativeSite={site.Id} item={output.Recipe.Item} physically=0 progress={output.Progress} power={m.Power} nativeInputs={m.Inputs.Length}");
     }
     bool far=w.ActiveZones?.Contains(site.Zone)==false&&w.LoadedZones?.Contains(site.Zone)==false&&w.RequestedZones?.Contains(site.Zone)==false;
     if(!far)
     {
        if(farAt>0||w.Tick-start>4000)End("pass=False did not hold fully unloaded zone");
        return;
     }
     if(farAt==0){farAt=w.Tick;prior=output.Count;if(prior!=0){End("pass=False unit already existed before fully unloaded");return;}}
     if(m.Operators!=0){End("pass=False unexpected native operator at unattended machine");return;}
     if(output.Count>prior)
     {
        End($"pass=True item={output.Recipe.Item} output={prior}->{output.Count} offscreenTicks={w.Tick-farAt} power={m.Power} operators=0 ActiveLoadedRequested=False nativeOnly=True");return;
     }
     if(w.Tick>=next){next=w.Tick+300;log($"OFFSCREEN_WORKSHOP_TICK tick={w.Tick} stock={output.Count} progress={output.Progress} power={m.Power} far=True");}
     if(w.Tick-farAt>10000)End("pass=False no native physical output in measured interval");
   }
 }
}