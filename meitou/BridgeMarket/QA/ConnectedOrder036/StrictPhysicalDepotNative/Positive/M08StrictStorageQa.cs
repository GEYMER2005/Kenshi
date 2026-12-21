
using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using LivingEconomyBridge.ConnectedOrder;
using Meitou.Simulation.Items;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;

public sealed class M08StrictStorageQa:IMod
{
    const string Site="5-zone18.35-INGAME",Item="580-gamedata.base",Definition="14394-Newwworld.mod",Owner="204-gamedata.base";
    const string Expected="4A3755EC18AF5015FA6A55B6C068813A76C5797615021E1AD1864B9E2CC77F83";
    public void Initialize(ModContext c)
    {
       var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
       if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m08_strict_storage_readonly"||save is null||
          !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits"||
          Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
          !Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(save))))!.StartsWith("tz06-m08-strict-",StringComparison.Ordinal)||
          !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
       c.AddSystem("m08-strict-storage-witness",_=>new Probe(save,c.Log),SystemAnchor.End);
    }
    static bool Exact(string path){
       try{
         if ((File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0) return false;
         using var f=File.OpenRead(Path.Combine(path,"quick.save"));
         if(Convert.ToHexString(SHA256.HashData(f))!=Expected) return false;
         using var h=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
         var files=new List<string>();
         void Walk(string d) {
           foreach(var entry in Directory.EnumerateFileSystemEntries(d)) {
             var a=File.GetAttributes(entry);
             if((a&FileAttributes.ReparsePoint)!=0) throw new IOException("reparse");
             if((a&FileAttributes.Directory)!=0) Walk(entry);
             else { if(files.Count>=73) throw new IOException("unexpected file count"); files.Add(entry); }
           }
         }
         Walk(path); if(files.Count!=73) return false;
         files.Sort(StringComparer.Ordinal);
         foreach(var p in files) { using var f2=File.OpenRead(p);
           var row=Path.GetRelativePath(path,p).Replace('\\','/')+"\t"+f2.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+"\t"+Convert.ToHexString(SHA256.HashData(f2))+"\n";
           h.AppendData(System.Text.Encoding.UTF8.GetBytes(row)); }
         return Convert.ToHexString(h.GetHashAndReset())=="C57FCD777709AD202508E2CD1291D512E361247EBC9B3298EA420E095B7F3425";
       }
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
             if(snap.RejectedFiles.Count!=0){log("M08_STRICT_STORAGE_ARCHIVE rejectedFiles=True archiveUnknown=True");return;}
             var hits=snap.Zones.Values.Where(z=>z.BuildingList is not null).SelectMany(z=>z.BuildingList!.Instances.Where(i=>i.Id==Site)
                .Select(i=>(Zone:z,Instance:i))).Take(2).ToArray();
             if(hits is not [var x]||x.Instance.States.Distinct(StringComparer.Ordinal).Count()!=x.Instance.States.Count){
                log($"M08_STRICT_STORAGE_ARCHIVE site={Site} counts={hits.Length} archiveUnknown=True");return;}
             var data=x.Zone.File.Records.Where(f=>x.Instance.States.Contains(f.StringId)).ToArray();
             if(data.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var native]||
                data.Where(r=>r.RecordType==FcsRecordType.InventoryState).ToArray() is not [var stock]){
                log($"M08_STRICT_STORAGE_ARCHIVE site={Site} archiveUnknown=True exactOwnerAndInventoryMissing");return;}
             DiskOwner=native.Strings.GetValueOrDefault("owner faction ID");
             DiskTarget=x.Instance.Target;
             var rows=SaveInventory.Read(x.Zone.File,stock);
             if(rows.Any(r=>r.Quantity<=0))DiskUnits=null;
             else DiskUnits=rows.Where(r=>r.BaseId==Item).Sum(r=>(long)r.Quantity);
             log($"M08_STRICT_STORAGE_ARCHIVE site={Site} definition={DiskTarget} owner={DiskOwner??"unknown"} item={Item} archivedUnits={DiskUnits?.ToString()??"unknown"} diskOnly=True noHydration=True");
          }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){
             log("M08_STRICT_STORAGE_ARCHIVE archiveUnknown=True read="+e.GetType().Name);}
       }
       public void SlowWorld(World w)
       {
          if(done||w.Tick<240||w.Settings.Server is not null||w.Players.Seats.Count!=1||
             !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
          if(!readArchive)ReportArchive();
          var population=w.SystemOf<PopulationSystem>();
          var bu=w.Buildings.Find(Site);
          var m=w.Machines.Find(Site);
          var grid=m?.Storage;
          var active=bu is not null&&w.ActiveZones?.Contains(bu.Zone)==true;
          var loaded=bu is not null&&w.LoadedZones?.Contains(bu.Zone)==true;
          var owner=bu is null?null:population?.Data.FactionId(bu.Owner);
          var player=population?.Data.FactionId(w.Player.Faction);
          var reason=
            bu is not {Complete:true,Destroyed:false,Stowed:false,Id:Site,Record:Definition}?"site":
            owner!=Owner||player!=Owner||bu.Owner!=w.Player.Faction?"owner":
            !active||!loaded?"zone":
            m is not {Site:Site,ShopStock:false,Data:{Id:Definition,IsStorage:true,IsProductionBuilding:false,Farm:null}}?"machine":
            grid is null||grid.Width<=0||grid.Height<=0?"grid":
            DiskOwner!=Owner||DiskTarget!=Definition||DiskUnits!=2?"archive":null;
          if(reason is not null){
            if(w.Tick<=3500)return;
            done=true; log($"M08_STRICT_STORAGE_END pass=False unknown=True reason={reason} tick={w.Tick} owner={owner} player={player} siteRecord={bu?.Record} active={active} loaded={loaded} machineId={m?.Data.Id} storage={m?.Data.IsStorage} producer={m?.Data.IsProductionBuilding} farm={m?.Data.Farm is not null} craft={m?.Data.Craft is not null} noMutation=True"); return;
          }
          var empty=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
          var exact=PhysicalDepotRead.Read(w,Site,w.Player.Faction,empty);
          var alias=PhysicalDepotRead.Read(w,Site,w.Player.Faction,new HashSet<Inventory>(ReferenceEqualityComparer.Instance){grid!});
          var unknownSite=PhysicalDepotRead.Read(w,Site+"-not-present",w.Player.Faction,empty);
          var same=ReferenceEquals(exact.Grid,grid);
          log($"M08_STRICT_HELPER exact={exact.State} exactGridRef={same} alias={alias.State} aliasReturnsNoGrid={alias.Grid is null} unknownSite={unknownSite.State} unknownReturnsNoGrid={unknownSite.Grid is null}");
          var units=grid!.Items.Where(x=>x.Record==Item).Sum(x=>(long)x.Quantity);
          done=true;
          var pass=exact.State==PhysicalDepotRead.Status.Exact&&same&&alias.State==PhysicalDepotRead.Status.Alias&&alias.Grid is null&&unknownSite.State==PhysicalDepotRead.Status.UnknownSite&&unknownSite.Grid is null&&units==2&&grid.Items.All(x=>x.Quantity>0)&&w.Player.Money==802&&Exact(save);
          log($"M08_STRICT_STORAGE_END pass={pass} tick={w.Tick} exactSite={Site} definition={Definition} owner={owner} loaded={loaded} active={active} grid={grid.Width}x{grid.Height} liveUnits={units} archiveUnits={DiskUnits} cash={w.Player.Money} noMutation=True noSale=True");
       }
    }
}
