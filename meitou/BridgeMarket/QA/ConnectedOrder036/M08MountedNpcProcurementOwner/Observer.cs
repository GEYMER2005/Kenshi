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

public sealed class M08MountedNpcProcurementOwnerQa : IMod
{
    const string Site="2-zone18.35-INGAME", Vendor="18.35:13-rebirth-INGAME", Item="1914-gamedata.base";
    const string Definition="5351-furniture_otto.mod", Owner="11624-Dialogue (10).mod";
    const string Seed="9C8FD1A37D4DADFD4AE32F6814865F9A6D82418B2B80BFA48CB35EE9CF9EC2FD";
    const string ZoneDigest="159FB7BC2862AA948D9B56C4071DC39D835AC22D3573835CFA8CFC859765283A";
    public void Initialize(ModContext c)
    {
       var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
       if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m08_exact_mounted_npc_owner_readonly"||string.IsNullOrEmpty(save)||
          !Path.IsPathFullyQualified(save)||Path.GetFileName(save)!="Bridge-QA-Limits"||
          Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
          !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||!Exact(save))return;
       c.AddSystem("m08-exact-npc-procurement-mounted-owner-cold",_=>new Probe(save,c.Log),SystemAnchor.End);
    }
    static bool Exact(string path){
       try {
         static string Hash(string p) { using var f=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(f)); }
         return Hash(Path.Combine(path,"quick.save"))==Seed&&Hash(Path.Combine(path,"zone","zone.18.35.zone"))==ZoneDigest;
       } catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
    }
    sealed class Probe(string save,Action<string> log):ITickSystem
    {
       bool done,readArchive,valid;
       string? zone;
       void ReportArchive()
       {
          readArchive=true;
          try{
             if(!Exact(save))return;
             var snap=SaveGame.Load(save);
             if(snap.RejectedFiles.Count!=0)return;
             var hits=snap.Zones.Values.Where(z=>z.BuildingList is not null).SelectMany(z=>z.BuildingList!.Instances.Where(i=>i.Id==Site)
                .Select(i=>(Zone:z,Instance:i))).Take(2).ToArray();
             if(hits is not [var x]||x.Instance.Target!=Definition||x.Instance.States.Distinct(StringComparer.Ordinal).Count()!=x.Instance.States.Count)return;
             var data=x.Zone.File.Records.Where(f=>x.Instance.States.Contains(f.StringId)).ToArray();
             if(data.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var native]||
                data.Where(r=>r.RecordType==FcsRecordType.InventoryState).ToArray() is not [var stock]||
                native.Strings.GetValueOrDefault("owner faction ID")!=Owner)return;
             var rows=SaveInventory.Read(x.Zone.File,stock);
             if(rows.Any(r=>r.BaseId!=Item||r.Quantity<=0||r.Section!="backpack_content"||r.Contents is not null)||
                rows.Sum(r=>(long)r.Quantity)!=3)return;
             zone=snap.Zones.Single(z=>ReferenceEquals(z.Value,x.Zone)).Key.ToString();
             valid=true;
             log($"M08_NPC_OWNER_ARCHIVE destination={Site} definition={Definition} zone={zone} archivedOwner={Owner} ownerRecord={native.StringId} inventoryRecord={stock.StringId} item={Item} archivedUnits=3 historicalVendor={Vendor} diskOnly=True");
          }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException){
             log("M08_NPC_OWNER_ARCHIVE archiveUnknown=True read="+e.GetType().Name);}
       }
       public void SlowWorld(World w)
       {
          if(done||w.Tick<240||w.Settings.Server is not null||w.Players.Seats.Count!=1||
             !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
          if(!readArchive)ReportArchive();
          if(!valid){done=true;log("M08_NPC_OWNER_END archiveUnknown=True mounted=unknown noMutation=True");return;}
          var pop=w.SystemOf<PopulationSystem>();
          var bu=w.Buildings.Find(Site);
          var m=w.Machines.Find(Site);
          var player=pop?.Data.FactionId(w.Player.Faction);
          var owner=bu is null?null:pop?.Data.FactionId(bu.Owner);
          var siteReady=pop is not null&&bu is {TownBuilt:true,Complete:true,Destroyed:false,TownSiteIndex:>=0}&&
              bu.Record==Definition&&bu.Zone.ToString()==zone&&w.ActiveZones?.Contains(bu.Zone)==true&&
              pop.StatusOf(bu.TownSiteIndex).ToString()=="Loaded"&&pop.Data.FactionOfSite(bu.TownSiteIndex)==bu.Owner;
          if(!siteReady||m is not {Site:Site,Data.IsStorage:true,ShopStock:false,Storage:{}}){
             if(w.Tick>3500){done=true;log($"M08_NPC_OWNER_END mounted=unknown destination={Site} siteReady={siteReady} liveSiteOwner={owner??"unknown"} playerFaction={player??"unknown"} liveUnits=unknown noMutation=True");}
             return;
          }
          done=true;
          if(string.IsNullOrWhiteSpace(player)||owner!=Owner||bu!.Owner==w.Player.Faction||player==Owner){
             log($"M08_NPC_OWNER_END mounted=unknown destination={Site} ownerMatch=False liveSiteOwner={owner??"unknown"} playerFaction={player??"unknown"} liveUnits=unknown noMutation=True");return;}
          var rows=m.Storage!.All().ToArray();
          long? units=rows.Any(x=>x.Quantity<=0||x.Record!=Item||x.Contents is not null)?null:rows.Sum(x=>(long)x.Quantity);
          log($"M08_NPC_OWNER_END mounted=True destination={Site} ownerMatch=True npcOwner={owner} playerFaction={player} playerOwns=False historicalVendor={Vendor} item={Item} liveUnits={units?.ToString()??"unknown"} archiveUnitsMatch={units==3} noMutation=True");
       }
    }
}
