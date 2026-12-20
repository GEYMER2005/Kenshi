using System;
using System.IO;
using System.Reflection;
using HarmonyLib;
using Meitou.Simulation.Bodies;
using System.Linq;
using Meitou.Content;
using Meitou.Simulation.Crime;
using Meitou.Simulation.Saving;
using Meitou.Simulation.Trading;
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
    {
       var method=typeof(FeedSystem).GetMethod("Eat",BindingFlags.Static|BindingFlags.NonPublic,null,
                            [typeof(World),typeof(int),typeof(MedicalState),typeof(Inventory),typeof(ItemInstance)],null);
       if(method is not null)c.Harmony.Patch(method,prefix:new HarmonyMethod(typeof(LimitsProbe).GetMethod(nameof(EatTrace),BindingFlags.Static|BindingFlags.NonPublic)!));
       feedTrace=c.Log;tracePath=path;
       var exact=new Probe(path,c.Log);
       if(!NativeFoodArrivalGuard.Install(c,exact.BlocksArrival)){
          c.LogError("ESCROW_COLD_END pass=False native food-arrival signature unsupported");
          return;
       }
       c.AddSystem("spec4-cold-escrow-attestation",_=>exact,SystemAnchor.End);
    }
  }
  static Action<string>? feedTrace;
  static string? tracePath;
  static void EatTrace(World __0,int __1, Inventory? __3, ItemInstance __4)
  {
    if(__4.Record!="42334-changes_otto.mod"||!string.Equals(__0.Start.SaveFolder,tracePath,StringComparison.OrdinalIgnoreCase))return;
    var cold=__0.Characters.Cold(__1);
    var machine=__0.Machines.Find("1-zone18.35-INGAME");
    string? path=cold?.Running?.Row.ToString();
    var kind=ReferenceEquals(__3,machine?.Storage)?"same-machine":ReferenceEquals(__3,cold?.Inventory)?"same-actor-main":
      ReferenceEquals(__3,cold?.Inventory?.Backpack?.Contents)?"same-actor-pack":"other";
    var frame=string.Join(">",new System.Diagnostics.StackTrace(1,false).GetFrames().Take(10).Select(f=>f.GetMethod()?.DeclaringType?.Name+"."+f.GetMethod()?.Name));
    feedTrace?.Invoke($"ESCROW_COLD_EAT_PREFIX tick={__0.Tick} grid={kind} tag={__4.TagOf("bridge-spec4-two-buyers")} task={path} method={frame}");
  }
  sealed class Probe(string save,Action<string> log):ITickSystem,IStorageFilter,IWorldReady,IGoodsTakenObserver,IItemUseObserver,ITradeObserver
  {
    const string Site="1-zone18.35-INGAME", Tag="bridge-spec4-two-buyers",Sku="42334-changes_otto.mod";
    readonly ManagedEscrow service=new();
    string? tagValue,siteRecord,stableOwner;
    bool started,done,armed;
    internal bool BlocksArrival(World w,CharacterId actor,string site)
       => armed&&site==Site&&!service.Allows(w,actor,site,StorageUse.Take,null);
    long lastUnits=-1;
    public void Ready(World w,bool fromSave)
    {
       if(fromSave&&string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase)){
          var site=w.Buildings.Find(Site);
          var m=w.Machines.Find(Site);
          var owner=site is null?null:w.SystemOf<PopulationSystem>()?.Data.FactionId(site.Owner);
          if(owner is not null&&m?.Storage is not null)
             armed=service.TryProtect(w,new ManagedEscrow.AllowedScope(Site,owner,save));
          log($"ESCROW_COLD_READY tick={w.Tick} native={m?.Storage?.Items.Sum(i=>i.Quantity)} armed={armed} active={site is not null&&w.ActiveZones?.Contains(site.Zone)==true}");
       }
    }
    void IGoodsTakenObserver.GoodsTaken(World w,in GoodsTaken take)
    {
       if(take.Record==Sku)log($"ESCROW_COLD_NATIVE_TAKE tick={take.Tick} who={take.Taker} at={take.Site} qty={take.Units}");
    }
    public void ItemUsedUp(World w,in ItemUsed use)
    {
       if(use.Record==Sku)log($"ESCROW_COLD_NATIVE_USE tick={use.Tick} reason={use.Kind} user={use.User} at={use.Site} qty={use.Amount}");
    }
    public void Traded(World w,in TradeSale sale)
    {
       if(sale.Record==Sku)log($"ESCROW_COLD_NATIVE_TRADE tick={sale.Tick} kind={sale.Kind} buyer={sale.Buyer.Character} qty={sale.Units}");
    }
    void Where(World w, Inventory grid, long live)
    {
       if(lastUnits==live)return;
       lastUnits=live;
       long Count(Inventory? inv)=>inv?.All().Where(i=>i.TagOf(Tag)==tagValue).Sum(i=>(long)i.Quantity)??0;
       var people=w.Squads.All.SelectMany(s=>s.Members).Concat(w.Players.Seats.SelectMany(x=>x.Selection)).Distinct()
        .Where(id=>w.Characters.TryResolveNext(id,out _)).Select(id=>(id,c:w.Characters.Cold(id.Slot)))
        .Where(x=>Count(x.c?.Inventory)>0).Select(x=>$"{x.id}:{Count(x.c?.Inventory)}:{x.c?.Running?.Row}:{x.c?.HaulSite}");
       var shops=w.Squads.All.Where(s=>s.Shop is not null).SelectMany(s=>s.Shop!.Containers).Distinct()
          .Select(id=>(id,g:w.Fixtures.Find(id)?.Contents)).Where(x=>Count(x.g)>0||ReferenceEquals(x.g,grid))
          .Select(x=>$"{x.id}:{Count(x.g)}:{ReferenceEquals(x.g,grid)}");
       var boxes=w.Machines.All.Where(m=>Count(m.Storage)>0).Select(m=>$"{m.Site}:{Count(m.Storage)}");
       var loose=w.GroundItems.All.Where(i=>i.Item.TagOf(Tag)==tagValue).Sum(i=>i.Item.Quantity);
       log($"ESCROW_COLD_CHANGE tick={w.Tick} live={live} people={string.Join(",",people)} boxes={string.Join(",",boxes)} shops={string.Join(",",shops)} loose={loose}");
    }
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
        foreach(var row in rows)
        {
          var factory=p.Items.Create(row.BaseId,row.Quantity,row.Quality);
          log($"ESCROW_COLD_ROW disk quantity={row.Quantity} charges={row.Charges} max={factory?.MaxCharges} type={factory?.Type} section={row.Section} cell={row.X}/{row.Y} shape={factory?.Width}/{factory?.Height} rotated={row.Rotated}");
        }
        var decoded=SavedKit.ToInventory(rows,p.Items);
        log($"ESCROW_COLD_DECODE_DETACHED count={decoded.All().Sum(x=>x.Quantity)}");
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
          log($"ESCROW_COLD_FIRST_LIVE tick={w.Tick} grid={grid.Width}/{grid.Height} {string.Join(";",grid.Items.Select(i=>$"q={i.Quantity} charge={i.Charges} max={i.MaxCharges} cell={i.X}/{i.Y} section={i.Section}"))}");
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
        Where(w,grid,live);
        if(w.Tick<300)return;
        End($"pass={live==4&&stock==4&&w.Player.Money==328&&shields} liveTagged={live} actualAll={stock} buyerCats={w.Player.Money} protectedBeforeMovement={shields} hydration=False");
        return;
      }
      if(w.Tick>=420){End($"pass=False state=AwaitingVault exactDisk=4 liveUnknown=True untouchedCash={w.Player.Money} hydration=False");}
    }
  }
}