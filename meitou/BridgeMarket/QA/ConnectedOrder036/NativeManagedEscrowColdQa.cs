using System;
using System.IO;
using System.Linq;
using Meitou.Content;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Population;
using Meitou.Simulation.Items;
using Meitou.Simulation.Production;
using LivingEconomyBridge.ConnectedOrder;
public sealed class LimitsProbe : IMod
{
  public void Initialize(ModContext c)
  {
    if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")=="escrow_cold_attest"&&
       Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE") is {} path&&
       Path.IsPathFullyQualified(path)&&Path.GetFileName(path)=="Bridge-QA-Limits")
       c.AddSystem("spec4-cold-escrow-attestation",_=>new Probe(path,c.Log),SystemAnchor.End);
  }
  sealed class Probe(string save,Action<string> log):ITickSystem,IStorageFilter
  {
    const string Site="1-zone18.35-INGAME", Tag="bridge-spec4-two-buyers",Sku="42334-changes_otto.mod";
    readonly ManagedEscrow service=new();
    string? tagValue,siteRecord,stableOwner;
    bool started,done,armed;
    public bool Allows(World w,CharacterId who,string storage,StorageUse use,string? record)=>service.Allows(w,who,storage,use,record);
    void End(string text){log("ESCROW_COLD_END "+text);done=true;}
    public void SlowWorld(World w)
    {
      if(done||w.Tick<2||w.Settings.Server is not null||w.Players.Seats.Count!=1||
         !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
      if(w.SystemOf<PopulationSystem>()?.Data is not {} p)return;
      var site=w.Buildings.Find(Site);
      if(!started)
      {
        started=true;
        var native=SaveGame.Load(save);
        var zone=WorldLayout.ZoneOf(-62595,16272);
        if(!native.Zones.TryGetValue(zone,out var z)||
           z.BuildingList?.Instances.Where(b=>b.Id==Site).Take(2).ToArray() is not {Length:1} exact)
        {End("pass=False exact disk site absent");return;}
        var rows=z.File.Records.Where(x=>exact[0].States.Contains(x.StringId)&&x.RecordType==FcsRecordType.InventoryState)
                 .SelectMany(x=>SaveInventory.Read(z.File,x)).ToArray();
        var tags=rows.Select(x=>ItemTags.Of(x.ModTag,Tag)).Distinct().ToArray();
        if(tags is not {Length:1}||tags[0] is not {} v||!Guid.TryParseExact(v,"N",out _)||
           rows.Any(x=>x.BaseId!=Sku||x.Quantity<=0)||rows.Sum(x=>x.Quantity)!=4)
        {End("pass=False exact four tagged disk items not attested");return;}
        tagValue=v;siteRecord=exact[0].Target;stableOwner=p.FactionId(w.Player.Faction);
        log($"ESCROW_COLD_DISK exact=4 tag={v} record={siteRecord} owner={stableOwner} hydration=False");
      }
      if(site is {Complete:true,Destroyed:false}&&site.Record==siteRecord&&stableOwner is {} owner&&p.FactionId(site.Owner)==owner&&w.ActiveZones?.Contains(site.Zone)==true&&
         w.Machines.Find(Site) is {Storage:{} grid,ShopStock:false})
      {
        if(!armed)
        {
          if(!service.TryProtect(w,new ManagedEscrow.AllowedScope(Site,owner,save)))
          {End("pass=False current vault refused protection; no stock or money moved");return;}
          armed=true;
        }
        int live=grid.Items.Where(i=>i.Record==Sku&&i.TagOf(Tag)==tagValue).Sum(i=>i.Quantity);
        int stock=grid.Items.Sum(i=>i.Quantity);
        var actors=w.Players.Seats[0].Selection;
        var actor=actors.FirstOrDefault();
        bool shields=w.StorageRank(actor,Site,StorageUse.Take,Sku)==StoragePriority.Forbidden&&
                     !service.Allows(w,actor,Site,StorageUse.Take,Sku);
        if(w.Tick<300)return;
        End($"pass={live==4&&stock==4&&w.Player.Money==328&&shields} liveTagged={live} actualAll={stock} buyerCats={w.Player.Money} protectedBeforeMovement={shields} hydration=False");
        return;
      }
      if(w.Tick>=420){End($"pass=False state=AwaitingVault exactDisk=4 liveUnknown=True untouchedCash={w.Player.Money} hydration=False");}
    }
  }
}