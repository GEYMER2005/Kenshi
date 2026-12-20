using System;
using System.IO;
using System.Linq;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;

public sealed class LimitsProbe : IMod
{
  public void Initialize(ModContext c)
  {
    if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="engineer_complete_cold"&&
       Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is {} path&&
       Path.IsPathFullyQualified(path)&&Path.GetFileName(path)=="Bridge-QA-Limits")
       c.AddSystem("spec4-cold-native-engineer",_=>new Probe(path,c.Log),SystemAnchor.End);
  }
  sealed class Probe(string save,Action<string> log):ITickSystem
  {
    const string Site="1-zone18.35-INGAME",Mat="580-gamedata.base";
    bool done;
    public void SlowWorld(World w)
    {
      if(done||w.Tick<300||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      if(w.SystemOf<PopulationSystem>()?.Data is not {} p||
         w.Buildings.Find(Site) is not {TownBuilt:true,TownSiteIndex:247,Record:"1509-gamedata.base"} b)
      {done=true;log("ENGINEER_COLD_END pass=False exact site not registered");return;}
      var g=SaveGame.Load(save);
      var known=p.FactionId(b.Owner);
      bool disk=false;
      if(g.Zones.TryGetValue(b.Zone,out var z)&&z.BuildingList?.Instances.SingleOrDefault(x=>x.Id==b.Id&&x.Target==b.Record) is {} source)
         disk=z.File.Records.Count(x=>source.States.Contains(x.StringId)&&x.RecordType==FcsRecordType.GamestateBuilding&&
                                     x.Strings.TryGetValue("owner faction ID",out var savedOwner)&&savedOwner==known)==1;
      var actor=w.LastingIds.Find(new(5287076364527075330UL));
      int? bag=w.Characters.TryResolveNext(actor,out var slot)?w.Characters.Cold(slot)?.Inventory?.All().Where(i=>i.Record==Mat).Sum(i=>i.Quantity):null;
      var left=b.Materials.Where(x=>x.Item==Mat).Sum(x=>x.Required-x.Delivered);
      bool pass=disk&&known is not null&&b.Owner==23&&b.Complete&&left==0&&bag==0;
      log($"ENGINEER_COLD_END pass={pass} sameCityOwner={known} diskOwner={disk} complete={b.Complete} progress={b.Progress} materialStillNeeded={left} bag={bag} noWrites=True");
      done=true;
    }
  }
}