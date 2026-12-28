using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Items;
using Meitou.Simulation.Locks;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.Qa;

/// Isolated QA only; a player carrier demonstrates a native primitive, not autonomous supply.
public sealed class NativeDepotAnnexCargo052 : IMod
{
    const string Town="18205206-LEBAuthoredDepot052QA-INGAME", Zone="44.11", Owner="defaultEmpireFactionSID";
    const string SourceTown="155-rebirth-INGAME", Permit="QA-ANNEX-18205206-WHEAT-ONE";
    static readonly Vector3 Outside=new(55383.7f,988.8585f,-94834.414f);
    const long MaxCats=40;
    const string Parent="18205201-LEBAuthoredDepot052QA-INGAME", ParentRecord="18205205-LEBAuthoredDepot052QA.mod";
    const string FixtureId=Zone+":"+Parent+"/0", State=Parent+"-S23", Layout="LEB QA Depot", Record="654-gamedata.base";
    const string Sidecar="meitou container 0", CarrierRecord="1533661-rebirth.mod";
    const string EmptySeedSha256="7D3241739AB1B5B9D897F79ACC62AEF02D892FCEDB4CFEAA62C874C195C5A304";
    const string EmptySeedTree="D76BDC1C7F85A8763347B9442F5E256F9FABA601B7CFCADFBAC6760AA9267C2B";
    const string StockDemo="1913-gamedata.base", VendorDemo="43.11:12-Newwworld-INGAME";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_ANNEX_CARGO_"+k);
    static bool PlainDirectory(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Local(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1;
    static bool Alias(string? k,string basis)=>k is not null&&(k==basis||k==Zone+":"+basis);
    static bool VendorAlias(string? s)=>s==VendorDemo||s=="12-Newwworld-INGAME";
    static string SeedTree(string root)
    {
        if(!PlainDirectory(root))throw new IOException("redirected seed");
        var dirs=new Stack<string>();dirs.Push(root);
        var rows=new List<string>();
        while(dirs.Count>0)
        foreach(var path in Directory.EnumerateFileSystemEntries(dirs.Pop()))
        {
            var a=File.GetAttributes(path);
            if((a&FileAttributes.ReparsePoint)!=0)throw new IOException("redirected seed");
            if((a&FileAttributes.Directory)!=0){dirs.Push(path);continue;}
            if(rows.Count>=256)throw new IOException("unbounded seed");
            using var input=File.OpenRead(path);
            rows.Add(Path.GetRelativePath(root,path).Replace(Path.DirectorySeparatorChar,'/')+"|"+input.Length.ToString(CultureInfo.InvariantCulture)+"|"+Convert.ToHexString(SHA256.HashData(input)));
        }
        rows.Sort(StringComparer.Ordinal);return Hash(string.Join("\n",rows));
    }
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static string Hash(string s)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(s)));

    public void Initialize(ModContext ctx)
    {
        string? phase=Env("PHASE");
        if(phase is not ("warm" or "cold")||Env("PERMIT")!=Permit||Env("SKU")!=StockDemo||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} raw||!Path.IsPathFullyQualified(raw))return;
        var profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw));
        var parent=Path.GetDirectoryName(profile);
        var local=Path.TrimEndingDirectorySeparator(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
        if(parent is null||!string.Equals(Path.GetDirectoryName(parent),local,StringComparison.OrdinalIgnoreCase)||
           !Path.GetFileName(parent).StartsWith("Kenshi-DepotAnnexCargo052-Run-",StringComparison.Ordinal)||
           Path.GetFileName(profile)!="profile"||!PlainDirectory(parent)||!PlainDirectory(profile))return;
        string folder=Path.Combine(profile,"save");
        string save=Path.Combine(folder,phase=="warm"?"Bridge-QA-AnnexCargo052-Warm":"Bridge-QA-AnnexCargo052-Cold");
        string quick=Path.Combine(save,"quick.save");
        if(!PlainDirectory(folder)||!PlainDirectory(save)||!File.Exists(quick)||(File.GetAttributes(quick)&FileAttributes.ReparsePoint)!=0)return;
        if(Env("ACTOR")!=CarrierRecord)return;
        if(phase=="warm")
        {
            using var seed=File.OpenRead(quick);
            if(Convert.ToHexString(SHA256.HashData(seed))!=EmptySeedSha256||SeedTree(save)!=EmptySeedTree)return;
        }
        string? vendor=Env("VENDOR"), digest=Env("ROW_SHA256");
        long buyerCats=-1;
        if(phase=="warm"&&vendor!=VendorDemo)return;
        if(phase=="cold"&&(digest is null||!Regex.IsMatch(digest,@"^[A-F0-9]{64}$")||
           !long.TryParse(Env("BUYER_CATS"),NumberStyles.None,CultureInfo.InvariantCulture,out buyerCats)))return;
        ctx.AddSystem("leb052-native-annex-cargo-"+phase,_=>new Probe(ctx.Log,save,phase,StockDemo,CarrierRecord,vendor,digest,buyerCats),SystemAnchor.End);
    }

    static bool PlainGood(ItemInstance x)=>!x.Unique&&!x.Death&&!x.IsLocked&&!x.LockedOn&&x.Lock is null&&x.Contents is null&&
        x.Mark.Equals(StolenMark.None)&&x.Width>0&&x.Height>0&&float.IsFinite(x.Quality)&&
        x.Record==StockDemo&&x.Type==FcsRecordType.Item&&x.ItemFunction==0&&x.Charges==1&&x.MaxCharges==1&&x.ChargeFraction is null&&x.LimbDamage==0&&x.LimbWear==0&&x.LimbStun==0;
    static string Identity(ItemInstance x)=>JsonSerializer.Serialize(new{ x.Record,x.Type,x.MaterialId,x.CompanyId,x.ColourId,
        x.Tags,x.ModTag,x.Level,x.Quality,x.Crafter,x.CrafterClan,x.CrafterPlayers,x.Uniform,x.ItemFunction,
        x.Width,x.Height,x.StackLimit,x.Charges,x.MaxCharges });
    static ItemInstance[] Goods(Inventory g,string sku)=>g.All().Where(x=>x.Record==sku).Take(129).ToArray();

    sealed record Depot(Fixture Fixture,Inventory Grid,Fixture Door);
    static Depot? Find(World w)
    {
        if(w.SystemOf<PopulationSystem>()?.Data is not {} pd||
           pd.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [{ } town])return null;
        int city=pd.FactionOfSite(town.Index);
        if(city<0||city==w.Player.Faction||pd.FactionId(city)!=Owner||
           town.Buildings.Where(h=>(Alias(h.Key,Parent)||Alias(h.RuntimeKey,Parent))&&h.BuildingId==ParentRecord)
              .Take(2).ToArray() is not [{ } home]||!home.HasInterior||home.IsShop||
           home.InteriorLayout!=Layout||!string.IsNullOrEmpty(home.ResidentsTemplate)||
           pd.LevelOwnerOf(home,city)!=city||w.Fixtures.IsDestroyed(home))return null;
        var zone=WorldLayout.ZoneOf(home.Position.X,home.Position.Z);
        if(zone.ToString()!=Zone||home.Position.X!=55400||home.Position.Z!=-94880||
           w.ActiveZones?.Contains(zone)!=true||w.LoadedZones?.Contains(zone)!=true||w.RequestedZones?.Contains(zone)!=true)return null;
        if(home.LayoutBuildings.Where(x=>x.Id==FixtureId&&x.RecordId==Record).Take(2).ToArray() is not [{ } child]||
           home.Fixtures.Where(x=>x.Id==FixtureId&&x.RecordId==Record).Take(2).ToArray() is not [{ } declaration]||
           declaration.HoldsShopStock||declaration.SellsToShoppers||
           w.Fixtures.Find(FixtureId) is not { Contents:{} grid } f||f.RecordId!=Record||f.Owner!=city||
           f.Floor is not {} floor||!Alias(floor.Building,Parent)||f.Lock?.EffectivelyLocked==true||
           !Finite(f.Position)||!Finite(child.Position)||Vector3.Distance(f.Position,child.Position)>1f||
           ContainerSave.KeyOf(f,home.Key)!=Sidecar)return null;
        bool Home(TownBuilding? b)=>b is not null&&(Alias(b.Key,Parent)||Alias(b.RuntimeKey,Parent));
        bool ShopAlias(Shop? sh)=>sh is not null&&(Alias(sh.Building,Parent)||ReferenceEquals(sh.Stock,grid)||sh.Containers.Any(id=>
            id==FixtureId||id==Parent+"/0"||ReferenceEquals(w.Fixtures.Find(id)?.Contents,grid)));
        if(w.Squads.All.Any(s=>Home(s.HomeBuilding)||Alias(s.AssignedHome,Parent)||ShopAlias(s.Shop))||
           w.Platoons.All.Any(p=>p.Stored is {} s&&(Home(s.HomeBuilding)||ShopAlias(s.Shop))))return null;
        var aliases=new[]{home.Key,home.RuntimeKey??home.Key,Parent,Zone+":"+Parent}.Distinct(StringComparer.Ordinal).ToArray();
        if(aliases.SelectMany(k=>w.Fixtures.OfBuilding(k)).Concat(aliases.Select(k=>w.Fixtures.Find(k+"/0")).OfType<Fixture>())
            .Where(x=>aliases.Any(k=>x.Id==k+"/0"&&ContainerSave.KeyOf(x,k)==Sidecar)).Distinct().Take(2).ToArray()
            is not [{ } exact]||!ReferenceEquals(f,exact)||
           aliases.SelectMany(k=>w.Fixtures.DoorsByBuilding[k]).Where(d=>d.Id==Zone+":"+Parent+"#0").Distinct().Take(2).ToArray() is not [{ } door])return null;
        return new(f,grid,door);
    }

    static string? DiskPayload(string save)
    {
        var zone=SaveGame.Load(save).Zones.Values.SingleOrDefault(z=>z.Coordinate.ToString()==Zone);
        if(zone?.BuildingList?.Instances.Where(i=>i.Id==Parent&&i.Target==ParentRecord&&i.States.Contains(State)&&
            i.Position.X==55400&&i.Position.Z==-94880).Take(2).ToArray() is not [{ }]||
           zone.File.Records.Where(r=>r.RecordType==FcsRecordType.GamestateBuilding&&r.StringId==State).Take(2).ToArray() is not [{ } record]||
           record.Strings.GetValueOrDefault("owner faction ID")!=Owner||record.Strings.GetValueOrDefault("interior layout name")!=Layout||
           record.Strings.Any(kv=>(kv.Key is "squad template" or "residents template" or "meitou template")&&
                                    !string.IsNullOrWhiteSpace(kv.Value)))
            throw new InvalidDataException("exact native non-residential disk parent absent");
        return record.Strings.GetValueOrDefault(Sidecar);
    }
    static string Row(string raw,string? sku)
    {
        if(raw.Length>32768)throw new InvalidDataException("unbounded native JSON");
        using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=12});
        var list=doc.RootElement;
        if(list.ValueKind!=JsonValueKind.Array||list.GetArrayLength()!=(sku is null?0:1))throw new InvalidDataException("wrong native row count");
        if(sku is null)return "";
        var row=list[0];
        if(row.ValueKind!=JsonValueKind.Object||row.GetProperty("R").GetString()!=sku||row.GetProperty("Q").GetInt32()!=1)
            throw new InvalidDataException("wrong persisted native record or quantity");
        using var buf=new MemoryStream();
        using(var wr=new Utf8JsonWriter(buf))WriteCanonical(row,wr);
        return Hash(Encoding.UTF8.GetString(buf.ToArray()));
    }
    static void WriteCanonical(JsonElement e,Utf8JsonWriter w)
    {
        if(e.ValueKind==JsonValueKind.Object)
        {
            w.WriteStartObject();var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var p in e.EnumerateObject().OrderBy(x=>x.Name,StringComparer.Ordinal))
            {
                if(!seen.Add(p.Name))throw new InvalidDataException("duplicate native property");
                w.WritePropertyName(p.Name);WriteCanonical(p.Value,w);
            }
            w.WriteEndObject();
        }
        else if(e.ValueKind==JsonValueKind.Array)
        {w.WriteStartArray();foreach(var item in e.EnumerateArray())WriteCanonical(item,w);w.WriteEndArray();}
        else e.WriteTo(w);
    }

    sealed class Probe(Action<string> log,string save,string phase,string sku,string actor,string? vendor,string? digest,long expectedBuyerCats)
        : ITradeObserver,IWorldReady
    {
        bool enabled,terminal,diskRead; int state=-1,receiptCount,sellerSquad;
        long next,nextContactNote,stageTick,buyCats,sellCats,sellerUnits,depositBuyer,depositSeller,coldSince,quotedCats;
        string? variant,pack;
        CharacterId carrier=CharacterId.None,seller=CharacterId.None;
        TradeSale? received;
        public void Ready(World w,bool fromSave)=>enabled=fromSave&&Local(w)&&
            string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase);
        public void Traded(World w,in TradeSale sale)
        {
            if(enabled&&!terminal&&phase=="warm"&&state==2&&sale.Kind==TradeSaleKind.WindowBuy&&
               !sale.Buyback&&sale.Delivered&&sale.Buyer.Character==carrier&&sale.Seller.Character==seller&&
               sale.Record==sku&&sale.Units==1){receiptCount++;received=sale;}
        }
        void End(string s){terminal=true;log("ANNEX_CARGO052_END phase="+phase+" "+s);}
        void Enter(int n,long tick){state=n;stageTick=tick;}
        string Pack(Inventory g)=>string.Join("\n",g.All().Where(x=>x.Record!=sku)
            .Select(x=>JsonSerializer.Serialize(new{Variant=Identity(x),x.Section,x.X,x.Y,x.Quantity,Mark=x.Mark.ToString()}))
            .OrderBy(x=>x,StringComparer.Ordinal));
        long? SellerWallet(World w)
        {
            var live=w.Squads.All.Where(s=>s.Id==sellerSquad&&VendorAlias(s.Shop?.Building)).Take(2).ToArray();
            if(live is [{ } squad])return squad.Money;
            if(live.Length!=0)return null;
            var stored=w.Platoons.All.Where(p=>p.Stored is {} s&&s.SquadId==sellerSquad&&VendorAlias(s.Shop?.Building)).Take(2).ToArray();
            return stored is [{ } saved]?saved.Money:null;
        }

        public void SlowWorld(World w)
        {
            if(!enabled||terminal||!Local(w)||w.Tick<next||
               !string.Equals(w.Start.SaveFolder,save,StringComparison.OrdinalIgnoreCase))return;
            next=w.Tick+30;
            try
            {
                if(!diskRead)
                {
                    if(phase=="warm")Row(DiskPayload(save)??"[]",null);
                    else if(Row(DiskPayload(save)??"[]",sku)!=digest){End("pass=False exact disk sidecar differs from warm deposit");return;}
                    diskRead=true;
                }
                if(w.Tick>16500||(state is 1 or 2 or 4)&&w.Tick-stageTick>360)
                {End($"pass=False bounded wait expired state={state} receipts={receiptCount}");return;}
                var seat=w.Players.Seats[0];
                var players=w.Squads.All.SelectMany(s=>s.Members).Distinct().Where(id=>
                    w.Characters.TryResolveNext(id,out var i)&&w.Characters.Cold(i) is {IsPlayer:true,Medical:{Dead:false}}).Take(2).ToArray();
                if(players.Length!=1||!w.Characters.TryResolveNext(players[0],out var bi)||
                   w.Characters.Cold(bi) is not {IsPlayer:true,Medical:{Dead:false},Inventory:{} bag,InCombat:false} buyer||
                   buyer.RecordId!=actor)return;
                if(carrier.IsNone)carrier=players[0];
                else if(carrier!=players[0]){End("pass=False carrier changed");return;}
                var source=Goods(bag,sku);
                var here=w.Characters.Next[bi].Position;
                if(phase=="cold")
                {
                    if(Find(w) is not {} depot)return;
                    var target=depot.Grid.Items.ToArray();
                    if(source.Length!=0||target is not [{Quantity:1} item]||!PlainGood(item)||
                       Row(ContainerSave.Write(depot.Grid)??"[]",sku)!=digest||w.Player.Money!=expectedBuyerCats)
                    {End($"pass=False cold live exact warehouse/custody mismatch carriedStacks={source.Length} depotStacks={target.Length}");return;}
                    if(coldSince==0)coldSince=w.Tick;
                    if(w.Tick-coldSince>=600)End($"pass=True actor={actor} sku={sku} fixture={FixtureId} disk=1 live=1 carrier=0 rowSha256={digest} buyerCats={expectedBuyerCats} noReplay=True readOnly=True");
                    return;
                }
                if(seat.Selection.Distinct().ToArray() is not [{ } selected]||selected!=carrier)return;
                if(state==-1)
                {
                    if(Find(w) is not {} initial||!Finite(here)||Vector3.Distance(here,Outside)>180)return;
                    if(source.Length!=0||initial.Grid.Items.Count!=0){End("pass=False donor no longer exact empty");return;}
                    pack=Pack(bag);
                    log($"ANNEX_CARGO052_BOOT actor={actor} town={Town} fixture={FixtureId} emptyNative=True exactDonor=True permit={Permit} sourceTown={SourceTown} maxCats={MaxCats}");
                    Enter(0,w.Tick);return;
                }
                if(state>=3)
                {
                    Deposit(w,bag,source,here);
                    return;
                }
                if(w.SystemOf<TradeSystem>() is not {} trade||w.SystemOf<PopulationSystem>()?.Data is not {} pd||
                   pd.Sites.Where(t=>t.InstanceId==SourceTown).Take(2).ToArray() is not [{ } sourceTown]||
                   sourceTown.Buildings.Where(h=>VendorAlias(h.Key)||VendorAlias(h.RuntimeKey)).Take(2).ToArray() is not [{ } shopHome]||
                   w.Fixtures.IsDestroyed(shopHome)||WorldLayout.ZoneOf(shopHome.Position.X,shopHome.Position.Z).ToString()!="43.11")return;
                var candidates=w.Squads.All.Where(s=>s.Faction!=w.Player.Faction&&VendorAlias(s.Shop?.Building)).Take(2).ToArray();
                if(candidates is not [{ } vending]||vending.Shop is not {} store||
                   !w.Characters.TryResolveNext(vending.Leader,out int si)||
                   w.Characters.Cold(si) is not {IsPlayer:false,Medical:{Dead:false},InCombat:false})return;
                if(!seller.IsNone&&seller!=vending.Leader){End("pass=False exact vendor changed");return;}
                var there=w.Characters.Next[si].Position;
                if(state==0&&w.Tick>=nextContactNote)
                {
                    nextContactNote=w.Tick+600;
                    var near=w.Walkability.InteriorNear(here,1f);
                    var vendorInterior=w.Walkability.InteriorNear(there,1f);
                    log(FormattableString.Invariant($"ANNEX_CARGO052_CONTACT state={state} tick={w.Tick} buyer={here.X:R},{here.Y:R},{here.Z:R} buyerInterior={near??"-"} seller={there.X:R},{there.Y:R},{there.Z:R} sellerInterior={vendorInterior??"-"} vendorDistance={Vector3.Distance(here,there):R}"));
                }
                var stock=Goods(store.Stock,sku);
                if(state==0)
                {
                    if(source.Length!=0||Pack(bag)!=pack){End("pass=False original carrier SKU or depot not empty");return;}
                    if(!Finite(here)||!Finite(there)||Vector3.Distance(here,there)>45||
                       !VendorAlias(w.Walkability.InteriorNear(here,1f))||
                       !VendorAlias(w.Walkability.InteriorNear(there,1f)))return;
                    if(stock is not [{ } original]||!PlainGood(original)||original.Quantity<1)
                    {End("pass=False exact plain extant shop stock absent");return;}
                    variant=Identity(original);seller=vending.Leader;sellerSquad=vending.Id;
                    w.Commands.Enqueue(new OpenTrade(carrier,seller){Tick=w.Tick+1});
                    Enter(1,w.Tick);return;
                }
                if(state==1)
                {
                    if(!Finite(here)||!Finite(there)||Vector3.Distance(here,there)>45||
                       !VendorAlias(w.Walkability.InteriorNear(here,1f))||
                       !VendorAlias(w.Walkability.InteriorNear(there,1f))||
                       source.Length!=0||Pack(bag)!=pack||stock is not [{ } original]||Identity(original)!=variant||!PlainGood(original))
                    {End("pass=False vendor contact or paid source diverged");return;}
                    if(trade.PublishTrade(w,seat) is not {} view||view.Trader!=seller||view.Customer!=carrier)return;
                    var offer=view.Stock.Where(i=>i.Record==sku&&i.Quantity>=1&&!i.Stolen&&i.UnitPrice>0&&i.Quantity==original.Quantity&&
                        i.Quality==original.Quality).Take(2).ToArray();
                    if(offer is not [{ } row]||row.UnitPrice>MaxCats||row.UnitPrice>w.Player.Money)
                    {End("pass=False no unique affordable native stock row");return;}
                    buyCats=w.Player.Money;sellCats=vending.Money;sellerUnits=original.Quantity;quotedCats=row.UnitPrice;
                    Enter(2,w.Tick);
                    w.Commands.Enqueue(new BuyItem(row.Token,1){Tick=w.Tick+1,Into=carrier});
                    return;
                }
                if(state==2)
                {
                    if(received is not {} sale)return;
                    if(receiptCount!=1||sale.Price!=quotedCats||buyCats-w.Player.Money!=sale.Price||vending.Money-sellCats!=sale.Price||
                       stock.Sum(i=>(long)i.Quantity)!=sellerUnits-1||Pack(bag)!=pack||
                       source is not [{Quantity:1} bought]||!PlainGood(bought)||Identity(bought)!=variant)
                    {End("pass=False buy receipt, native stock, bag variant, or purses did not reconcile");return;}
                    w.Commands.Enqueue(new CloseTrade(){Tick=w.Tick+1});
                    log($"ANNEX_CARGO052_BUY actor={actor} sku={sku} vendor={vendor} paid={sale.Price} sellerUnits={sellerUnits}->{sellerUnits-1} carrier=0->1 buyerCats={w.Player.Money} sellerCats={vending.Money} playerQaOnly=True");
                    log($"ANNEX_CARGO052_ROUTE fixture={FixtureId} knownOutside=55383.7,988.8585,-94834.414 nativeContact=55381.297,993.56323,-94973.37 lockedOrClosedRefused=True");
                    Enter(3,w.Tick);return;
                }

            }
            catch(Exception e)when(e is IOException or ArgumentException or InvalidOperationException or JsonException or InvalidDataException or KeyNotFoundException)
            {End($"pass=False native read failed {e.GetType().Name}: {e.Message}");}
        }
        void Deposit(World w,Inventory bag,ItemInstance[] source,Vector3 here)
        {
            if(Find(w) is not {} depot||SellerWallet(w) is not {} wallet)return;
            var target=depot.Grid.Items.ToArray();
            if(Pack(bag)!=pack){End("pass=False unrelated pack changed");return;}
            if(state==3)
            {
                if(source is not [{Quantity:1} paid]||!PlainGood(paid)||Identity(paid)!=variant||
                   target.Length!=0||!bag.Items.Contains(paid))
                {End("pass=False exact paid bag or empty depot diverged");return;}
                var walk=w.Walkability;
                bool contact=Finite(here)&&Vector3.Distance(here,depot.Fixture.Position)<=26&&
                    MathF.Abs(here.Y-depot.Fixture.Position.Y)<=10&&Alias(walk.InteriorNear(here,1f),Parent)&&
                    walk.IsOnSurface(here.X,here.Z,here.Y);
                if(w.Tick>=nextContactNote)
                {
                    nextContactNote=w.Tick+600;
                    log(FormattableString.Invariant($"ANNEX_CARGO052_CONTACT phase=deposit tick={w.Tick} actor={here.X:R},{here.Y:R},{here.Z:R} interior={walk.InteriorNear(here,1f)??"-"} contact={contact} door={depot.Door.Motion} locked={depot.Door.Lock?.EffectivelyLocked==true}"));
                }
                if(!contact||depot.Door.Motion!=DoorMotion.Open||depot.Door.Lock?.EffectivelyLocked==true||
                   !string.IsNullOrEmpty(walk.InteriorNear(Outside,1f))||
                   walk.AwaitsMesh(Outside.X,Outside.Z)||walk.AwaitsMesh(here.X,here.Z))return;
                var path=walk.FindPath(Outside,here);
                if(!path.Found||path.Unreachable||path.IsProvisional||path.Points.Count==0||
                   Vector3.Distance(path.Points[^1],here)>1f)return;
                var token=new InventoryItemToken(-1,paid.Record,paid.Section,paid.X,paid.Y,paid.Quantity,paid.Quality);
                depositBuyer=w.Player.Money;depositSeller=wallet;
                Enter(4,w.Tick);
                w.Defer(new PutInMachine(carrier,token,FixtureId,Slot:-1,X:-1,Count:1){Tick=w.Tick+1});
                return;
            }
            if(state==4&&source.Length==0&&target is [{Quantity:1} deposited])
            {
                if(!PlainGood(deposited)||Identity(deposited)!=variant||
                   depositBuyer!=w.Player.Money||depositSeller!=wallet)
                {End("pass=False deposit changed variant or transaction purses");return;}
                string row=Row(ContainerSave.Write(depot.Grid)??"[]",sku);
                End($"pass=True actor={actor} sku={sku} fixture={FixtureId} carrier=1->0 depot=0->1 buyerCats={depositBuyer} sellerCats={depositSeller} rowSha256={row} noMoneyOnDeposit=True oneNativePut=True playerQaOnly=True routeUnproved=True");
            }
        }
    }
}
