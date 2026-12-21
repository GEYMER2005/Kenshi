using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using HarmonyLib;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Trading;

public sealed class M20OpenOnlyWatcherQa:IMod
{
 const string Owner="11624-Dialogue (10).mod",Template="1174-gamedata.base",Building="4030-TwoStorey.mod";
 const string Sku="584-gamedata.base",Mat="5263-lanterns_otto.mod",SellerRecord="1038-gamedata.base",BuyerRecord="1533662-rebirth.mod";
 static readonly Hand BuyerHand=new(1,1,2759725,1,1520084428);
 sealed record Lane(string Name,string Slot,string Quick,string Zone,string ZoneSha,string Local,string Town,
                    string ActorFile,string ActorSha,Hand Seller,int[] Boxes,int Units){
   public string Counter=>Zone+":"+Local;
 }
 static readonly Lane[] Lanes=[
  new("Squin","Bridge-QA-WorkshopPurchased","80E712A54FB9850A563F9C4AEAA6F63A465EC65CB60FAFB58A21A1BFA0CD22FE","18.35",
      "9A633791749033B03B59DD1A55EB8998D2972B567F77435E91CFA6034421DB7E","15-rebirth-INGAME","1079-gamedata.base",
      "platoon/Shek Kingdom_1.platoon","8F7700661823064149EE9088FA2C6006339D6A13F301E45CCF58617414934DB4",new(1,3,-1667143629,1,1244279084),[17,20,24,53],6),
  new("Admag","Bridge-QA-Limits","B15C6735F47E56A608168CBEB4F3CC0369ACE1A3914BECEDCF1140D4D04F0E1C","12.35",
      "58DA28472C7070C4CC2F115F64ACA2DD775E6912CE433D31A892B1A0001217C0","827-rebirth-INGAME","2608-gamedata.base",
      "platoon/Shek Kingdom_19.platoon","BB37E43A10734BDBE55007AE100DBF70BDEBDC7A2892343976D1CDA8FC7B734A",new(1,156,1675930911,1,1715673893),[19,45,52],3)];
 static string H(string p){using var stream=File.OpenRead(p);return Convert.ToHexString(SHA256.HashData(stream));}
 static string D(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
 static bool Exact(string path,Lane l){
   try{return H(Path.Combine(path,"quick.save"))==l.Quick&&H(Path.Combine(path,"zone","zone."+l.Zone+".zone"))==l.ZoneSha&&
        H(Path.Combine(path,l.ActorFile))==l.ActorSha;}
   catch(Exception e)when(e is IOException or UnauthorizedAccessException){return false;}
 }
 const BindingFlags Any=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
 // Pure passive access: no WindowOf, Shop.Window (lazy), PublishTrade overload, UI/quote emission, price or Market call.
 static readonly FieldInfo? Windows=typeof(TradeSystem).GetField("_windows",Any);
 static readonly Type? WindowType=typeof(TradeSystem).Assembly.GetType("Meitou.Simulation.Trading.TradeWindow");
 static readonly PropertyInfo? Open=WindowType?.GetProperty("Open",Any),Seat=WindowType?.GetProperty("Seat",Any),View=WindowType?.GetProperty("View",Any);
 static bool NativeWindowAccess()=>Windows is not null&&Windows.FieldType.IsGenericType&&Windows.FieldType.GetGenericArguments() is [var x]&&x==WindowType&&
    Open?.PropertyType==typeof(bool)&&Open.GetMethod?.MetadataToken==0x0600196c&&
    Seat?.PropertyType==typeof(PlayerSeat)&&Seat.GetMethod?.MetadataToken==0x06001967&&View?.PropertyType==typeof(TradeView)&&View.GetMethod?.MetadataToken==0x06001972;
 public void Initialize(ModContext c){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(c.Id!="bridge-m20-cloth-open-only-qa"||!Environment.GetCommandLineArgs().Contains("--control-dir",StringComparer.Ordinal)||Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m20_native_cloth_open_only"||string.IsNullOrEmpty(save)||!Path.IsPathFullyQualified(save)||
      Path.GetFileName(Path.GetDirectoryName(Path.GetDirectoryName(save)))!="profile"||
      !Environment.GetCommandLineArgs().Contains("--no-gpu",StringComparer.Ordinal)||
      Lanes.Where(l=>Path.GetFileName(save)==l.Slot&&Exact(save,l)).ToArray() is not [var lane])return;
   c.AddSystem("m20-exact-cloth-native-passive-price-read",_=>new Probe(save,lane,c.Log),SystemAnchor.End);
 }
 static bool Empty(string? x)=>string.IsNullOrEmpty(x);
 static bool Cloth(ItemInstance i)=>i.Record==Sku&&i.MaterialId==Mat&&i.Quality==1&&i.Level==0&&i.Charges==1&&
    Empty(i.CompanyId)&&Empty(i.ColourId)&&i.Quantity>0&&!i.Unique&&!i.Death&&i.Contents is null&&i.Lock is null&&!i.IsLocked&&
    i.Mark==StolenMark.None&&i.LimbDamage==0&&i.LimbWear==0&&i.LimbStun==0;
 static string Variant(ItemInstance i)=>JsonSerializer.Serialize(new object?[]{i.Record,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.Quality,
   i.Level,i.Charges,i.MaxCharges,i.Mark,i.Unique,i.Type,i.ItemFunction,i.ModTag,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,
   i.Death,i.IsLocked,i.LimbDamage,i.LimbWear,i.LimbStun,i.Width,i.Height,i.Rotated,i.StackLimit});
 static bool SameRow(TradeItemView row,ItemInstance item)=>row.Record==item.Record&&row.Material==item.MaterialId&&row.Company==item.CompanyId&&
    row.Colour==item.ColourId&&row.Quality==item.Quality&&row.Level==item.Level&&row.Charges==item.Charges&&
    row.MaxCharges==item.MaxCharges&&row.Quantity==item.Quantity&&row.Section==item.Section&&row.X==item.X&&row.Y==item.Y&&
    row.Width==item.Width&&row.Height==item.Height&&row.Rotated==item.Rotated&&row.Tags==item.Tags&&row.ModTag==item.ModTag&&
    row.Uniform==item.Uniform&&row.Unique==item.Unique&&!row.Container&&!row.Stolen&&row.Lock is null&&row.BuybackUnits==0&&!row.Buyback;
   static readonly MethodInfo? RosterPurse=typeof(PlayerRoster).GetMethod("OfCharacter",Any,null,[typeof(CharacterCold)],null);
  static readonly MethodInfo? NativePurse=WindowType is {} wt?typeof(TradeSystem).GetMethod("PurseOf",BindingFlags.Static|BindingFlags.NonPublic,null,[typeof(World),wt,typeof(CharacterCold)],null):null;
  static bool Unpatched(params MethodInfo?[] methods)=>methods.All(m=>m is not null&&Harmony.GetPatchInfo(m) is null);
  sealed record BuyerSnapshot(Inventory[] Grids,object[] Lists,ItemInstance[] Lots,string[] Geometry,StolenMark[] Marks,object?[] Locks);
  static bool Same(BuyerSnapshot a,BuyerSnapshot b)=>a.Grids.SequenceEqual(b.Grids,ReferenceEqualityComparer.Instance)&&
     a.Lists.SequenceEqual(b.Lists,ReferenceEqualityComparer.Instance)&&a.Lots.SequenceEqual(b.Lots,ReferenceEqualityComparer.Instance)&&
     a.Geometry.SequenceEqual(b.Geometry,StringComparer.Ordinal)&&a.Marks.SequenceEqual(b.Marks)&&
     a.Locks.SequenceEqual(b.Locks,ReferenceEqualityComparer.Instance);
  static BuyerSnapshot? CaptureBuyer(Inventory bag,HashSet<Inventory> physical,HashSet<ItemInstance> physicalLots){
    var grids=new List<Inventory>();var lists=new List<object>();var lots=new List<ItemInstance>();
    var shape=new List<string>();var marks=new List<StolenMark>();var locks=new List<object?>();
    var owned=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
    bool Scan(Inventory g,int depth){
      if(depth>3||g.GetType()!=typeof(Inventory)||grids.Count>=32||physical.Contains(g)||
         grids.Contains(g,ReferenceEqualityComparer.Instance)||lists.Contains(g.Items,ReferenceEqualityComparer.Instance)||
         g.Items.Count>512)return false;
      grids.Add(g);lists.Add(g.Items);shape.Add(FormattableString.Invariant($"G|{depth}|{g.Width}|{g.Height}|{g.Items.Count}"));
      foreach(var item in g.Items){
         if(item is null||item.GetType()!=typeof(ItemInstance)||item.Quantity<=0||lots.Count>=2048||physicalLots.Contains(item)||!owned.Add(item))return false;
         lots.Add(item);marks.Add(item.Mark);locks.Add(item.Lock);
         shape.Add(JsonSerializer.Serialize(new object?[]{item.Record,item.MaterialId,item.CompanyId,item.ColourId,item.Tags,item.ModTag,item.Quality,
           item.Level,item.Charges,item.MaxCharges,item.Quantity,item.Section,item.X,item.Y,item.Width,item.Height,item.Rotated,item.Death,item.Unique,
           item.IsLocked,item.StackLimit,item.ItemFunction,item.Type,item.Uniform,item.Crafter,item.CrafterClan,item.CrafterPlayers,item.Contents is not null}));
         if(item.Contents is {} children&&!Scan(children,depth+1))return false;
      }
      return true;
    }
    return Scan(bag,0)?new(grids.ToArray(),lists.ToArray(),lots.ToArray(),shape.ToArray(),marks.ToArray(),locks.ToArray()):null;
  }
  static bool NativeRows(Inventory projection,TradeView view,string variant,long physical,HashSet<ItemInstance> physicalLots,
        BuyerSnapshot buyer,out string priced){
    priced="";
    var index=new Dictionary<int,ItemInstance>();
    var used=new HashSet<ItemInstance>(physicalLots,ReferenceEqualityComparer.Instance);
    used.UnionWith(buyer.Lots);
    var grids=new HashSet<Inventory>(buyer.Grids,ReferenceEqualityComparer.Instance);
    var lists=new HashSet<object>(buyer.Lists,ReferenceEqualityComparer.Instance);
    int ordinal=0;
    bool Scan(Inventory g,int depth){
      if(depth>3||g.GetType()!=typeof(Inventory)||!grids.Add(g)||!lists.Add(g.Items)||g.Items.Count>2048)return false;
      foreach(var lot in g.Items){
         if(lot is null||lot.GetType()!=typeof(ItemInstance)||lot.Quantity<=0||ordinal>=4096||!used.Add(lot))return false;
         if(depth==0)index.Add(ordinal,lot);
         ordinal++;
         if(lot.Contents is {} sub&&!Scan(sub,depth+1))return false;
      }
      return true;
    }
    if(!Scan(projection,0)||view.Stock.Count!=index.Count)return false;
    var lines=new List<string>();long shown=0;
    foreach(var row in view.Stock.Where(x=>x.Record==Sku&&x.Material==Mat).OrderBy(x=>x.Index)){
      if(!index.TryGetValue(row.Index,out var lot)||!Cloth(lot)||Variant(lot)!=variant||!SameRow(row,lot)||
         row.UnitPrice<=0||row.Price<=0||view.Stock.Count(x=>x.Index==row.Index||x.Token==row.Token)!=1)return false;
      shown+=row.Quantity;
      lines.Add(FormattableString.Invariant($"{row.Index}:{row.Quantity}:{row.UnitPrice}:{row.Price}"));
    }
    if(lines.Count==0||shown!=physical)return false;
    priced=string.Join(",",lines);
    return true;
  }

sealed class Probe(string save,Lane lane,Action<string> log):ITickSystem,ITradeObserver
 {
   bool began,ended,seenStock,seenCachedWindow;long next;int remaining=12;string? state;
    sealed record Closed(World World,TradeSystem Trade,PlayerSeat Seat,CharacterId Buyer,CharacterCold Seller,CharacterCold BuyerState,
       Squad Vendor,Shop Shop,object Home,PlayerFaction Purse,long BuyerCats,long SellerCats,string PhysicalDigest,BuyerSnapshot BuyerInventory,
       ItemInstance[] ClothRefs,Inventory[] ShelfRefs,long Tick);
    Closed? baseline; object? checkedMount; string? checkedRows; long firstMounted=-1;
    int seenTrades; string? restock;
    public void Traded(World w,in TradeSale sale)
    {
       if(w.Settings.Server is not null||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
       if(seenTrades<int.MaxValue)seenTrades++;
       if(seenTrades==1)Out($"M20_CLOTH_SALE_OBSERVED lane={lane.Name} tick={w.Tick} nativeSaleTick={sale.Tick} viewOnlyControlInvalid=True");
    }
    void Reject(World w,string reason)
    {
       if(baseline is null){Note(w,"openReady=False reason="+reason);return;}
       ended=true;
       Out($"M20_CLOTH_VIEW_ABORT lane={lane.Name} tick={w.Tick} reason={reason} saleEvents={seenTrades} archiveExact={Exact(save,lane)}");
    }
    void NoteRestock(World w,Shop shop)
    {
       string at=$"nextRestockTick={shop.NextRestockTick} fills={shop.Fills} waits={shop.RestockWaits}";
       if(at==restock)return;
       restock=at;Out($"M20_CLOTH_NATIVE_SCHEDULE lane={lane.Name} tick={w.Tick} {at} noScheduleWriting=True");
    }
   void Out(string s)=>log(s+" readOnly=True noOpen=True noRepublish=True noPriceGeneration=True noConsent=True noMutation=True");
   bool Archive(){
    try{
       if(!Exact(save,lane))return false;
       var g=SaveGame.Load(save);
       if(g.RejectedFiles.Count!=0||g.Zones.Where(z=>z.Key.ToString()==lane.Zone).Select(z=>z.Value).ToArray() is not [var zone]||
          zone.BuildingList?.Instances.Where(i=>i.Id==lane.Local&&i.Target==Building).ToArray() is not [var b]||
          zone.File.Records.Where(i=>i.RecordType==FcsRecordType.GamestateBuilding&&b.States.Contains(i.StringId)).ToArray() is not [var record]||
          record.Strings.GetValueOrDefault("owner faction ID")!=Owner||record.Strings.GetValueOrDefault("meitou template")!=Template||
          g.Platoons.Where(p=>p.FactionId==Owner&&p.SquadTemplate==Template&&p.FileName==lane.ActorFile&&
            p.Record.Strings.GetValueOrDefault("basetown")==lane.Town&&p.Record.Strings.ContainsKey("meitou shop")&&
            new[]{"C","CS","I","S","TYPE"}.All(k=>p.Record.Ints.GetValueOrDefault("homebuilding"+k,int.MinValue)==record.Ints.GetValueOrDefault("handle"+k,int.MaxValue)&&
                  p.Record.Ints.GetValueOrDefault("handle"+k,int.MinValue)==record.Ints.GetValueOrDefault("residents"+k,int.MaxValue))).ToArray() is not [var vendor]||
          vendor.Characters.Where(a=>a.IsLeader&&a.OwnerFactionId==Owner&&a.RecordId==SellerRecord&&a.Handle==lane.Seller).ToArray() is not [var seller]||
          !ReferenceEquals(g.BuildHandles().Character(lane.Seller),seller)||g.Platoons.SelectMany(p=>p.Characters).Count(a=>a.Handle==lane.Seller)!=1||
          g.BuildHandles().Character(BuyerHand) is not {RecordId:BuyerRecord,OwnerFactionId:"204-gamedata.base"})return false;
       var boxes=new HashSet<int>();long total=0;
       foreach(var kv in record.Strings.Where(s=>s.Key.StartsWith("meitou container ",StringComparison.Ordinal))){
          if(!int.TryParse(kv.Key.AsSpan(17),out int slot))return false;
          using var doc=JsonDocument.Parse(kv.Value);
          var coords=new HashSet<(int,int)>();
          foreach(var i in doc.RootElement.EnumerateArray()){
             int count=i.GetProperty("Q").GetInt32();
             if(count<=0||!coords.Add((i.GetProperty("X").GetInt32(),i.GetProperty("Y").GetInt32())))return false;
             if(i.GetProperty("R").GetString()!=Sku||i.GetProperty("M").GetString()!=Mat||i.GetProperty("Ql").GetDouble()!=1||
                i.GetProperty("Lv").GetInt32()!=0||i.GetProperty("Ch").GetDouble()!=1||i.GetProperty("C").GetString()!=""||
                i.GetProperty("I").ValueKind!=JsonValueKind.Null||i.GetProperty("Co").ValueKind!=JsonValueKind.Null||
                i.EnumerateObject().Count()!=12)continue;
             boxes.Add(slot);total+=count;
          }
       }
       if(total!=lane.Units||!boxes.SetEquals(lane.Boxes))return false;
       Out($"M20_CLOTH_ARCHIVE lane={lane.Name} counter={lane.Counter} town={lane.Town} owner={Owner} sellerHand={lane.Seller} sellerFileSha={lane.ActorSha} physicalCloth={total} grids={boxes.Count} diskOnly=True");
       return true;
    }catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or KeyNotFoundException){return false;}
   }
   public void SlowWorld(World w){
     if(ended||w.Tick<240||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld||w.Settings.Server is not null||w.Players.Seats.Count!=1||
        w.PerPlayerVendorCats||!string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
     next=w.Tick+15;
     if(!began){began=true;if(!Archive()){ended=true;Out("M20_CLOTH_END exactArchiveUnknown=True");return;}}
     try{Read(w);}catch(Exception e)when(e is InvalidOperationException or TargetInvocationException or ArgumentException or JsonException){
       Reject(w,"observer-exception-"+e.GetBaseException().GetType().Name);}
     if(w.Tick>=9500){ended=true;Out($"M20_CLOTH_END lane={lane.Name} liveStockObserved={seenStock} mountedCachedPriceObserved={seenCachedWindow} independentAgreement=unknown demand=unobserved saleEvents={seenTrades} seededHashRecheck={Exact(save,lane)}");}
   }
   void Note(World w,string s){if(s!=state&&remaining-->0)Out($"M20_CLOTH_LIVE lane={lane.Name} tick={w.Tick} {s}");state=s;}
   void Read(World w){
     if(w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active){Reject(w,"shelf=unknown reason=population");return;}
     var towns=p.Data.Sites.Where(t=>t.Town.Id==lane.Town).Take(2).ToArray();
     if(towns is not [var town]||p.StatusOf(town.Index).ToString()!="Loaded"){Reject(w,"shelf=unknown reason=town");return;}
     var houses=town.Buildings.Where(x=>x.Key==lane.Counter).Take(2).ToArray();
     var sellers=w.Squads.All.Where(x=>x.HomeBuilding?.Key==lane.Counter||x.Shop?.Building==lane.Counter).Take(2).ToArray();
     if(houses is not [var home]||home.BuildingId!=Building||w.Fixtures.IsDestroyed(home)||
        p.Data.FactionId(p.Data.LevelOwnerOf(home,p.Data.FactionOfSite(town.Index)))!=Owner||
        !active.Contains(WorldLayout.ZoneOf(home.Position.X,home.Position.Z))||
        sellers is not [var vendor]||vendor.HomeBuilding?.Key!=lane.Counter||vendor.Shop is not {} shop||shop.Building!=lane.Counter||
        vendor.Town!=town.Index||vendor.TemplateId!=Template||vendor.ShopOwner is not null||vendor.Faction==w.Player.Faction||
        p.Data.FactionId(vendor.Faction)!=Owner){Reject(w,"shelf=unknown reason=home-shop-owner");return;}
     var id=vendor.Leader;
     if(id.IsNone||!w.Characters.TryResolveNext(id,out var si)||w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false}} seller||
        seller.Faction!=vendor.Faction||seller.DiedTick>=0||!w.Characters.IsAlive(id)||seller.RecordId!=SellerRecord||
        seller.Save?.Source is not {} src||src.Handle!=lane.Seller||src.RecordId!=SellerRecord||src.OwnerFactionId!=Owner||
        src.Platoon.FileName!=lane.ActorFile||!src.IsLeader||
        w.Squads.All.SelectMany(s=>s.Members).Distinct().Count(c=>w.Characters.TryResolveNext(c,out int at)&&w.Characters.Cold(at)?.Save?.Source?.Handle==lane.Seller)!=1||
        !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[si].Position.X,w.Characters.Next[si].Position.Z))){
        Reject(w,"shelf=unknown reason=original-seller-unknown");return;}
     bool awake=!CarrySystem.Asleep(w.Characters,si);
     bool eligible=awake&&!seller.Medical.Incapacitated&&!seller.InCombat&&!seller.IsImprisoned&&!seller.FormerVendor&&!shop.VendorAway;
     var refs=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
     var cloth=new List<(string Key,ItemInstance Lot,string Variant)>();var keys=shop.Containers.ToArray();
     if(keys.Length is <1 or >128||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length){Reject(w,"shelf=unknown reason=container-list");return;}
     foreach(var key in keys){
       if(!key.StartsWith(lane.Counter+"/",StringComparison.Ordinal)||w.Fixtures.Find(key) is not {Contents:{} g} f||f.Owner!=vendor.Faction||
          !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||ReferenceEquals(g,shop.Stock)||g.Backpack is not null||!refs.Add(g)){
          Reject(w,"shelf=unknown reason=physical-grid-owner-or-alias");return;}
       foreach(var lot in g.Items){
         if(lot.Quantity<=0||!items.Add(lot)||items.Count>8192){Reject(w,"shelf=unknown reason=physical-lot");return;}
         if(Cloth(lot))cloth.Add((key,lot,Variant(lot)));
       }
     }
     var groups=cloth.GroupBy(x=>x.Variant,StringComparer.Ordinal).Select(gr=>(Variant:gr.Key,Qty:gr.Sum(x=>(long)x.Lot.Quantity))).ToArray();
     var identity=D(JsonSerializer.Serialize(cloth.Select(x=>FormattableString.Invariant($"{x.Key}|{x.Lot.Section}|{x.Lot.X}|{x.Lot.Y}|{x.Lot.Quantity}|{x.Variant}")).Order(StringComparer.Ordinal)));
     seenStock=true;
     string groupsText=groups.Length==0?"none":string.Join(",",groups.OrderBy(g=>g.Variant,StringComparer.Ordinal).Select(g=>$"{D(g.Variant)}:{g.Qty}"));
           var seat=w.Players.Seats[0];
      var buyers=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(c=>w.Characters.TryResolveNext(c,out int at)&&
        w.Characters.Cold(at) is {IsPlayer:true,RecordId:BuyerRecord,Save.Source:{}} row&&row.Save!.Source!.Handle==BuyerHand).Take(2).ToArray();
      if(groups is not [var variant]||variant.Qty!=lane.Units||!eligible||buyers is not [var buyer]||
         !w.Characters.TryResolveNext(buyer,out var bi)||w.Characters.Cold(bi) is not {IsPlayer:true,Inventory:{} bag,Medical:{Dead:false,Incapacitated:false}} buyerState||
         !w.Characters.IsAlive(buyer)||seat.Id!=0||seat.Held is not null||seat.Selection.Distinct().Take(2).ToArray() is not [var selected]||selected!=buyer||
         !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[bi].Position.X,w.Characters.Next[bi].Position.Z))){ Reject(w,"eligibility-buyer-or-single-physical-variant");return;}
      var a=w.Characters.Next[bi].Position;var b=w.Characters.Next[si].Position;
      double xz=Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Z-b.Z,2)), dy=Math.Abs(a.Y-b.Y);
      string range=FormattableString.Invariant($"{xz:F1}/{dy:F2}");
      if(!double.IsFinite(xz)||!double.IsFinite(dy)||xz>45||dy>=15){Reject(w,"close-native-approach-unattested");return;}
      if(!NativeWindowAccess()||w.SystemOf<TradeSystem>() is not {} trade||Windows!.GetValue(trade) is not IList mounted||mounted.Count>1||
         RosterPurse?.ReturnType!=typeof(PlayerFaction)||NativePurse?.ReturnType!=typeof(PlayerFaction)||
         !Unpatched(RosterPurse,NativePurse,Open!.GetMethod,Seat!.GetMethod,View!.GetMethod)){
         Reject(w,"native-window-or-purse-method");return;}
      object? native=mounted.Count==1?mounted[0]:null;
      if(native is not null&&(!ReferenceEquals(Seat!.GetValue(native),seat)||native.GetType()!=WindowType)){
         Reject(w,"foreign-native-window");return;}
      bool open=native is not null&&Open!.GetValue(native) is true;
      if((RosterPurse.Invoke(w.Players,[buyerState])??seat.Faction) is not PlayerFaction purse||!ReferenceEquals(purse,seat.Faction)||
         purse.Money<0||vendor.Money<0||seenTrades!=0){Reject(w,"native-cash-or-observed-trade");return;}
      var goods=CaptureBuyer(bag,refs,items);
      if(goods is null){Reject(w,"disjoint-buyer-inventory");return;}
      NoteRestock(w,shop);
      if(baseline is null){
         if(open){Reject(w,"mount-preceded-closed-baseline");return;}
         baseline=new(w,trade,seat,buyer,seller,buyerState,vendor,shop,home,purse,purse.Money,vendor.Money,identity,goods,
            cloth.Select(x=>x.Lot).ToArray(),refs.ToArray(),w.Tick);
         Out($"M20_CLOTH_OPEN_READY lane={lane.Name} tick={w.Tick} seller=c:{id} buyer=c:{buyer} counter={lane.Counter} rangeXZ_Y={range} cash={purse.Money}/{vendor.Money} physical={variant.Qty} exactClosedBaseline=True saleEvents={seenTrades}");
         return;
      }
      var f0=baseline;
      if(!ReferenceEquals(f0.World,w)||!ReferenceEquals(f0.Trade,trade)||!ReferenceEquals(f0.Seat,seat)||
         f0.Buyer!=buyer||!ReferenceEquals(f0.Seller,seller)||!ReferenceEquals(f0.BuyerState,buyerState)||
         !ReferenceEquals(f0.Vendor,vendor)||!ReferenceEquals(f0.Shop,shop)||!ReferenceEquals(f0.Home,home)||!ReferenceEquals(f0.Purse,purse)||
         f0.BuyerCats!=purse.Money||f0.SellerCats!=vendor.Money||f0.PhysicalDigest!=identity||
         !f0.ClothRefs.SequenceEqual(cloth.Select(x=>x.Lot),ReferenceEqualityComparer.Instance)||
         !f0.ShelfRefs.SequenceEqual(refs,ReferenceEqualityComparer.Instance)||!Same(f0.BuyerInventory,goods)){
         Reject(w,"baseline-native-inventory-cloth-purses-or-refs-drift");return;}
      if(!open){if(checkedMount is not null)Reject(w,"observed-mount-was-closed");return;}
      if(native is null||View!.GetValue(native) is not TradeView {Held:null} view||
         view.Customer!=buyer||view.Trader!=id||view.PlayerMoney!=purse.Money||view.ShopMoney!=vendor.Money||
         !ReferenceEquals(NativePurse.Invoke(null,[w,native,buyerState]),purse)||view.Stock.Count is <1 or >2048){
         Reject(w,"open-but-native-view-not-exact");return;}
      // Installed get_Window IL returns Stock for non-null Building; do not
      // invoke publication or read the other backing grid for a built shop.
      var projection=shop.Stock;
      if(projection.GetType()!=typeof(Inventory)||refs.Contains(projection)||goods.Grids.Contains(projection)||
         !NativeRows(projection,view,variant.Variant,variant.Qty,items,goods,out string priced)){
         Reject(w,"typed-row-physical-variant-or-projection");return;}
      if(checkedMount is null){
         checkedMount=native;checkedRows=priced;firstMounted=w.Tick;
         Out($"M20_CLOTH_VIEW_TENTATIVE lane={lane.Name} tick={w.Tick} seller=c:{id} buyer=c:{buyer} row_idx_qty_unit_total={priced} noConsent=True saleEvents={seenTrades}");
      }else if(!ReferenceEquals(checkedMount,native)||priced!=checkedRows){
         Reject(w,"mount-or-published-price-changed");return;
      }else if(w.Tick>firstMounted){
         if(!Exact(save,lane)){Reject(w,"archive-digest-changed");return;}
         seenCachedWindow=true;
         ended=true;
         Out($"M20_CLOTH_VIEW_EXACT lane={lane.Name} tick={w.Tick} firstMounted={firstMounted} baselineTick={f0.Tick} seller=c:{id} buyer=c:{buyer} exactNativeMounted=True independentPhysical={variant.Qty} row_idx_qty_unit_total={priced} cash={purse.Money}/{vendor.Money} unchangedBuyerInventory=True unchangedClothRefs=True zeroTradeEvents={seenTrades==0} noConsent=True demand=unobserved archiveExact={Exact(save,lane)}");
      }

    }
  }
}
