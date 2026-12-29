using System;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
using System.Reflection;
using Microsoft.Win32.SafeHandles;
using Meitou.Data.Fcs;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Construction;
using Meitou.Simulation.Items;
using Meitou.Simulation.Movement;
using Meitou.Simulation.Population;
using Meitou.Simulation.Production;
using Meitou.Simulation.Trading;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Ai;

namespace LivingEconomyBridge.Qa;

/// Read-only, commercial wheat stock witness; this never grants permission to take.
public sealed class NativeNpcShopExit052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052";
    const string Town="155-rebirth-INGAME", Owner="defaultEmpireFactionSID";
    const string Source="43.11:12-Newwworld-INGAME", SourceRecord="4028-TwoStorey.mod";
    const string Team="56137-rebirth.mod", Baker="56138-rebirth.mod";
    const string Wheat="1913-gamedata.base", Flour="1932-gamedata.base", Silo="1930-gamedata.base";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_NPC_SHOP_EXIT_"+k);
    static bool Plain(string p)=>Directory.Exists(p)&&(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    static bool Child(string? p,string root)=>p is not null&&Path.GetFullPath(p).StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase);
    static StringComparison PathCompare=>StringComparison.OrdinalIgnoreCase;
    const uint OpenReparseDirectory=0x02200000, QueryReparse=0x000900A8, MountPointTag=0xA0000003;
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,ExactSpelling=true,SetLastError=true)]
    static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint creation,uint flags,IntPtr template);
    [DllImport("kernel32.dll",SetLastError=true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    static extern bool DeviceIoControl(SafeFileHandle h,uint control,IntPtr input,uint inputLen,[Out] byte[] output,uint outputLen,out uint actual,IntPtr overlapped);
    static bool VerifiedJunction(string point,string exact)
    {
        if(!Directory.Exists(point)||!Plain(exact))return false;
        var path=new DirectoryInfo(point);
        // Inspect only the first target; reject symlinks and every chain.
        if(path.ResolveLinkTarget(returnFinalTarget:false) is not DirectoryInfo direct||
           !string.Equals(Path.TrimEndingDirectorySeparator(direct.FullName),exact,PathCompare)||
           !Plain(direct.FullName))return false;
        using var h=CreateFileW(point,0,7,IntPtr.Zero,3,OpenReparseDirectory,IntPtr.Zero);
        byte[] tag=new byte[16384];
        return !h.IsInvalid&&DeviceIoControl(h,QueryReparse,IntPtr.Zero,0,tag,(uint)tag.Length,out uint size,IntPtr.Zero)&&
            size>=8&&BitConverter.ToUInt32(tag)==MountPointTag;
    }
    static bool Sha(string path,string? expected)
    {
        if(expected is null||!Regex.IsMatch(expected,@"^[A-F0-9]{64}$")||!File.Exists(path)||
           (File.GetAttributes(path)&FileAttributes.ReparsePoint)!=0)return false;
        using var stream=File.OpenRead(path);
        return Convert.ToHexString(SHA256.HashData(stream))==expected;
    }
    static bool VerifiedAssets(string game,string run)
    {
        if(!OperatingSystem.IsWindows())return false;
        // The only permitted reparse nodes point straight at the audited physical D copy.
        // No path below Steam (including an indirectly relocated D symlink) can pass.
        var labGame=Path.Combine(Lab,"game");
        var checkpoint=Path.Combine(Lab,"checkpoint");
        var marker=Path.Combine(checkpoint,"test-file-fingerprints.json");
        var exe=Environment.ProcessPath;
        if(!Plain(Path.GetPathRoot(Lab)!)||!Plain(Lab)||!Plain(labGame)||!Plain(checkpoint)||!File.Exists(marker)||
           (File.GetAttributes(marker)&FileAttributes.ReparsePoint)!=0||new FileInfo(marker).Length is <=0 or >8192||
           !Plain(Path.Combine(run,"client"))||exe is null||!Child(exe,Path.Combine(run,"client")))return false;
        foreach(var asset in new[]{"data","locale"})
        {
            var expected=Path.Combine(labGame,asset);
            if(!VerifiedJunction(Path.Combine(game,asset),expected))return false;
        }
        try
        {
            using var json=JsonDocument.Parse(File.ReadAllText(marker));
            if(json.RootElement.ValueKind!=JsonValueKind.Object)return false;
            string? Entry(string key)=>json.RootElement.TryGetProperty(key,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString():null;
            return Sha(Path.Combine(labGame,"data","gamedata.base"),Entry("steamGameData"))&&
                   Sha(Path.Combine(labGame,"kenshi_x64.exe"),Entry("steamExecutable"))&&
                   Sha(Path.Combine(game,"kenshi_x64.exe"),Entry("steamExecutable"))&&
                   Sha(exe,Entry("testClient"))&&
                   string.Equals(typeof(AiSystem).Assembly.Location,Path.Combine(run,"client","Meitou.Simulation.dll"),PathCompare)&&
                   Sha(typeof(AiSystem).Assembly.Location,"3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4");
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {return false;}
    }
    public void Initialize(ModContext ctx)
    {
        if(Env("OPT")!="EXACT-NATIVE-NPC-SHOP-CONSUME-READ-ONLY"||
           Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} rawProfile||!Path.IsPathFullyQualified(rawProfile)||
           Environment.GetEnvironmentVariable("KENSHI_PATH") is not {} rawGame||!Path.IsPathFullyQualified(rawGame))return;
        try
        {
            var args=Environment.GetCommandLineArgs();
            if(args.Count(x=>x=="--new-game")!=1||args.Contains("--load")||args.Contains("--server")||!args.Contains("--no-gpu")||
               Array.IndexOf(args,"--new-game")+1>=args.Length||args[Array.IndexOf(args,"--new-game")+1]!="Empire Citizen")return;
            string profile=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawProfile));
            string game=Path.TrimEndingDirectorySeparator(Path.GetFullPath(rawGame));
            if(Path.GetDirectoryName(profile) is not {} run||!string.Equals(Path.GetDirectoryName(run),Lab,PathCompare)||
               !Regex.IsMatch(Path.GetFileName(run),@"^NpcShopConsume052-Run-[0-9]{8}-[0-9]{9}$")||
               profile!=Path.Combine(run,"profile")||game!=Path.Combine(run,"game")||
               Path.GetFullPath(ctx.Folder)!=Path.Combine(game,"mods","LEBNpcShopExit052QA")||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run)||
               Path.Exists(Path.Combine(profile,"save"))||Directory.EnumerateFileSystemEntries(Path.Combine(game,"mods")).Count()!=1)return;
            ctx.AddSystem("leb-native-shop-exit-052-read-only",_=>new Watch(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("NPC_SHOP_CONSUME052 exact isolate refused: "+ex.GetType().Name);}
    }
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    static string Variant(ItemInstance i)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
        new{i.Record,i.Type,i.ItemFunction,i.Quality,i.Level,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,
            i.Crafter,i.CrafterClan,i.CrafterPlayers,i.Uniform,i.Width,i.Height,i.StackLimit,i.Charges,i.MaxCharges,i.Mark})));
    static bool Valid(ItemInstance i)=>i.Quantity>0&&!i.Death&&!i.Unique&&!i.IsLocked&&!i.LockedOn&&i.Lock is null&&i.Contents is null&&
        i.Mark.Equals(StolenMark.None)&&float.IsFinite(i.Quality);
    sealed record Row(string Record,string Digest,int Units);
    static Row[] Read(Inventory bag)=>bag.All().Select(x=>new Row(x.Record,Variant(x),x.Quantity)).ToArray();
    static long Qty(Row[] rows,string item,string digest)=>rows.Where(x=>x.Record==item&&x.Digest==digest).Sum(x=>(long)x.Units);
    static bool ExactDelta(Row[] before,Row[] after,string item,string digest,int delta)
    {
        var keys=before.Concat(after).Select(x=>(x.Record,x.Digest)).Distinct().ToArray();
        return keys.Contains((item,digest))&&keys.All(k=>Qty(after,k.Record,k.Digest)-Qty(before,k.Record,k.Digest)==(k==(item,digest)?delta:0));
    }
    // Exact 0.52 SDK, not a reconstruction of TownPlaceIndex classifications.
    // AiSystem.Places(int) is a private read-only accessor to the native published derived index.
    internal static class NativeShopAuthority
    {
        static readonly Type? PlacesType=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Ai.TownPlaces",throwOnError:false,ignoreCase:false);
        static readonly MethodInfo? Places=typeof(AiSystem).GetMethod("Places",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly,null,[typeof(int)],null);
        static readonly PropertyInfo? Shops=PlacesType?.GetProperty("Shops",BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly);
        internal static bool Shape => PlacesType is {IsSealed:true}&&Places is {IsPrivate:true,IsStatic:false,ContainsGenericParameters:false}&&
            Places.ReturnType==PlacesType&&Shops is {CanRead:true}&&Shops.GetMethod is {IsPublic:true,IsStatic:false}&&
            Shops.PropertyType==typeof(IReadOnlyList<TownBuilding>)&&Shops.GetIndexParameters().Length==0;
        internal static bool UniqueReference(IReadOnlyList<TownBuilding>? rows,TownBuilding exact)=>
            rows is not null&&rows.Count(x=>ReferenceEquals(x,exact))==1;
        internal static bool Contains(AiSystem? ai,int town,TownBuilding exact,out string reason)
        {
            reason="api-shape-missing";
            if(!Shape||ai is null||town<0)return false;
            try
            {
                var index=Places!.Invoke(ai,[town]);
                if(index is null||index.GetType()!=PlacesType){reason="index-unavailable";return false;}
                if(Shops!.GetValue(index) is not IReadOnlyList<TownBuilding> rows){reason="shop-list-unavailable";return false;}
                if(!UniqueReference(rows,exact)){reason="exact-reference-not-unique";return false;}
                reason="exact-native-index-reference";return true;
            }
            catch(Exception ex) when(ex is TargetException or TargetInvocationException or MemberAccessException or ArgumentException)
            {reason="native-read-refused:"+ex.GetType().Name;return false;}
        }
    }
    sealed class Watch(Action<string> log):ITickSystem,IWorldReady,ITradeObserver
    {
        sealed record Cut(long Tick,CharacterId Actor,Squad Squad,CharacterId[] Members,int Faction,long Money,Inventory Bag,Row[] Rows,Vector3 Position,string Counter,long BuyTick);
        sealed record Pending(TradeSale Sale,Cut Before,Squad Seller,Inventory Grid,Row[] GridAfter,string Digest,long StockBefore,long StockAfter,long SellerBefore,long PlayerBefore);
        readonly Dictionary<CharacterId,Cut> candidates=[];
        readonly HashSet<int> touched=[];
        long touchTick=-1;
        Dictionary<string,(Inventory Bag,Row[] Rows)> grids=[];
        TownBuilding? home;
        int seller=-1,owner=-1,townIndex=-1;
        Squad? sellerObject;
        long sellerMoney,playerMoney,deadline;
        bool enabled,done,confounded;
        Pending? pending;
        string why="no-natural-candidate";
        void Note(string code,object v)=>log("NPC_SHOP_CONSUME052 "+code+" "+JsonSerializer.Serialize(v));
        void End(World w,string reason,bool pass=false)
        {done=true;Note("END",new{tick=w.Tick,reason,pass,paid=pass,retained=false,delivery=false,readOnly=true,writes=false});}
        bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&w.Start.SaveFolder is null&&w.Players.Seats[0].Held is null;
        public void Ready(World w,bool fromSave)
        {enabled=!fromSave&&Scope(w);deadline=w.Tick+12000;if(enabled)Note("ARMED",new{site=Source,town=Town,readOnly=true});}
        bool Interior(World w,Vector3 pos)=>home is not null&&w.Walkability.InteriorNear(pos,1) is {} k&&(k==Source||k==home.RuntimeKey);
        string bindWhy="not-bound";
        bool Reject(string reason){bindWhy=reason;return false;}
        bool Bind(World w)
        {
            candidates.Clear();grids.Clear();
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p)return Reject("population-absent");
            if(p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var town])return Reject("exact-town-not-unique");
            owner=p.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=Owner)return Reject("exact-town-owner-mismatch");
            if(town.Buildings.Where(x=>x.Key==Source&&x.BuildingId==SourceRecord).Take(2).ToArray() is not [var shopHome])return Reject("exact-shop-building-record-not-unique");
            if(!NativeShopAuthority.Contains(w.SystemOf<AiSystem>(),town.Index,shopHome,out var authority))return Reject("native-shop-index:"+authority);
            if(shopHome.ResidentsTemplate!=Team)return Reject("authored-resident-template-mismatch");
            if(p.LevelOwnerOf(shopHome,owner)!=owner)return Reject("shop-level-owner-mismatch");
            if(w.Fixtures.IsDestroyed(shopHome))return Reject("shop-destroyed");
            home=shopHome;
            var shops=w.Squads.All.Where(x=>ReferenceEquals(x.Ai?.OwnHome??x.HomeBuilding,home)&&x.Shop is {Building:not null}).Take(2).ToArray();
            if(shops is not [var sellerTeam])return Reject("exact-resident-shop-squad-not-unique");
            if(sellerTeam.Faction!=owner||sellerTeam.TemplateId!=Team||sellerTeam.Town!=town.Index||
               !ReferenceEquals(w.Squads.Find(sellerTeam.Id),sellerTeam)||
               (sellerTeam.Shop?.Building!=Source&&(home.RuntimeKey is null||sellerTeam.Shop?.Building!=home.RuntimeKey)))
                return Reject("resident-shop-squad-identity-mismatch");
            seller=sellerTeam.Id;sellerObject=sellerTeam;townIndex=town.Index;sellerMoney=sellerTeam.Money;playerMoney=w.Player.Money;
            foreach(var declaration in home.Fixtures.Where(x=>x.SellsToShoppers))
            {
                var f=w.Fixtures.Find(declaration.Id);
                if(f is null)return Reject("declared-shop-fixture-not-materialized");
                if(f.Contents is not {} stock)return Reject("declared-shop-fixture-contents-absent");
                if(f.Floor is not {} floor)return Reject("declared-shop-fixture-floor-absent");
                if(f.Owner!=owner)return Reject("declared-shop-fixture-owner-mismatch");
                if(floor.Building!=Source&&floor.Building!=home.RuntimeKey)return Reject("declared-shop-fixture-floor-alias-mismatch");
                if(f.RecordId!=declaration.RecordId)return Reject("declared-shop-fixture-record-mismatch");
                if(grids.Values.Any(x=>ReferenceEquals(x.Bag,stock)))return Reject("declared-shop-fixture-grid-alias");
                if(stock.All().Any(x=>!Valid(x)))return Reject("declared-shop-fixture-variant-rejected");
                grids.Add(declaration.Id,(stock,Read(stock)));
            }
            if(grids.Count==0)return Reject("no-authored-shopper-grid-declarations");
            bindWhy="bound";
            foreach(var squad in w.Squads.All.Where(x=>x.Town==town.Index&&x.Faction==owner&&x.Id!=seller&&x.Shop is null&&x.Ai?.Contract is null&&
                x.Members.Count is >=1 and <=16&&w.Players.Of(x.Faction) is null&&x.Faction!=w.Player.Faction))
            {
                var members=squad.Members.ToArray();if(members.Distinct().Count()!=members.Length||!ReferenceEquals(w.Squads.Find(squad.Id),squad))continue;
                foreach(var actor in members)
                {
                    if(!ExactBuyer(w,actor,squad,members,out var i,out var bag,out var mind))continue;
                    if(mind.ShopCounter is not {} counter||mind.NextBuyTick<=0||mind.NextBuyTick>w.Tick+60)continue;
                    candidates.Add(actor,new(w.Tick,actor,squad,members,squad.Faction,squad.Money,bag,Read(bag),w.Characters.Next[i].Position,counter,mind.NextBuyTick));
                    if(candidates.Count>64){candidates.Clear();return Reject("unbounded-consumptive-candidate-count");}
                }
            }
            return true;
        }
        // Unlike retained courier acceptance, a native nonhuman NPC always pays its canonical squad purse.
        // The entire member set must remain unchanged, but other members need not be carrying this consumed purchase.
        bool ExactBuyer(World w,CharacterId actor,Squad squad,CharacterId[] members,out int slot,out Inventory bag,out AiMind mind)
        {
            slot=-1;bag=null!;mind=null!;
            if(!ReferenceEquals(w.Squads.Find(squad.Id),squad)||squad.Id==seller||squad.Faction!=owner||squad.Town!=townIndex||
               squad.Shop is not null||squad.Ai?.Contract is not null||squad.Faction==w.Player.Faction||w.Players.Of(squad.Faction) is not null||
               squad.Members.Count!=members.Length||members.Length is <1 or >16||!squad.Members.SequenceEqual(members)||!members.Contains(actor)||
               !w.Characters.IsAlive(actor)||!w.Characters.TryResolveNext(actor,out slot)||
               w.Characters.Cold(slot) is not {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,
                   Medical:{Dead:false,Incapacitated:false},Inventory:{} actual,Ai:{} ai} c||
               c.NpcClass.ToString()!="Civilian"||c.SquadId!=squad.Id||c.Faction!=owner||c.OrderQueue.Count!=0||!c.Carrying.IsNone||!c.CarriedBy.IsNone||
               ai.Behaviour!=AiBehaviour.Shop||!ReferenceEquals(ai.ShopAt,home)||ai.ShopCounter is not {} counter||!grids.ContainsKey(counter)||ai.Walking||
               !Finite(w.Characters.Next[slot].Position)||!Interior(w,w.Characters.Next[slot].Position)||!actual.All().All(Valid)||grids.Values.Any(x=>ReferenceEquals(x.Bag,actual)))return false;
            bag=actual;mind=ai;return true;
        }
        // Bounded census only, even when an earlier exact authority predicate failed.
        object BindAudit(World w)
        {
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p)return new{population=false};
            var towns=p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray();
            if(towns is not [var town])return new{population=true,towns=towns.Length};
            int expectedOwner=p.FactionOfSite(town.Index);
            var exact=town.Buildings.Where(h=>h.Key==Source).Take(2).ToArray();
            var rows=town.Buildings.Where(h=>h.IsShop||h.Key==Source||h.Fixtures.Any(f=>f.SellsToShoppers)).Take(32).Select(h=>
            {
                var zone=WorldLayout.ZoneOf(h.Position.X,h.Position.Z);
                var squads=w.Squads.All.Where(s=>ReferenceEquals(s.Ai?.OwnHome??s.HomeBuilding,h)).Take(8).ToArray();
                var alias=w.Squads.All.Where(s=>s.Shop?.Building==h.Key||h.RuntimeKey is not null&&s.Shop?.Building==h.RuntimeKey).Take(8).ToArray();
                var nativeIndexed=NativeShopAuthority.Contains(w.SystemOf<AiSystem>(),town.Index,h,out var authorityReason);
                return new{h.Key,h.RuntimeKey,h.BuildingId,h.IsShop,nativeIndexed,authorityReason,h.ResidentsTemplate,h.InteriorLayout,levelOwner=p.LevelOwnerOf(h,expectedOwner),destroyed=w.Fixtures.IsDestroyed(h),
                    active=w.ActiveZones?.Contains(zone),loaded=w.LoadedZones?.Contains(zone),requested=w.RequestedZones?.Contains(zone),meshPending=w.Walkability.AwaitsMesh(h.Position.X,h.Position.Z),
                    declared=h.Fixtures.Count,shopperDeclared=h.Fixtures.Count(f=>f.SellsToShoppers),
                    residents=squads.Select(s=>new{s.Id,s.Faction,s.TemplateId,s.Town,shopBuilding=s.Shop?.Building,stockRows=s.Shop?.Stock.All().Count()}),
                    aliasShops=alias.Select(s=>new{s.Id,s.Faction,s.TemplateId,s.Town,home=(s.Ai?.OwnHome??s.HomeBuilding)?.Key}),
                    fixtures=h.Fixtures.Where(f=>f.SellsToShoppers).Take(32).Select(d=>{
                        var live=w.Fixtures.Find(d.Id);var items=live?.Contents?.All().Take(256).ToArray();
                        return new{d.Id,d.RecordId,d.Function,d.StorageWidth,d.StorageHeight,materialized=live is not null,liveRecord=live?.RecordId,
                            liveOwner=live?.Owner,floor=live?.Floor?.Building,contents=live?.Contents is not null,rows=items?.Length,
                            rejectedRows=items?.Count(x=>!Valid(x))};})};
            }).ToArray();
            return new{population=true,town=town.InstanceId,owner=expectedOwner,ownerRecord=p.FactionId(expectedOwner),playerFaction=w.Player.Faction,
                exactKeyMatches=exact.Length,shopRows=rows};
        }
        bool ExactCash(World w,Pending p)=>w.Player.Money==p.PlayerBefore&&p.Before.Squad.Money==p.Before.Money-p.Sale.Price&&p.Seller.Money==p.SellerBefore+p.Sale.Price;
        bool ExactSeller(World w,Squad expected)=>ReferenceEquals(w.Squads.Find(seller),expected)&&ReferenceEquals(expected,sellerObject)&&
            expected.Id==seller&&expected.Faction==owner&&expected.TemplateId==Team&&expected.Town==townIndex&&
            ReferenceEquals(expected.Ai?.OwnHome??expected.HomeBuilding,home)&&expected.Shop?.Building==Source;
        bool GridSame(World w,string site,Inventory grid)=>home?.Fixtures.Where(x=>x.Id==site&&x.SellsToShoppers).Take(2).ToArray() is [var declaration]&&
            w.Fixtures.Find(site) is {Floor:{} floor} f&&ReferenceEquals(f.Contents,grid)&&f.RecordId==declaration.RecordId&&
            f.Owner==owner&&(floor.Building==Source||floor.Building==home.RuntimeKey);
        bool OtherGrids(World w,string site)=>grids.Where(g=>g.Key!=site).All(g=>GridSame(w,g.Key,g.Value.Bag)&&g.Value.Rows.SequenceEqual(Read(g.Value.Bag)));
        public void Traded(World w,in TradeSale sale)
        {
            if(!enabled||done)return;
            if(touchTick!=sale.Tick){touchTick=sale.Tick;touched.Clear();}
            bool conflict=touched.Contains(sale.Buyer.Squad)||touched.Contains(sale.Seller.Squad);
            if(sale.Buyer.Squad>=0)touched.Add(sale.Buyer.Squad);if(sale.Seller.Squad>=0)touched.Add(sale.Seller.Squad);
            if(pending is {} existing){if(sale.Tick==existing.Sale.Tick&&(sale.Buyer.Squad==existing.Before.Squad.Id||sale.Seller.Squad==existing.Before.Squad.Id||
                sale.Buyer.Squad==existing.Seller.Id||sale.Seller.Squad==existing.Seller.Id))confounded=true;return;}
            if(seller<0||sale.Seller.Squad!=seller)return;
            if(sale.Delivered){why="retained-callback-out-of-consumptive-scope";Note("OUT_OF_SCOPE",new{sale.Tick,sale.Record,sale.Delivered});return;}
            string reason="exact-consumed-scope-or-callback";
            if(conflict||!Scope(w)||sale.Tick!=w.Tick||w.Characters.Phase!=TablePhase.SlowWorld||sale.Kind!=TradeSaleKind.Shopping||
               sale.Units!=1||sale.Price<=0||sale.Buyback||sale.Seller.Character!=CharacterId.None||sale.Seller.Faction!=owner||
               !grids.TryGetValue(sale.Site,out var stock)||!GridSame(w,sale.Site,stock.Bag)||sellerObject is not {} payee||!ExactSeller(w,payee))
            {Refuse(sale,reason);return;}
            reason="exact-consumed-adjacent-actor-or-squad";
            if(!candidates.TryGetValue(sale.Buyer.Character,out var cut)||sale.Tick!=cut.Tick+1||cut.Squad.Id!=sale.Buyer.Squad||cut.Faction!=sale.Buyer.Faction||
               cut.BuyTick>sale.Tick||cut.Counter!=sale.Site||!ExactBuyer(w,cut.Actor,cut.Squad,cut.Members,out var i,out var bag,out var mind)||
               !ReferenceEquals(bag,cut.Bag)||mind.ShopCounter!=cut.Counter||mind.NextBuyTick!=cut.BuyTick||Vector3.Distance(w.Characters.Next[i].Position,cut.Position)>1)
            {Refuse(sale,reason);return;}
            if(cut.Money<sale.Price||sellerMoney<0||sellerMoney>long.MaxValue-sale.Price||cut.Squad.Money!=cut.Money-sale.Price||
               payee.Money!=sellerMoney+sale.Price||w.Player.Money!=playerMoney){Refuse(sale,"exact-consumed-native-purse-delta");return;}
            string record=sale.Record,site=sale.Site;
            var variants=stock.Rows.Where(x=>x.Record==record).Select(x=>x.Digest).Distinct().Take(2).ToArray();var after=Read(stock.Bag);
            if(variants is not [var digest]||!ExactDelta(stock.Rows,after,record,digest,-1)||!OtherGrids(w,site)||!cut.Rows.SequenceEqual(Read(bag)))
            {Refuse(sale,"exact-consumed-physical-stock-or-unchanged-bag");return;}
            pending=new(sale,cut,payee,stock.Bag,after,digest,Qty(stock.Rows,record,digest),Qty(after,record,digest),sellerMoney,playerMoney);confounded=false;
        }
        void Refuse(in TradeSale sale,string reason){why=reason;Note("UNQUALIFIED",new{sale.Tick,sale.Record,sale.Delivered,reason,actor=sale.Buyer.Character.ToString(),sale.Buyer.Squad});}
        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            if(!Scope(w)){End(w,"world-scope-changed");return;}
            if(pending is {} p)
            {
                // End of the very same serial native tick: no other trade touching either squad may follow the receipt.
                if(confounded||w.Tick!=p.Sale.Tick||!ExactSeller(w,p.Seller)||!ExactCash(w,p)||!GridSame(w,p.Sale.Site,p.Grid)||
                   !p.GridAfter.SequenceEqual(Read(p.Grid))||!OtherGrids(w,p.Sale.Site)||
                   !ExactBuyer(w,p.Before.Actor,p.Before.Squad,p.Before.Members,out var i,out var bag,out var mind)||
                   !ReferenceEquals(bag,p.Before.Bag)||!p.Before.Rows.SequenceEqual(Read(bag))||mind.ShopCounter!=p.Before.Counter||
                   mind.NextBuyTick<=p.Sale.Tick||Vector3.Distance(w.Characters.Next[i].Position,p.Before.Position)>1)
                {End(w,"consumed-receipt-terminal-native-cut-confounded");return;}
                Note("PAID_CONSUMED",new{tick=w.Tick,beforeTick=p.Before.Tick,callbackTick=p.Sale.Tick,actor=p.Before.Actor.ToString(),
                    buyerSquad=p.Before.Squad.Id,buyerFaction=p.Before.Faction,members=p.Before.Members.Select(x=>x.ToString()).ToArray(),ownPurse=p.Before.Squad.OwnPurse,
                    humanFaction=false,nativePurse="npc-squad",sellerSquad=p.Seller.Id,sellerFaction=p.Seller.Faction,site=p.Sale.Site,record=p.Sale.Record,
                    units=p.Sale.Units,price=p.Sale.Price,buyerBefore=p.Before.Money,buyerAfter=p.Before.Squad.Money,sellerBefore=p.SellerBefore,sellerAfter=p.Seller.Money,
                    playerBefore=p.PlayerBefore,playerAfter=w.Player.Money,stockBefore=p.StockBefore,stockAfter=p.StockAfter,digest=p.Digest,sameBag=true,bagUnchanged=true,
                    sameGrid=true,sameActor=true,sameMemberSet=true,sameContact=true,otherTradeConfounded=false,delivered=false,retained=false,delivery=false,readOnly=true});
                End(w,"native-paid-consumed-no-retained-cargo",true);return;
            }
            if(w.Tick>deadline){End(w,why);return;}
            if(!Bind(w))why="exact-native-shop-or-stock-not-ready";
            else if(candidates.Count>0)why="natural-consumptive-candidate-awaiting-native-callback";
            else if(!why.StartsWith("exact-consumed",StringComparison.Ordinal)&&why!="retained-callback-out-of-consumptive-scope")why="no-natural-candidate";
            if(w.Tick%900==0)Note("SAMPLE",new{tick=w.Tick,candidates=candidates.Count,grids=grids.Count,why,bindWhy,audit=BindAudit(w)});
        }
    }
}