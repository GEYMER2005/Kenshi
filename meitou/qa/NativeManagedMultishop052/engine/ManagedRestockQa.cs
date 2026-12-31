using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Meitou.Data.Save;
using Meitou.Simulation.Saving;
using System.Runtime.CompilerServices;
using Meitou.Data.Fcs;
using Meitou.Data.Gameplay;
using Meitou.Data.Gameplay.Economy;
using Meitou.Data.World;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;

namespace Meitou.Simulation.Trading;

// Compile-gated detached permanent managed-enrollment pilot only. Initial physical supply and
// actual native paid terminal required once; later native due never auto-refills a known entity.
// No release registration, cold authority from externally verified named synthetic checkpoint.
public static class ManagedRestockQa
{
    sealed record Row(ItemInstance Token,int Quantity,string Section,int X,int Y,string Record,string Company,string Material,int Quality,int Charges,string Tags,string ModTag,string Crafter,string Colour,bool Rotated,FcsRecordType Type,int Function,int Level,int MaxCharges,StolenMark Mark,bool Death,bool Unique,bool Locked,int Width,int Height,int StackLimit,string Clan,string CrafterPlayers,string Uniform,Inventory? Contents,object? Lock);
    sealed record State(PopulationData Data,ProductionSystem Production,Machine Machine,TownBuilding Source,TownBuilding Home,TownFixture Declaration,Fixture Counter,Inventory Grid,CharacterId Carrier,CharacterId Seller,Squad CarrierTeam,Squad SellerTeam,Shop Shop,Inventory CarrierInventory,Inventory Worn,ItemInstance Unit,Row[] SourceRows,Row[] WornRows,Row[] GridRows,int Fills,long Due,long SellerCash,long CarrierCash,long PlayerCash);
    public sealed record Key(ulong Seller,string Town,string TownRecord,string Owner,string Home,string HomeRecord,string HomePosition,string Fixture,string FixtureRecord,string FixturePosition,int Width,int Height,string Template,string Sku,string Catalogue,string ResearchScope);
    sealed record PayArm(long Tick,CharacterId Buyer,Squad BuyerTeam,Inventory Bag,Dictionary<string,int> Before,long Cash,long SellerCash,long Quote,string Variant,State Supply);
    sealed class Genesis{public required Squad Seller;public required Shop Shop;public required string Record;public int Units;public bool Invalid;public HashSet<ItemInstance> Items=new(ReferenceEqualityComparer.Instance);}
    sealed class Lane{public Dictionary<int,Genesis> Genesis=new();public State? Pending;public PayArm? Payment;public TradeSale? Candidate;public bool Conflict;public int Issued,Skipped,Ambiguous,HomeBlocked,EmptyBlocked,Foreign;public string Reason="none";public string? LatestPaidLot;public string? LastLot,FirstPaidLot;public HashSet<string> Used=new(StringComparer.Ordinal);public Key? Enrolled;public bool Quarantined,GenerationLost;public Squad? SellerRef;public Shop? ShopRef;public Fixture? FixtureRef;public long PaidPrice;public ulong PaidBuyer;public long LastDueTick=-1,LastDeadline=-1;}
    public sealed class PaymentObserver:ITickSystem,ITradeObserver,IItemCreatedObserver
    {
        public void Created(World w,in ItemCreated item)
        {
            if(w.Saved is not null||item.Kind!=ItemCreatedKind.ShopStock||w.Squads.Find(item.Squad) is not {} st||st.Shop is not {Fills:1,Building:not null} shop||item.Item.Quantity<=0)return;
            var registry=Registries.GetOrCreateValue(w);if(KeyFor(w,st) is not {} anchor)return;
            if(!registry.Candidates.TryGetValue(anchor,out var lane)){if(registry.Candidates.Count>=16)return;lane=new Lane();registry.Candidates.Add(anchor,lane);}
            if(!lane.Genesis.TryGetValue(st.Id,out var g))
            {if(lane.Genesis.Count>=16)return;g=new(){Seller=st,Shop=shop,Record=item.Item.Record};lane.Genesis.Add(st.Id,g);}
            if(!ReferenceEquals(g.Seller,st)||!ReferenceEquals(g.Shop,shop)||g.Record!=item.Item.Record||g.Items.Count>=256||!g.Items.Add(item.Item)||!Plain(item.Item)||g.Units>10000-item.Item.Quantity){g.Invalid=true;return;}g.Units+=item.Item.Quantity;
        }
        public void Traded(World w,in TradeSale sale)
        {
            if(!Registries.TryGetValue(w,out var r)||r.Armed is not {} lane||lane.Payment is not {} a)return;
            if(lane.Candidate is not null){lane.Conflict=true;return;}lane.Candidate=sale;
            var p=a.Supply;
            if(sale.Tick!=a.Tick||w.Tick!=a.Tick||sale.Kind!=TradeSaleKind.WindowBuy||!sale.Delivered||sale.Units!=1||sale.Buyback||sale.Record!=p.Unit.Record||sale.Price!=a.Quote||sale.Buyer.Character!=a.Buyer||sale.Buyer.Squad!=a.BuyerTeam.Id||sale.Buyer.Faction!=w.Player.Faction||sale.Seller.Character!=p.Seller||sale.Seller.Squad!=p.SellerTeam.Id||sale.Seller.Faction!=p.SellerTeam.Faction||sale.Site!=""||!PayCuts(w,a,false))lane.Conflict=true;
        }
    }
    readonly record struct Anchor(ulong Seller,string Home);
    sealed class ManagedRegistry
    {
        public readonly Dictionary<Anchor,Lane> Candidates=[];
        public readonly Dictionary<string,Lane> Homes=new(StringComparer.Ordinal);
        public readonly HashSet<string> UsedLots=new(StringComparer.Ordinal);
        public Lane? Armed;
        public int DueLookups,DueHits;
    }
    static readonly ConditionalWeakTable<World,ManagedRegistry> Registries=new();
    static Anchor? KeyFor(World w,Squad st)
    {
        if(w.Characters.IsAlive(st.Leader)&&w.Characters.Cold(st.Leader.Slot) is {} c&&!c.LastingId.IsNone&&w.LastingIds.Find(c.LastingId)==st.Leader&&ReferenceEquals(w.Squads.Find(st.Id),st)&&st.HomeBuilding is {} h)return new(c.LastingId.Value,h.Key);
        return null;
    }
    static Lane? Find(World w,Squad st)=>Registries.TryGetValue(w,out var r)&&KeyFor(w,st) is {} k&&r.Candidates.TryGetValue(k,out var l)?l:null;
    static Lane? ByHome(World w,string key)=>Registries.TryGetValue(w,out var r)&&r.Homes.TryGetValue(key,out var l)?l:null;
    public static (int Issued,int Skipped,int Ambiguous,string Reason,bool Enrolled,long Due,long Prior) Status(World w,Squad seller)=>Find(w,seller) is {} l?(l.Issued,l.Skipped,l.Ambiguous,l.Reason,l.Enrolled!=null,l.LastDueTick,l.LastDeadline):(0,0,0,"absent",false,-1,-1);
    public static (int Candidates,int Enrolled,int Nonces,int DueLookups,int DueHits) Counts(World w)=>Registries.TryGetValue(w,out var r)?(r.Candidates.Count,r.Homes.Count,r.UsedLots.Count,r.DueLookups,r.DueHits):(0,0,0,0,0);
    static Row[] Rows(Inventory g)=>g.Items.Select(i=>new Row(i,i.Quantity,i.Section,i.X,i.Y,i.Record,i.CompanyId,i.MaterialId,BitConverter.SingleToInt32Bits(i.Quality),BitConverter.SingleToInt32Bits(i.Charges),i.Tags,i.ModTag,i.Crafter,i.ColourId,i.Rotated,i.Type,i.ItemFunction,i.Level,BitConverter.SingleToInt32Bits(i.MaxCharges),i.Mark,i.Death,i.Unique,i.IsLocked,i.Width,i.Height,i.StackLimit,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Contents,i.Lock)).ToArray();
    static bool Catalogue(PopulationData d,World w,Squad s,SquadTemplate template,string sku,bool verifyTable=false)
    {
        if(!template.HasShop||template.Id!=s.TemplateId||d.Db.Find(template.Id) is not {} record||record.GetReferences("special items").Count!=0||record.GetReferences("special map items").Count!=0)return false;
        var links=ShopFiller.VendorLinks(template,d.Db.Find(d.FactionRecord(s.Faction).Id));if(links is not [var link]||link.V0<=0||d.Db.Find(link.Id) is not {Type:FcsRecordType.VendorList} list)return false;
        // Exact singleton raw ordinary item catalogue; reject all other declared references,
        // even those native decode would silently skip as malformed.
        if(list.GetReferences("items") is not [var entry]||entry.TargetStringId!=sku||list.ToFcsRecord().References.Any(r=>r.Key!="items"&&r.Value.Count!=0))return false;
        var v=VendorList.From(d.Db,list);var f=d.Db.Find(d.FactionRecord(s.Faction).Id);if(f is null||f.GetReferences("forbidden items").Any(x=>x.TargetStringId==sku)||TradeCulture.From(d.Db,d.FactionRecord(s.Faction).TradeCulture) is {} culture&&culture.Forbidden.Contains(sku))return false;
        return v.MoneyItemProb==0&&v.MoneyItemMin==0&&v.MoneyItemMax==0&&v.Entries is [var e]&&e.Id==sku&&e.Type==FcsRecordType.Item&&e.Weight>0&&(!verifyTable||w.VendorTables.Fetch(d,v,s.Faction).Entries.SequenceEqual(v.Entries))&&d.Items.Info(sku) is {Function:0,Charges:1};
    }
    static string Pos(Vector3 v)=>$"{BitConverter.SingleToInt32Bits(v.X)}:{BitConverter.SingleToInt32Bits(v.Y)}:{BitConverter.SingleToInt32Bits(v.Z)}";
    static string Canonical(Meitou.Data.GameRecord r)
    {
        var f=r.ToFcsRecord();
        return JsonSerializer.Serialize(new{f.StringId,f.RecordType,Ints=f.Ints.OrderBy(x=>x.Key,StringComparer.Ordinal),Floats=f.Floats.OrderBy(x=>x.Key,StringComparer.Ordinal),Bools=f.Bools.OrderBy(x=>x.Key,StringComparer.Ordinal),Strings=f.Strings.OrderBy(x=>x.Key,StringComparer.Ordinal),Refs=f.References.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>new{x.Key,Items=x.Value.Select(y=>new{y.TargetStringId,y.Value0,y.Value1,y.Value2})})});
    }
    static Key? KeyOf(World w,PopulationData d,Squad st,Shop shop,TownBuilding home,TownFixture declaration,Fixture fixture,string sku)
    {
        if((uint)st.Faction>=(uint)d.Factions.Count||w.Characters.Cold(st.Leader.Slot) is not {} seller||seller.LastingId.IsNone||w.LastingIds.Find(seller.LastingId)!=st.Leader||d.Db.Find(st.TemplateId) is not {} tr||!Catalogue(d,w,st,SquadTemplate.From(tr),sku)||d.Db.Find(d.FactionRecord(st.Faction).Id) is not {} fr||d.Db.Find(sku) is not {} sr)return null;
        var template=SquadTemplate.From(tr);var links=ShopFiller.VendorLinks(template,fr);if(links is not [var link]||d.Db.Find(link.Id) is not {} lr||d.Sites.Where(t=>t.Index==shop.Terms.Site&&t.Buildings.Any(b=>ReferenceEquals(b,home))).Take(2).ToArray() is not [var town])return null;
        var culture=d.FactionRecord(st.Faction).TradeCulture.Select(x=>d.Db.Find(x.Id)).ToArray();if(culture.Any(x=>x is null))return null;
        var parts=new[]{Canonical(tr),Canonical(lr),Canonical(fr),Canonical(sr)}.Concat(culture.Select(x=>Canonical(x!)));
        var hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("\n",parts))));
        return new(seller.LastingId.Value,town.InstanceId,town.Record.Id,fr.StringId,home.Key,home.BuildingId,Pos(home.Position),fixture.Id,fixture.RecordId,Pos(fixture.Position),declaration.StorageWidth,declaration.StorageHeight,st.TemplateId,sku,hash,"ordinary-item-only/no-blueprint-map-research");
    }
    static bool Known(World w,Key k,Squad st,Shop shop)
    {
        // Both independently stable anchors required. A different actor at the same building or same
        // actor at another business is not silently enrolled. No guessed faction/name fallback.
        if(shop.Building!=k.Home||st.HomeBuilding?.Key!=k.Home||w.Characters.Cold(st.Leader.Slot) is not {} c||c.LastingId.Value!=k.Seller||w.LastingIds.Find(c.LastingId)!=st.Leader||!ReferenceEquals(w.Squads.Find(st.Id),st)||!st.Members.Contains(st.Leader))return false;
        return true;
    }
    static bool Exact(World w,PopulationData d,Lane lane,Squad st,Shop shop)
    {
        if(lane.Quarantined||lane.Enrolled is not {} k||!Known(w,k,st,shop)||!ReferenceEquals(lane.SellerRef,st)||!ReferenceEquals(lane.ShopRef,shop)||!ReferenceEquals(st.Shop,shop)||st.HomeBuilding is not {} home||home.Fixtures.Where(x=>x.HoldsShopStock).ToArray() is not [var declared]||!declared.SellsToShoppers||shop.Containers is not [var key]||key!=k.Fixture||key!=declared.Id||w.Fixtures.Find(key) is not {} fixture||!ReferenceEquals(fixture,lane.FixtureRef)||fixture.Owner!=st.Faction||fixture.Site!=shop.Terms.Site||fixture.Building!=home.Key||fixture.Contents is not {} grid||grid.Width!=declared.StorageWidth||grid.Height!=declared.StorageHeight||fixture.Kind!=FixtureKind.Container||fixture.Lock is {EffectivelyLocked:true}||shop.UsesBags||shop.View.Pending||shop.Fills!=1||KeyOf(w,d,st,shop,home,declared,fixture,k.Sku)!=k)return false;
        return w.Characters.HighWater<=256&&Enumerable.Range(0,w.Characters.HighWater).All(i=>!ReferenceEquals(w.Characters.Cold(i)?.Inventory,grid)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,grid))&&w.Fixtures.All.Take(65).Count()<=64&&w.Machines.All.Take(65).Count()<=64&&w.Squads.All.Take(65).Count()<=64&&grid.Items.Count<=256&&grid.Items.All(i=>i.Record==k.Sku&&Plain(i))&&w.Fixtures.All.Count(f=>ReferenceEquals(f.Contents,grid))==1&&w.Machines.All.All(m=>!ReferenceEquals(m.Storage,grid))&&w.Squads.All.All(s=>!ReferenceEquals(s.Shop?.Stock,grid));
    }
    static bool ExactSafe(World w,PopulationData d,Lane lane,Squad st,Shop shop)
    {
        try{return Exact(w,d,lane,st,shop);}
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or NullReferenceException or KeyNotFoundException or JsonException or NotSupportedException or OverflowException or IndexOutOfRangeException){return false;}
    }
    static bool Plain(ItemInstance i)=>i.Type==FcsRecordType.Item&&i.ItemFunction==0&&i.Quantity>0&&i.Charges==1&&i.MaxCharges==1&&i.Contents is null&&i.Mark==StolenMark.None&&!i.Death&&!i.Unique&&!i.IsLocked&&i.Lock is null;
    static string Variant(ItemInstance i)=>JsonSerializer.Serialize(new{i.Record,i.Type,i.ItemFunction,i.Level,Quality=BitConverter.SingleToInt32Bits(i.Quality),Charge=BitConverter.SingleToInt32Bits(i.Charges),MaxCharge=BitConverter.SingleToInt32Bits(i.MaxCharges),i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Mark,i.Death,i.Unique,i.IsLocked,i.Width,i.Height,i.StackLimit});
    static Dictionary<string,int>? Tally(Inventory g)
    {if(g.Items.Count>256)return null;var d=new Dictionary<string,int>();foreach(var i in g.Items){if(!Plain(i))return null;var k=Variant(i);d[k]=d.GetValueOrDefault(k)+i.Quantity;}return d;}
    static bool BagDelta(Dictionary<string,int> old,Dictionary<string,int> now,string k)
    {var expected=new Dictionary<string,int>(old);expected[k]=expected.GetValueOrDefault(k)+1;return expected.Count==now.Count&&expected.All(x=>now.GetValueOrDefault(x.Key)==x.Value);}
    static bool PayCuts(World w,PayArm a,bool terminal)
    {
        var p=a.Supply;if(w.Characters.Cold(a.Buyer.Slot) is not {IsPlayer:true} c||!ReferenceEquals(c.Inventory,a.Bag)||c.SquadId!=a.BuyerTeam.Id||c.Faction!=w.Player.Faction||!ReferenceEquals(w.Squads.Find(a.BuyerTeam.Id),a.BuyerTeam)||a.BuyerTeam.OwnPurse||!ReferenceEquals(w.Squads.Find(p.SellerTeam.Id),p.SellerTeam)||!ReferenceEquals(p.SellerTeam.Shop,p.Shop)||!ReferenceEquals(w.Fixtures.Find(p.Counter.Id),p.Counter)||!ReferenceEquals(p.Counter.Contents,p.Grid)||w.Player.Money!=a.Cash-a.Quote||p.SellerTeam.Money!=a.SellerCash+a.Quote||p.CarrierTeam.Money!=p.CarrierCash||!Rows(p.Machine.Storage!).SequenceEqual(p.SourceRows)||!Rows(p.Worn).SequenceEqual(p.WornRows)||Tally(a.Bag) is not {} now||!BagDelta(a.Before,now,a.Variant)||a.Bag.Items.Contains(p.Unit))return false;
        return terminal?p.Grid.Items.Count==0&&p.Shop.Stock.Items.Count==0:p.Shop.Stock.Items.Count==0&&p.Grid.Items.Count is 0 or 1;
    }
    public static bool ArmEnrollment(World w,CharacterId buyer,CharacterId seller)
    {
        if(!Registries.TryGetValue(w,out var registry)||registry.Armed!=null||w.Characters.Cold(seller.Slot) is not {} sc||w.Squads.Find(sc.SquadId) is not {} ss||Find(w,ss) is not {} lane||lane.Payment!=null||lane.Pending is not {} p||!w.Characters.IsAlive(buyer)||w.Characters.Cold(buyer.Slot) is not {IsPlayer:true,Inventory:{} bag} c||w.Squads.Find(c.SquadId) is not {} bt||bt.OwnPurse||bt.Members.Count!=1||bt.Leader!=buyer||c.Faction!=w.Player.Faction||w.Characters.Cold(p.Seller.Slot)?.LastingId.IsNone!=false||c.LastingId.IsNone||p.Grid.Items is not [var sole]||!ReferenceEquals(sole,p.Unit)||p.Unit.Quantity!=1||p.SellerTeam.Shop!=p.Shop||DailyRestock.Due(w,p.Shop)||w.SystemOf<TradeSystem>()?.PublishTrade() is not {} view||view.Customer!=buyer||view.Trader!=p.Seller||view.Stock is not [var row]||row.Record!=p.Unit.Record||row.ModTag!=p.Unit.ModTag||row.Quantity!=1||row.UnitPrice<=0||row.UnitPrice>w.Player.Money||p.Shop.Stock.Items is not [var windowItem]||Variant(windowItem)!=Variant(p.Unit)||Tally(bag) is not {} tally||tally.ContainsKey(Variant(p.Unit))||!Rows(p.Machine.Storage!).SequenceEqual(p.SourceRows)||!Rows(p.Worn).SequenceEqual(p.WornRows)||p.CarrierTeam.Money!=p.CarrierCash)return false;
        registry.Armed=lane;lane.Payment=new(w.Tick,buyer,bt,bag,tally,w.Player.Money,p.SellerTeam.Money,row.UnitPrice,Variant(p.Unit),p);lane.Candidate=null;lane.Conflict=false;lane.Reason="payment-armed";return true;
    }
    public static bool SealEnrollment(World w)
    {
        if(!Registries.TryGetValue(w,out var registry)||registry.Armed is not {} lane||lane.Payment is not {} a)return false;lane.Payment=null;registry.Armed=null;
        if(lane.Conflict||lane.Candidate is not {} sale||w.Tick!=a.Tick+1||!PayCuts(w,a,true)||KeyOf(w,a.Supply.Data,a.Supply.SellerTeam,a.Supply.Shop,a.Supply.Home,a.Supply.Declaration,a.Supply.Counter,a.Supply.Unit.Record) is not {} key){lane.Reason="payment-denied";return false;}
        var p=a.Supply;if((registry.Homes.TryGetValue(key.Home,out var existingLane)&&!ReferenceEquals(existingLane,lane))||registry.Homes.Values.Any(l=>!ReferenceEquals(l,lane)&&l.Enrolled is {} old&&(old.Seller==key.Seller||old.Fixture==key.Fixture))||lane.Enrolled is {} existing&&existing!=key){lane.Reason="payment-scope-changed";return false;}registry.Homes[key.Home]=lane;lane.Enrolled=key;lane.SellerRef=p.SellerTeam;lane.ShopRef=p.Shop;lane.FixtureRef=p.Counter;lane.FirstPaidLot??=p.Unit.ModTag;lane.LatestPaidLot=p.Unit.ModTag;lane.PaidPrice=sale.Price;lane.PaidBuyer=w.Characters.Cold(a.Buyer.Slot)!.LastingId.Value;lane.Pending=null;lane.Reason="enrolled-paid-physical";return true;
    }
    static bool Actor(World w,CharacterId id,Squad team)
        =>w.Characters.IsAlive(id)&&w.Characters.TryResolveNext(id,out var slot)&&w.Characters.Cold(slot) is {IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,SlaveOwner:<0,SlaveState:0} c&&c.DiedTick<0&&c.SquadId==team.Id&&c.Faction==team.Faction&&c.Medical is not ({Dead:true} or {Incapacitated:true})&&c.OrderQueue.Count==0&&c.Jobs.Count==0&&c.Carrying.IsNone&&c.CarriedBy.IsNone&&team.Members.Count==1&&team.Leader==id&&team.Members[0]==id&&ReferenceEquals(w.Squads.Find(team.Id),team);
    static bool Scope(World w,PopulationData d,ProductionSystem prod,Machine machine,TownBuilding source,TownBuilding home,TownFixture declared,Fixture target,CharacterId carrier,CharacterId seller,Squad ct,Squad st,Shop shop,Inventory root,Inventory worn,ItemInstance unit)
    {
        if(!Actor(w,carrier,ct)||!Actor(w,seller,st)||ct==st||ct.Faction!=st.Faction||w.Players.Of(st.Faction)!=null||st.Faction==w.Player.Faction||!ReferenceEquals(st.Shop,shop)||!ReferenceEquals(st.Ai?.OwnHome??st.HomeBuilding,home)||shop.Building!=home.Key||shop.UsesBags||shop.View.Live||shop.View.Pending||shop.Stock.Items.Count!=0||home.Fixtures.Where(f=>f.HoldsShopStock).ToArray() is not [var sole]||!ReferenceEquals(sole,declared)||!declared.SellsToShoppers||shop.Containers is not [var key]||key!=declared.Id||w.Squads.All.Count(s=>ReferenceEquals(s.Ai?.OwnHome??s.HomeBuilding,home))!=1)return false;
        if(!ReferenceEquals(w.SystemOf<ProductionSystem>(),prod)||!ReferenceEquals(w.Machines.Find(machine.Site),machine)||!machine.Data.IsStorage||prod.TownGoods(machine.Site) is not {} sg||sg.Owner!=st.Faction||sg.Building!=source.Key||sg.RecordId!=source.BuildingId||sg.Position!=source.Position||source.Key==home.Key||machine.Storage is not {} src||target.Contents is not {} grid||!ReferenceEquals(w.Fixtures.Find(key),target)||target.Site!=shop.Terms.Site||target.Site!=st.Town||target.Owner!=st.Faction||target.Position!=declared.Position||!ReferenceEquals(w.Characters.Cold(carrier.Slot)?.Inventory,root)||!ReferenceEquals(root.Backpack?.Contents,worn)||!Deposit.Valid(new(src,root,worn,target,declared,home.Key,st.Faction,unit.Record)))return false;
        if(w.Characters.HighWater>256||w.Squads.All.Take(65).Count()>64||w.Machines.All.Take(65).Count()>64||w.Fixtures.All.Take(65).Count()>64)return false;
        if(w.Machines.All.Count(m=>ReferenceEquals(m.Storage,src))!=1||w.Machines.All.Any(m=>ReferenceEquals(m.Storage,grid)||ReferenceEquals(m.Storage,worn)||ReferenceEquals(m.Storage,root))||w.Fixtures.All.Count(f=>ReferenceEquals(f.Contents,grid))!=1||w.Fixtures.All.Any(f=>ReferenceEquals(f.Contents,src)||ReferenceEquals(f.Contents,worn)||ReferenceEquals(f.Contents,root))||w.Squads.All.Any(s=>ReferenceEquals(s.Shop?.Stock,src)||ReferenceEquals(s.Shop?.Stock,grid)||ReferenceEquals(s.Shop?.Stock,root)||ReferenceEquals(s.Shop?.Stock,worn)))return false;
        var at=w.Characters.Next[carrier.Slot].Position;var sellAt=w.Characters.Next[seller.Slot].Position;
        if(Vector3.Distance(at,source.Position)>18||Vector3.Distance(at,target.Position)>18||Vector3.Distance(sellAt,target.Position)>55||w.Characters.Next[carrier.Slot].Task!=(byte)CharacterTask.Idle||!w.Walkability.IsOnSurface(at.X,at.Z,at.Y)||w.Walkability.InteriorNear(at,4)!=null)return false;
        return Enumerable.Range(0,w.Characters.HighWater).Count(i=>ReferenceEquals(w.Characters.Cold(i)?.Inventory,root))==1&&Enumerable.Range(0,w.Characters.HighWater).All(i=>!ReferenceEquals(w.Characters.Cold(i)?.Inventory,src)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory,grid)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory,worn)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,src)&&!ReferenceEquals(w.Characters.Cold(i)?.Inventory?.Backpack?.Contents,grid));
    }
    public static bool Deliver(World w,PopulationData d,ProductionSystem prod,Machine machine,TownBuilding source,TownBuilding home,TownFixture declared,Fixture target,CharacterId carrier,CharacterId seller,ItemInstance unit)
    {
        if(w.Saved is not null||!Registries.TryGetValue(w,out var registry)||registry.Armed!=null||!w.Characters.IsAlive(seller)||w.Characters.Cold(seller.Slot) is not {} sellerCold||w.Squads.Find(sellerCold.SquadId) is not {} sellerTeam||Find(w,sellerTeam) is not {} lane)return false;if(registry.Homes.TryGetValue(home.Key,out var oldHome)&&!ReferenceEquals(oldHome,lane)||registry.Homes.Values.Any(l=>!ReferenceEquals(l,lane)&&l.Enrolled is {} key&&(key.Seller==sellerCold.LastingId.Value||key.Fixture==target.Id)))return false;if(lane.Issued>=16||lane.Quarantined||lane.Pending!=null||lane.Payment!=null||lane.Issued>0&&lane.Enrolled is null||registry.UsedLots.Count>=256||registry.UsedLots.Contains(unit.ModTag)||string.IsNullOrEmpty(unit.ModTag)){lane.Reason="already-issued";return false;}
        if(w.Characters.Cold(carrier.Slot) is not {Inventory:{} root} c||root.Backpack?.Contents is not {} worn||w.Squads.Find(c.SquadId) is not {} ct||w.Characters.Cold(seller.Slot) is not {} m||w.Squads.Find(m.SquadId) is not {} st||st.Shop is not {} shop||machine.Storage is not {} src||target.Contents is not {} grid||shop.Fills!=1||DailyRestock.Due(w,shop)||d.Db.Find(st.TemplateId) is not {} rec||!Catalogue(d,w,st,SquadTemplate.From(rec),unit.Record,true)||lane.Enrolled is not null&&!ExactSafe(w,d,lane,st,shop)||!Scope(w,d,prod,machine,source,home,declared,target,carrier,seller,ct,st,shop,root,worn,unit)||src.Items.Count(x=>ReferenceEquals(x,unit))!=1||worn.Items.Count!=0||lane.LastLot is {} last&&(src.Items.Any(i=>i.ModTag==last)||grid.Items.Any(i=>i.ModTag==last)||worn.Items.Any(i=>i.ModTag==last))||grid.Items.Any(i=>i.Record!=unit.Record||i.Type!=FcsRecordType.Item||i.ItemFunction!=0||i.Charges!=1||i.MaxCharges!=1||i.Contents is not null||i.Mark!=StolenMark.None||i.Unique||i.Death||i.IsLocked||i.Lock is not null)){lane.Reason="not-qualified";return false;}
        if(lane.Enrolled is null&&(!lane.Genesis.TryGetValue(st.Id,out var genesis)||genesis.Invalid||!ReferenceEquals(genesis.Seller,st)||!ReferenceEquals(genesis.Shop,shop)||genesis.Record!=unit.Record||genesis.Units<=0||grid.Items.Sum(i=>i.Quantity)!=genesis.Units)){lane.Reason="native-genesis-missing";return false;}
        long cash=st.Money,port=ct.Money,player=w.Player.Money;var before=Rows(grid);var sourceRow=Rows(src).Single(r=>ReferenceEquals(r.Token,unit));var remainder=Rows(src).Where(r=>!ReferenceEquals(r.Token,unit)).ToArray();int fills=shop.Fills;long due=shop.NextRestockTick;
        var transfer=new Deposit.Scope(src,root,worn,target,declared,home.Key,st.Faction,unit.Record);
        var pick=Deposit.Prepare(transfer,unit,false,cash,port,player);
        if(pick is null||!Deposit.Execute(pick,st.Money,ct.Money,w.Player.Money)||!Rows(src).SequenceEqual(remainder)||worn.Items.Single()!=unit||!Rows(grid).SequenceEqual(before)){lane.Reason="pickup-denied";return false;}
        var put=Deposit.Prepare(transfer,unit,true,cash,port,player);
        if(put is null||!Deposit.Execute(put,st.Money,ct.Money,w.Player.Money)||!Rows(src).SequenceEqual(remainder)||worn.Items.Count!=0||!grid.Items.Contains(unit)||!Rows(grid).Where(r=>!ReferenceEquals(r.Token,unit)).SequenceEqual(before)||Rows(grid).Single(r=>ReferenceEquals(r.Token,unit))!=sourceRow with{Section=unit.Section,X=unit.X,Y=unit.Y}||st.Money!=cash||ct.Money!=port||w.Player.Money!=player||shop.Fills!=fills||shop.NextRestockTick!=due){lane.Reason="deposit-denied";return false;}
        lane.Pending=new(d,prod,machine,source,home,declared,target,grid,carrier,seller,ct,st,shop,root,worn,unit,Rows(src),Rows(worn),Rows(grid),fills,due,cash,port,player);
        lane.Issued++;lane.Used.Add(unit.ModTag);registry.UsedLots.Add(unit.ModTag);lane.LastLot=unit.ModTag;lane.Reason="physical-receipt";return true;
    }
    static bool HomeIdentity(Key key,TownBuilding home)=>home.Key==key.Home&&home.BuildingId==key.HomeRecord&&Pos(home.Position)==key.HomePosition;
    static bool SellerIdentity(World w,Key key,Squad st,TownBuilding home)
        =>HomeIdentity(key,home)&&st.HomeBuilding?.Key==home.Key&&ReferenceEquals(w.Squads.Find(st.Id),st)&&st.Members.Contains(st.Leader)&&w.Characters.Cold(st.Leader.Slot) is {} c&&c.LastingId.Value==key.Seller&&w.LastingIds.Find(c.LastingId)==st.Leader;
    static bool ExactPhysicalHome(World w,PopulationData data,Lane lane,TownBuilding home,int site,out Fixture fixture)
    {
        fixture=null!;if(lane.Enrolled is not {} key||!HomeIdentity(key,home)||data.Sites.Where(t=>t.Index==site&&t.InstanceId==key.Town&&t.Record.Id==key.TownRecord&&t.Buildings.Any(b=>ReferenceEquals(b,home))).Take(2).Count()!=1||home.Fixtures.Where(f=>f.HoldsShopStock).ToArray() is not [var declared]||declared.Id!=key.Fixture||declared.RecordId!=key.FixtureRecord||Pos(declared.Position)!=key.FixturePosition||declared.StorageWidth!=key.Width||declared.StorageHeight!=key.Height||w.Fixtures.Find(key.Fixture) is not {} f||f.Kind!=FixtureKind.Container||f.Building!=key.Home||f.RecordId!=key.FixtureRecord||Pos(f.Position)!=key.FixturePosition||f.Site!=site||f.Contents is not {} grid||grid.Width!=key.Width||grid.Height!=key.Height)return false;
        if(!ReferenceEquals(f,lane.FixtureRef))return false;
        fixture=f;return true;
    }
    static void FlagForeign(Lane lane,string reason){if(lane.Foreign<int.MaxValue)lane.Foreign++;lane.Reason=reason;}
    static void QuarantineHome(Lane lane,bool empty,string reason)
    {
        lane.Quarantined=true;
        if(empty){if(lane.EmptyBlocked<int.MaxValue)lane.EmptyBlocked++;}else if(lane.HomeBlocked<int.MaxValue)lane.HomeBlocked++;
        lane.Reason=reason;
    }
    internal static void NoteShopGeneration(World w,PopulationData data,Squad st)
    {
        if(w.Settings.Server is not null||Find(w,st) is not {} lane||lane.GenerationLost||lane.Enrolled is not {} key||st.HomeBuilding is not {} home||!SellerIdentity(w,key,st,home))return;
        if(st.Shop is null||lane.ShopRef is not null&&!ReferenceEquals(lane.ShopRef,st.Shop)||data.Db.Find(st.TemplateId) is not {} record||!SquadTemplate.From(record).HasShop)
        {lane.GenerationLost=true;lane.Quarantined=true;lane.Reason="known-managed-shop-generation-lost";}
    }
    internal static bool ProtectHomeFill(World w,PopulationData data,Squad st,TownBuilding home)
    {
        if(w.Settings.Server is not null||ByHome(w,home.Key) is not {} lane||lane.Enrolled is not {} key||home.Key!=key.Home)return false;
        if(!SellerIdentity(w,key,st,home)||data.Sites.Count(t=>t.Index==st.Town&&t.InstanceId==key.Town&&t.Record.Id==key.TownRecord&&t.Buildings.Any(b=>ReferenceEquals(b,home)))!=1)
        {FlagForeign(lane,"home-fill-foreign-or-unresolved-seller");return false;}
        // This is the same authenticated business even if Shop was dropped, template is no longer
        // a trader, or fixture/owner scope is ambiguous. Do not clear, unlock, roll or mark HomeFilled.
        QuarantineHome(lane,false,"known-managed-alternate-home-fill-preserved");
        return true;
    }
    internal static bool ProtectEmptyHome(World w,PopulationData data,TownBuilding home,int site,int faction)
    {
        if(w.Settings.Server is not null||ByHome(w,home.Key) is not {} lane||lane.Enrolled is not {} key||home.Key!=key.Home)return false;
        Fixture fixture;
        try{if(!ExactPhysicalHome(w,data,lane,home,site,out fixture)){FlagForeign(lane,"empty-home-anchor-unresolved");return false;}}
        catch(Exception e) when(e is ArgumentException or InvalidOperationException or NullReferenceException or KeyNotFoundException or IOException){FlagForeign(lane,"empty-home-anchor-unresolved");return false;}
        // A distinct current durable proprietor is a new business; do not inherit old enrollment.
        // Absent/unknown proprietor or unexplained owner change of this exact physical anchor stays
        // quarantined. No stock or purse mutation, no new supply permission.
        var residents=w.Squads.All.Where(s=>s.HomeBuilding?.Key==home.Key||s.Ai?.OwnHome?.Key==home.Key||s.Shop?.Building==home.Key).Take(65).ToArray();
        if(residents.Length>64){FlagForeign(lane,"empty-home-resident-cap-unknown");return false;}
        if(residents.Any(s=>w.Characters.IsAlive(s.Leader)&&w.Characters.Cold(s.Leader.Slot) is {} c&&!c.LastingId.IsNone&&w.LastingIds.Find(c.LastingId)==s.Leader&&c.LastingId.Value!=key.Seller))
        {FlagForeign(lane,"empty-home-distinct-durable-resident");return false;}
        string? actualOwner=(uint)fixture.Owner<(uint)data.Factions.Count?data.FactionRecord(fixture.Owner).Id:null;
        QuarantineHome(lane,true,actualOwner==key.Owner&&faction==fixture.Owner?"known-managed-squadless-home-preserved":"known-managed-owner-ambiguous-home-preserved");
        return true;
    }
    internal static bool TrySkip(World w,PopulationData d,Squad st,Shop shop,SquadTemplate template,List<StockBox> boxes)
    {
        if(w.Saved is not null||!Registries.TryGetValue(w,out var registry)||!DailyRestock.Due(w,shop))return false;
        if(registry.DueLookups<int.MaxValue)registry.DueLookups++;
        if(Find(w,st) is not {} lane||lane.Enrolled is not {} key||!Known(w,key,st,shop))return false;
        if(registry.DueHits<int.MaxValue)registry.DueHits++;
        // Exact known managed entity: never roll/clear or set purse, even when inventory empty and
        // no fresh supplier. Ambiguous authority (but both stable anchors known) remains quarantined,
        // flagged, no physical manipulation and no new deliveries; unrelated business follows normal.
        bool exact=ExactSafe(w,d,lane,st,shop)&&boxes is [var box]&&ReferenceEquals(box.Fixture,lane.FixtureRef);
        if(lane.Skipped<int.MaxValue)lane.Skipped++;
        lane.LastDueTick=w.Tick;lane.LastDeadline=shop.NextRestockTick;
        if(!exact){lane.Quarantined=true;if(lane.Ambiguous<int.MaxValue)lane.Ambiguous++;}
        lane.Reason=exact?"managed-preserved":"known-managed-ambiguous-preserved";
        return true;
    }
}
