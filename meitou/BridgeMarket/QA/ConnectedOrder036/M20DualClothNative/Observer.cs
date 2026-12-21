using System;
using System.IO;
using System.Linq;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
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

public sealed class M20NativeDualClothWatchQa:IMod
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
 static readonly FieldInfo? Projection=typeof(Shop).GetField("_window",Any);
 static readonly Type? WindowType=typeof(TradeSystem).Assembly.GetType("Meitou.Simulation.Trading.TradeWindow");
 static readonly PropertyInfo? Open=WindowType?.GetProperty("Open",Any),Seat=WindowType?.GetProperty("Seat",Any),View=WindowType?.GetProperty("View",Any);
 static bool NativeWindowAccess()=>Windows is not null&&Windows.FieldType.IsGenericType&&Windows.FieldType.GetGenericArguments() is [var x]&&x==WindowType&&
    Projection?.FieldType==typeof(Inventory)&&Open?.PropertyType==typeof(bool)&&Open.GetMethod?.MetadataToken==0x0600196c&&
    Seat?.PropertyType==typeof(PlayerSeat)&&Seat.GetMethod?.MetadataToken==0x06001967&&View?.PropertyType==typeof(TradeView)&&View.GetMethod?.MetadataToken==0x06001972;
 public void Initialize(ModContext c){
   var save=Environment.GetEnvironmentVariable("LEB_LIMIT_SAVE");
   if(Environment.GetEnvironmentVariable("LEB_LIMIT_MODE")!="m20_native_dual_cloth_watch"||string.IsNullOrEmpty(save)||!Path.IsPathFullyQualified(save)||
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
 sealed class Probe(string save,Lane lane,Action<string> log):ITickSystem
 {
   bool began,ended,seenStock,seenCachedWindow;long next;int remaining=12;string? state;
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
     next=w.Tick+90;
     if(!began){began=true;if(!Archive()){ended=true;Out("M20_CLOTH_END exactArchiveUnknown=True");return;}}
     try{Read(w);}catch(Exception e)when(e is InvalidOperationException or TargetInvocationException or ArgumentException or JsonException){
       Note(w,"unknown-observer-exception-"+e.GetBaseException().GetType().Name);}
     if(w.Tick>=9500){ended=true;Out($"M20_CLOTH_END lane={lane.Name} liveStockObserved={seenStock} mountedCachedPriceObserved={seenCachedWindow} independentAgreement=unknown demand=unobserved seededHashRecheck={Exact(save,lane)}");}
   }
   void Note(World w,string s){if(s!=state&&remaining-->0)Out($"M20_CLOTH_LIVE lane={lane.Name} tick={w.Tick} {s}");state=s;}
   void Read(World w){
     if(w.SystemOf<PopulationSystem>() is not {} p||w.ActiveZones is not {} active){Note(w,"shelf=unknown reason=population");return;}
     var towns=p.Data.Sites.Where(t=>t.Town.Id==lane.Town).Take(2).ToArray();
     if(towns is not [var town]||p.StatusOf(town.Index).ToString()!="Loaded"){Note(w,"shelf=unknown reason=town");return;}
     var houses=town.Buildings.Where(x=>x.Key==lane.Counter).Take(2).ToArray();
     var sellers=w.Squads.All.Where(x=>x.HomeBuilding?.Key==lane.Counter||x.Shop?.Building==lane.Counter).Take(2).ToArray();
     if(houses is not [var home]||home.BuildingId!=Building||w.Fixtures.IsDestroyed(home)||
        p.Data.FactionId(p.Data.LevelOwnerOf(home,p.Data.FactionOfSite(town.Index)))!=Owner||
        !active.Contains(WorldLayout.ZoneOf(home.Position.X,home.Position.Z))||
        sellers is not [var vendor]||vendor.HomeBuilding?.Key!=lane.Counter||vendor.Shop is not {} shop||shop.Building!=lane.Counter||
        vendor.Town!=town.Index||vendor.TemplateId!=Template||vendor.ShopOwner is not null||vendor.Faction==w.Player.Faction||
        p.Data.FactionId(vendor.Faction)!=Owner){Note(w,"shelf=unknown reason=home-shop-owner");return;}
     var id=vendor.Leader;
     if(id.IsNone||!w.Characters.TryResolveNext(id,out var si)||w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false}} seller||
        seller.Faction!=vendor.Faction||seller.DiedTick>=0||!w.Characters.IsAlive(id)||seller.RecordId!=SellerRecord||
        seller.Save?.Source is not {} src||src.Handle!=lane.Seller||src.RecordId!=SellerRecord||src.OwnerFactionId!=Owner||
        src.Platoon.FileName!=lane.ActorFile||!src.IsLeader||
        w.Squads.All.SelectMany(s=>s.Members).Distinct().Count(c=>w.Characters.TryResolveNext(c,out int at)&&w.Characters.Cold(at)?.Save?.Source?.Handle==lane.Seller)!=1||
        !active.Contains(WorldLayout.ZoneOf(w.Characters.Next[si].Position.X,w.Characters.Next[si].Position.Z))){
        Note(w,"shelf=unknown reason=original-seller-unknown");return;}
     bool awake=!CarrySystem.Asleep(w.Characters,si);
     bool eligible=awake&&!seller.Medical.Incapacitated&&!seller.InCombat&&!seller.IsImprisoned&&!seller.FormerVendor&&!shop.VendorAway;
     var refs=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
     var cloth=new List<(string Key,ItemInstance Lot,string Variant)>();var keys=shop.Containers.ToArray();
     if(keys.Length is <1 or >128||keys.Distinct(StringComparer.Ordinal).Count()!=keys.Length){Note(w,"shelf=unknown reason=container-list");return;}
     foreach(var key in keys){
       if(!key.StartsWith(lane.Counter+"/",StringComparison.Ordinal)||w.Fixtures.Find(key) is not {Contents:{} g} f||f.Owner!=vendor.Faction||
          !active.Contains(WorldLayout.ZoneOf(f.Position.X,f.Position.Z))||ReferenceEquals(g,shop.Stock)||g.Backpack is not null||!refs.Add(g)){
          Note(w,"shelf=unknown reason=physical-grid-owner-or-alias");return;}
       foreach(var lot in g.Items){
         if(lot.Quantity<=0||!items.Add(lot)||items.Count>8192){Note(w,"shelf=unknown reason=physical-lot");return;}
         if(Cloth(lot))cloth.Add((key,lot,Variant(lot)));
       }
     }
     var groups=cloth.GroupBy(x=>x.Variant,StringComparer.Ordinal).Select(gr=>(Variant:gr.Key,Qty:gr.Sum(x=>(long)x.Lot.Quantity))).ToArray();
     var identity=D(JsonSerializer.Serialize(cloth.Select(x=>FormattableString.Invariant($"{x.Key}|{x.Lot.Section}|{x.Lot.X}|{x.Lot.Y}|{x.Lot.Quantity}|{x.Variant}")).Order(StringComparer.Ordinal)));
     seenStock=true;
     string groupsText=groups.Length==0?"none":string.Join(",",groups.OrderBy(g=>g.Variant,StringComparer.Ordinal).Select(g=>$"{D(g.Variant)}:{g.Qty}"));
     string window="unknown-no-preexisting", priced="unknown", range="unknown";
     var seat=w.Players.Seats[0];
     var buyerIds=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(c=>w.Characters.TryResolveNext(c,out int at)&&
       w.Characters.Cold(at) is {IsPlayer:true,RecordId:BuyerRecord,Save.Source:{}} row&&row.Save!.Source!.Handle==BuyerHand).Take(2).ToArray();
     if(buyerIds is [var buyer]&&w.Characters.TryResolveNext(buyer,out var bi)){
       var a=w.Characters.Next[bi].Position;var b=w.Characters.Next[si].Position;
       range=FormattableString.Invariant($"{Math.Sqrt(Math.Pow(a.X-b.X,2)+Math.Pow(a.Z-b.Z,2)):F1}/{Math.Abs(a.Y-b.Y):F2}");
       if(NativeWindowAccess()&&w.SystemOf<TradeSystem>() is {} trade&&Windows!.GetValue(trade) is IList {Count:>0} mounted&&mounted[0] is {} native&&
          Open!.GetValue(native) is true&&ReferenceEquals(Seat!.GetValue(native),seat)&&View!.GetValue(native) is TradeView {Held:null} view&&
          view.Customer==buyer&&view.Trader==id&&view.PlayerMoney==w.Player.Money&&view.ShopMoney==vendor.Money){
         window="matched-existing-mount-visual-render-unverified";
         if(Projection!.GetValue(shop) is Inventory projection&&!refs.Contains(projection)&&groups is [var variant]&&view.Stock.Count<=2048){
           var exact=view.Stock.Where(row=>row.Record==Sku&&row.Material==Mat&&row.Index>=0&&row.Index<projection.Items.Count&&
             Cloth(projection.Items[row.Index])&&Variant(projection.Items[row.Index])==variant.Variant&&
             SameRow(row,projection.Items[row.Index])&&row.UnitPrice>0&&row.Price>0&&
             view.Stock.Count(other=>other.Index==row.Index||other.Token==row.Token)==1).ToArray();
           if(exact.Length>0){
              seenCachedWindow=true;
              priced=string.Join(",",exact.OrderBy(r=>r.Index).Select(r=>$"{r.Index}:{r.Quantity}:{r.UnitPrice}:{r.Price}"));
           }
         }
       }
     }
     Note(w,$"counter={lane.Counter} owner={Owner} seller={id} sellerOriginalHand=True awake={awake} nativeEligibleFlags={eligible} rangeXZ_Y={range} grids={refs.Count} clothGroups={groupsText} physicalDigest={identity} nativeWindow={window} nativeCachedRows_idx_qty_unit_total={priced} independentAgreement=unknown buyerCats={w.Player.Money} sellerCats={vendor.Money}");
   }
 }
}
