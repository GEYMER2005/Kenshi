
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

public sealed class M08MountedProcurementOwnerQa:IMod
{
    const string Site="5-zone18.35-INGAME",Item="580-gamedata.base";
    const string Expected="4A3755EC18AF5015FA6A55B6C068813A76C5797615021E1AD1864B9E2CC77F83";
    public void Initialize(ModContext c)
    {
       var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
       if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m08_exact_mounted_owner_readonly"||save is null||
          !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits"||
          Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
          !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
       c.AddSystem("m08-exact-player-courier-mounted-owner-cold",_=>new Probe(save,c.Log),SystemAnchor.End);
    }
    static bool Exact(string path){
       try{using var f=File.OpenRead(Path.Combine(path,"quick.save"));return Convert.ToHexString(SHA256.HashData(f))==Expected;}
       catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }
    sealed class Probe(string save,Action<string> log):ITickSystem
    {
       bool done,readArchive;
       string? DiskOwner,DiskTarget;
       long? DiskUnits;
       void ReportArchive()
       {
          readArchive=true;
          try{
             var snap=SaveGame.Load(save);
             if(snap.RejectedFiles.Count!=0){log("M08_PROCURE_OWNER_ARCHIVE rejectedFiles=True archiveUnknown=True");return;}
             var hits=snap.Zones.Values.Where(z=>z.BuildingList is not null).SelectMany(z=>z.BuildingList!.Instances.Where(i=>i.Id==Site)
                .Select(i=>(Zone:z,Instance:i))).Take(2).ToArray();
             if(hits is not [var x]||x.Instance.States.Distinct(StringComparer.Ordinal).Count()!=x.Instance.States.Count){
                log($"M08_PROCURE_OWNER_ARCHIVE site={Site} counts={hits.Length} archiveUnknown=True");return;}
             var data=x.Zone.File.Records.Where(f=>x.Instance.States.Contains(f.StringId)).ToArray();
             if(data.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var native]||
                data.Where(r=>r.RecordType==FcsRecordType.InventoryState).ToArray() is not [var stock]){
                log($"M08_PROCURE_OWNER_ARCHIVE site={Site} archiveUnknown=True exactOwnerAndInventoryMissing");return;}
             DiskOwner=native.Strings.GetValueOrDefault("owner faction ID");
             DiskTarget=x.Instance.Target;
             var rows=SaveInventory.Read(x.Zone.File,stock);
             if(rows.Any(r=>r.Quantity<=0))DiskUnits=null;
             else DiskUnits=rows.Where(r=>r.BaseId==Item).Sum(r=>(long)r.Quantity);
             log($"M08_PROCURE_OWNER_ARCHIVE site={Site} definition={DiskTarget} owner={DiskOwner??"unknown"} item={Item} archivedUnits={DiskUnits?.ToString()??"unknown"} diskOnly=True noHydration=True");
          }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){
             log("M08_PROCURE_OWNER_ARCHIVE archiveUnknown=True read="+e.GetType().Name);}
       }
       public void SlowWorld(World w)
       {
          if(done||w.Tick<240||w.Settings.Server is not null||w.Players.Seats.Count!=1||
             !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
          if(!readArchive)ReportArchive();
          var population=w.SystemOf<PopulationSystem>();
          var bu=w.Buildings.Find(Site);
          var m=w.Machines.Find(Site);
          if(population is null||bu is not {Complete:true,Destroyed:false}||m is not {Site:Site,Data.IsStorage:true,ShopStock:false,Storage:{}}||
             w.ActiveZones?.Contains(bu.Zone)!=true){
             if(w.Tick>3500){done=true;log($"M08_PROCURE_OWNER_END mounted=unknown site={Site} buyerCats={w.Player.Money} noMutation=True");}return;
          }
          var owner=population.Data.FactionId(bu.Owner);
          var player=population.Data.FactionId(w.Player.Faction);
          var seat=w.Players.Seats[0];var actor=seat.Selection.Distinct().FirstOrDefault();
          long? carrier=!actor.IsNone&&w.Characters.TryResolveNext(actor,out var i)&&w.Characters.Cold(i) is {IsPlayer:true,Inventory:{} bag}
              ?bag.All().Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity):null;
          var liveUnits=m.Storage!.All().Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity);
          var ownerMatch=!string.IsNullOrEmpty(DiskOwner)&&DiskOwner==owner&&DiskTarget==bu.Record;
          done=true;
          log($"M08_PROCURE_OWNER_END mounted=True site={Site} nativeRecord={bu.Record} liveOwner={owner??"unknown"} liveOwnerIndex={bu.Owner} playerFaction={player??"unknown"} playerOwns={bu.Owner==w.Player.Faction} archiveOwnerMatch={ownerMatch} archiveUnitsMatch={(DiskUnits is long old?old==liveUnits:"unknown")} npcOwnerClaim=False item={Item} liveUnits={liveUnits} carrierUnits={carrier?.ToString()??"unknown"} buyerCats={w.Player.Money} noMutation=True");
       }
    }
}
