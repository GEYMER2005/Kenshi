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
        if(Env("OPT")!="EXACT-NATIVE-NPC-SHOP-EXIT-READ-ONLY"||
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
               !Regex.IsMatch(Path.GetFileName(run),@"^NpcShopCallback052-Run-[0-9]{8}-[0-9]{9}$")||
               profile!=Path.Combine(run,"profile")||game!=Path.Combine(run,"game")||
               Path.GetFullPath(ctx.Folder)!=Path.Combine(game,"mods","LEBNpcShopExit052QA")||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run)||
               Path.Exists(Path.Combine(profile,"save"))||Directory.EnumerateFileSystemEntries(Path.Combine(game,"mods")).Count()!=1)return;
            ctx.AddSystem("leb-native-shop-exit-052-read-only",_=>new Watch(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("NPC_SHOP_EXIT052 exact isolate refused: "+ex.GetType().Name);}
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
        sealed record Cut(long Tick,CharacterId Actor,int Squad,int Faction,long Money,Inventory Bag,Row[] Rows,Vector3 Position);
        readonly Dictionary<CharacterId,Cut> candidates=[];
        sealed record DiagnosticCut(long Tick,CharacterId Actor,long? Money,Inventory? Bag,Row[]? Rows,object State);
        readonly Dictionary<CharacterId,DiagnosticCut> diagnostic=[];
        long diagnosticTick=-1;
        bool diagnosticOverflow;
        Dictionary<string,(Inventory Bag,Row[] Rows)> grids=[];
        TownBuilding? home;
        int seller=-1,owner=-1;
        long sellerMoney,playerMoney,deadline,lastTick,paidTick;
        CharacterId carrier=CharacterId.None;
        Inventory? carrierBag;
        ItemInstance? carrierItem;
        string? keptRecord,keptDigest;
        Vector3 paidPosition,lastPosition;
        int outsideSamples,buyerSquad;
        long buyerMoneyAfter;
        bool enabled,done;
        string why="no-natural-candidate";
        void Note(string code,object v)=>log("NPC_SHOP_EXIT052 "+code+" "+JsonSerializer.Serialize(v));
        void End(World w,string reason,bool pass=false)
        {done=true;Note("END",new{tick=w.Tick,reason,bindWhy,pass,paid=paidTick!=0,actor=carrier.ToString(),retained=keptRecord,readOnly=true,writes=false});}
        bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&w.Start.SaveFolder is null&&w.Players.Seats[0].Held is null;
        public void Ready(World w,bool fromSave)
        {enabled=!fromSave&&Scope(w);deadline=w.Tick+12000;if(enabled)Note("ARMED",new{site=Source,town=Town,readOnly=true});}
        bool Interior(World w,Vector3 pos)=>home is not null&&w.Walkability.InteriorNear(pos,1) is {} k&&(k==Source||k==home.RuntimeKey);
        bool Outdoor(World w,Vector3 pos)
        {
            if(!Finite(pos)||!string.IsNullOrEmpty(w.Walkability.InteriorNear(pos,1)))return false;
            var z=WorldLayout.ZoneOf(pos.X,pos.Z);
            return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&w.RequestedZones?.Contains(z)==true&&
                   !w.Walkability.AwaitsMesh(pos.X,pos.Z)&&w.Walkability.IsOnSurface(pos.X,pos.Z,pos.Y);
        }
        string bindWhy="not-bound";
        bool Reject(string reason){bindWhy=reason;return false;}
        bool Bind(World w)
        {
            candidates.Clear();grids.Clear();diagnostic.Clear();diagnosticTick=w.Tick;diagnosticOverflow=false;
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
            seller=sellerTeam.Id;sellerMoney=sellerTeam.Money;playerMoney=w.Player.Money;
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
            ObserveDiagnosticShoppers(w,town.Index);
            foreach(var squad in w.Squads.All.Where(x=>x.Town==town.Index&&x.Faction==owner&&x.Id!=seller&&x.Shop is null&&x.Ai?.Contract is null&&x.Members.Count==1))
            {
                var actor=squad.Members[0];
                if(w.Characters.IsAlive(actor)&&w.Characters.TryResolveNext(actor,out var i)&&
                   w.Characters.Cold(i) is {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,
                   InCombat:false,Fleeing:false,Medical:{Dead:false,Incapacitated:false},Inventory:{} bag,Ai:{} ai} c&&
                   c.NpcClass.ToString()=="Civilian"&&c.SquadId==squad.Id&&c.Faction==owner&&c.OrderQueue.Count==0&&
                   c.Carrying.IsNone&&c.CarriedBy.IsNone&&ai.Behaviour==AiBehaviour.Shop&&ReferenceEquals(ai.ShopAt,home)&&
                   ai.ShopCounter is {} counter&&grids.ContainsKey(counter)&&!ai.Walking&&ai.NextBuyTick>0&&
                   Interior(w,w.Characters.Next[i].Position)&&bag.All().All(Valid)&&!grids.Values.Any(x=>ReferenceEquals(x.Bag,bag)))
                    candidates.Add(actor,new(w.Tick,actor,squad.Id,c.Faction,squad.Money,bag,Read(bag),w.Characters.Next[i].Position));
                if(candidates.Count>32){candidates.Clear();return Reject("unbounded-candidate-count");}
            }
            return true;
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
        // Read-only broader census is deliberately separate from candidates: no diagnostic cut may admit a trade or custody.
        static Row[]? BoundedRows(Inventory? bag)
        {
            var items=bag?.All().Take(257).ToArray();
            return items is null||items.Length>256?null:items.Select(x=>new Row(x.Record,Variant(x),x.Quantity)).ToArray();
        }
        DiagnosticCut? DiagnosticState(World w,CharacterId actor,int expectedTown)
        {
            if(actor.IsNone||!w.Characters.TryResolveNext(actor,out var i)||w.Characters.Cold(i) is not {} c)return null;
            var squad=w.Squads.Find(c.SquadId);var ai=c.Ai;var bag=c.Inventory;var at=w.Characters.Next[i].Position;
            var rows=BoundedRows(bag);
            return new(w.Tick,actor,squad?.Money,bag,rows,new{
                actor=actor.ToString(),c.RecordId,c.SquadId,c.Faction,c.IsPlayer,c.Age,c.SlaveOwner,c.SlaveState,c.IsImprisoned,c.InCombat,c.Fleeing,
                alive=w.Characters.IsAlive(actor),medicalDead=c.Medical?.Dead,incapacitated=c.Medical?.Incapacitated,npcClass=c.NpcClass.ToString(),orders=c.OrderQueue.Count,
                carrying=c.Carrying.ToString(),carriedBy=c.CarriedBy.ToString(),bagAvailable=bag is not null,bagRows=rows?.Length,
                invalidBagRows=bag?.All().Take(257).Count(x=>!Valid(x)),bagAliasesStock=grids.Values.Any(x=>ReferenceEquals(x.Bag,bag)),
                squad=squad is null?null:new{squad.Id,squad.Faction,squad.Town,squad.TemplateId,members=squad.Members.Count,member=squad.Members.Contains(actor),
                    ownPurse=squad.OwnPurse,humanFaction=w.Players.Of(c.Faction) is not null,contract=squad.Ai?.Contract is not null,hasShop=squad.Shop is not null,
                    sameTown=squad.Town==expectedTown,sameOwner=squad.Faction==owner},
                behaviour=ai?.Behaviour.ToString(),shopAt=ai?.ShopAt?.Key,shopSameReference=home is not null&&ReferenceEquals(ai?.ShopAt,home),
                shopCounter=ai?.ShopCounter,counterInGrids=ai?.ShopCounter is {} counter&&grids.ContainsKey(counter),walking=ai?.Walking,nextBuyTick=ai?.NextBuyTick,
                position=Finite(at)?new[]{at.X,at.Y,at.Z}:null,interior=Finite(at)?w.Walkability.InteriorNear(at,1):null,interiorExact=Finite(at)&&Interior(w,at)});
        }
        void ObserveDiagnosticShoppers(World w,int town)
        {
            for(int i=0;i<w.Characters.HighWater;i++)
            {
                if(w.Characters.Cold(i) is not {Ai:{ShopAt:{} target}}||target.Key!=Source&&!ReferenceEquals(target,home))continue;
                if(diagnostic.Count>=64){diagnostic.Clear();diagnosticOverflow=true;return;}
                var actor=w.Characters.IdOf(i);if(DiagnosticState(w,actor,town) is {} state)diagnostic[actor]=state;
            }
        }
        object CallbackAudit(World w,in TradeSale sale)
        {
            var buyer=sale.Buyer.Character;var site=sale.Site;var record=sale.Record;
            candidates.TryGetValue(buyer,out var cut);diagnostic.TryGetValue(buyer,out var broad);
            var current=DiagnosticState(w,buyer,w.Squads.Find(seller)?.Town??-1);
            var buyerSquadNow=w.Squads.Find(sale.Buyer.Squad);var sellerNow=w.Squads.Find(seller);
            bool hasGrid=grids.TryGetValue(site,out var stock);var nowGrid=w.Fixtures.Find(site)?.Contents;
            var soldBefore=hasGrid?stock.Rows.Where(x=>x.Record==record).ToArray():null;
            var soldAfter=BoundedRows(nowGrid);var variants=soldBefore?.Select(x=>x.Digest).Distinct().Take(3).ToArray();
            string? digest=variants is [var one]?one:null;
            bool? gridDelta=digest is null||soldAfter is null?null:ExactDelta(stock.Rows,soldAfter,record,digest,-1);
            bool? bagDelta=digest is null||broad?.Rows is null||current?.Rows is null?null:
                sale.Delivered?ExactDelta(broad.Rows,current.Rows,record,digest,1):broad.Rows.SequenceEqual(current.Rows);
            return new{sale.Tick,worldTick=w.Tick,phase=w.Characters.Phase.ToString(),sale.Kind,sale.Units,sale.Price,sale.Buyback,sale.Site,sale.Record,sale.Delivered,
                buyer=buyer.ToString(),buyerSquad=sale.Buyer.Squad,buyerFaction=sale.Buyer.Faction,sellerCharacter=sale.Seller.Character.ToString(),
                sellerSquad=sale.Seller.Squad,sellerFaction=sale.Seller.Faction,expectedSeller=seller,expectedOwner=owner,
                scope=Scope(w),bindWhy,strictCut=cut is not null,strictTick=cut?.Tick,strictAdjacent=cut is not null&&sale.Tick==cut.Tick+1,
                diagnosticTick,diagnosticOverflow,broadCut=broad is not null,broadTick=broad?.Tick,broadAdjacent=broad is not null&&sale.Tick==broad.Tick+1,
                before=broad?.State,after=current?.State,
                strictBuyerSquad=cut?.Squad,strictBuyerFaction=cut?.Faction,strictBuyerMoney=cut?.Money,diagnosticBuyerMoney=broad?.Money,actualBuyerMoney=buyerSquadNow?.Money,
                buyerCashExact=broad?.Money is {} cash&&buyerSquadNow?.Money==cash-sale.Price,
                sellerBefore=sellerMoney,sellerAfter=sellerNow?.Money,sellerCashExact=sellerNow?.Money==sellerMoney+sale.Price,
                playerBefore=playerMoney,playerAfter=w.Player.Money,playerCashExact=w.Player.Money==playerMoney,
                hasGrid,sameGrid=hasGrid&&ReferenceEquals(nowGrid,stock.Bag),digest,soldVariantCount=variants?.Length,gridDelta,diagnosticBagDelta=bagDelta,
                sameBag=broad?.Bag is not null&&ReferenceEquals(broad.Bag,current?.Bag),strictBag=cut is not null&&ReferenceEquals(cut.Bag,current?.Bag),
                soldStockBefore=digest is null||soldBefore is null?(long?)null:Qty(soldBefore,record,digest),soldStockAfter=digest is null||soldAfter is null?(long?)null:Qty(soldAfter,record,digest)};
        }
        public void Traded(World w,in TradeSale sale)
        {
            if(!enabled||done)return;
            if(!carrier.IsNone)
            {
                if(sale.Buyer.Character==carrier||sale.Seller.Character==carrier||
                   sale.Buyer.Squad==buyerSquad||sale.Seller.Squad==buyerSquad)End(w,"another-carrier-sale-confounds-retention");
                return;
            }
            if(seller<0||sale.Seller.Squad!=seller)return;
            if(!Scope(w)||sale.Kind!=TradeSaleKind.Shopping||sale.Units!=1||sale.Price<=0||sale.Buyback||
               sale.Seller.Character!=CharacterId.None||sale.Seller.Faction!=owner||!grids.TryGetValue(sale.Site,out var stock)||
               !ReferenceEquals(w.Fixtures.Find(sale.Site)?.Contents,stock.Bag)||
               !candidates.TryGetValue(sale.Buyer.Character,out var cut)||sale.Tick!=cut.Tick+1||
               sale.Buyer.Squad!=cut.Squad||sale.Buyer.Faction!=cut.Faction||w.Squads.Find(cut.Squad) is not {} purchaser||
               w.Squads.Find(seller) is not {} sellerTeam||purchaser.Money!=cut.Money-sale.Price||
               sellerTeam.Money!=sellerMoney+sale.Price||w.Player.Money!=playerMoney||
               !w.Characters.TryResolveNext(cut.Actor,out var i)||!w.Characters.IsAlive(cut.Actor)||
               w.Characters.Cold(i) is not {Inventory:{} liveBag,IsPlayer:false,InCombat:false,Fleeing:false,IsImprisoned:false,
                   Medical:{Dead:false,Incapacitated:false},Ai:{} mind}||!ReferenceEquals(mind.ShopAt,home)||!ReferenceEquals(liveBag,cut.Bag)||
               !Interior(w,w.Characters.Next[i].Position))
            {why="native-sale-unqualified-adjacent-identity-cash-or-contact";Note("UNQUALIFIED",new{sale.Tick,sale.Record,sale.Delivered,why,audit=CallbackAudit(w,in sale)});return;}
            string soldRecord=sale.Record,soldSite=sale.Site;
            var variants=stock.Rows.Where(x=>x.Record==soldRecord).Select(x=>x.Digest).Distinct().Take(2).ToArray();
            if(variants is not [var digest]||!ExactDelta(stock.Rows,Read(stock.Bag),sale.Record,digest,-1)||
               grids.Where(g=>g.Key!=soldSite).Any(g=>!g.Value.Rows.SequenceEqual(Read(g.Value.Bag)))||
               (sale.Delivered?!ExactDelta(cut.Rows,Read(cut.Bag),sale.Record,digest,1):!cut.Rows.SequenceEqual(Read(cut.Bag))))
            {why="native-sale-unqualified-physical-stock-or-bag";Note("UNQUALIFIED",new{sale.Tick,sale.Record,sale.Delivered,why,audit=CallbackAudit(w,in sale)});return;}
            paidTick=sale.Tick;
            Note("PAID",new{sale.Tick,actor=cut.Actor.ToString(),sale.Site,sale.Record,sale.Units,sale.Price,sale.Delivered,
                buyerBefore=cut.Money,buyerAfter=purchaser.Money,sellerBefore=sellerMoney,sellerAfter=sellerTeam.Money,
                stockBefore=Qty(stock.Rows,sale.Record,digest),stockAfter=Qty(Read(stock.Bag),sale.Record,digest),
                bagBefore=Qty(cut.Rows,sale.Record,digest),bagAfter=Qty(Read(cut.Bag),sale.Record,digest),digest,readOnly=true});
            if(!sale.Delivered){End(w,"native-paid-consumed-no-retained-cargo");return;}
            if(Qty(cut.Rows,sale.Record,digest)!=0){End(w,"retained-but-existing-identical-variant");return;}
            var carried=cut.Bag.All().Where(x=>x.Record==soldRecord&&Variant(x)==digest).Take(2).ToArray();
            if(carried is not [{Quantity:1} exactUnit]){End(w,"no-unique-retained-native-item-object");return;}
            carrierItem=exactUnit;
            carrier=cut.Actor;carrierBag=cut.Bag;keptRecord=sale.Record;keptDigest=digest;buyerSquad=cut.Squad;buyerMoneyAfter=purchaser.Money;
            paidPosition=lastPosition=w.Characters.Next[i].Position;lastTick=w.Tick;
        }
        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            if(!Scope(w)){End(w,"world-scope-changed");return;}
            if(w.Tick>deadline){End(w,carrier.IsNone?why:"retained-native-exit-not-witnessed");return;}
            if(carrier.IsNone)
            {
                if(!Bind(w))why="exact-native-shop-or-stock-not-ready";
                else if(candidates.Count>0)why="natural-candidate-but-payment-not-qualified";
                else if(!why.StartsWith("native-sale-unqualified"))why="no-natural-candidate";
                if(w.Tick%900==0)Note("SAMPLE",new{tick=w.Tick,candidates=candidates.Count,grids=grids.Count,why,bindWhy,audit=BindAudit(w)});
                return;
            }
            if(w.Tick==lastTick)return;
            if(w.Tick-lastTick!=1||!w.Characters.TryResolveNext(carrier,out var i)||!w.Characters.IsAlive(carrier)||
               w.Characters.Cold(i) is not {Inventory:{} bag,IsPlayer:false,Medical:{Dead:false,Incapacitated:false},
                   InCombat:false,Fleeing:false,IsImprisoned:false} c||c.SquadId!=buyerSquad||c.Carrying.IsNone==false||
               !c.CarriedBy.IsNone||!ReferenceEquals(bag,carrierBag)||w.Squads.Find(buyerSquad)?.Money!=buyerMoneyAfter||
               Qty(Read(bag),keptRecord!,keptDigest!)!=1||!bag.All().Any(x=>ReferenceEquals(x,carrierItem)&&x.Quantity==1)||!Finite(w.Characters.Next[i].Position)||
               Vector3.Distance(lastPosition,w.Characters.Next[i].Position)>20)
            {End(w,"retained-actor-cargo-purse-or-motion-continuity-lost");return;}
            var at=w.Characters.Next[i].Position;lastPosition=at;lastTick=w.Tick;
            if(!Outdoor(w,at)||Vector3.Distance(at,paidPosition)<15){outsideSamples=0;return;}
            if(++outsideSamples<2)return;
            Note("EXIT",new{tick=w.Tick,paidTick,actor=carrier.ToString(),record=keptRecord,digest=keptDigest,
                bag=1,buyerMoney=buyerMoneyAfter,distance=Vector3.Distance(at,paidPosition),nativeOutdoor=true,readOnly=true});
            End(w,"native-paid-retained-same-buyer-exit",true);
        }
    }
}