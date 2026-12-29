using System;
using System.IO;
using System.Linq;
using System.Reflection;
using Meitou.Simulation.Locks;
using System.Numerics;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Runtime.InteropServices;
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
using Meitou.Simulation.Factions;

namespace LivingEconomyBridge.Qa;

/// Read-only, commercial wheat stock witness; this never grants permission to take.
public sealed class NativeRestockAuthority052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052";
    const string Town="155-rebirth-INGAME", Owner="defaultEmpireFactionSID";
    const string Source="43.11:12-Newwworld-INGAME", SourceRecord="4028-TwoStorey.mod";
    const string Team="56137-rebirth.mod", Baker="56138-rebirth.mod";
    const string Wheat="1913-gamedata.base", Flour="1932-gamedata.base", Silo="1930-gamedata.base";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_RESTOCK_AUTHORITY_"+k);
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
                   Sha(exe,Entry("testClient"));
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException)
        {return false;}
    }
    public void Initialize(ModContext ctx)
    {
        if(Env("OPT")!="EXACT-NATIVE-RESTOCK-AUTHORITY-READ-ONLY"||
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
               !Regex.IsMatch(Path.GetFileName(run),@"^RestockAuthority052-Run-[0-9]{8}-[0-9]{9}$")||
               profile!=Path.Combine(run,"profile")||game!=Path.Combine(run,"game")||
               Path.GetFullPath(ctx.Folder)!=Path.Combine(game,"mods","LEBRestockAuthority052QA")||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run)||
               Path.Exists(Path.Combine(profile,"save"))||Directory.EnumerateFileSystemEntries(Path.Combine(game,"mods")).Count()!=1)return;
            ctx.AddSystem("leb-native-restock-authority-052-read-only",_=>new Watch(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("RESTOCK_AUTHORITY052 exact isolate refused: "+ex.GetType().Name);}
    }
    static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
    // Same exact read-only API shape as reviewed NativeNpcShopAuthority052.
    internal static class NativeShopAuthority
    {
        static readonly Type? PlacesType=typeof(AiSystem).Assembly.GetType("Meitou.Simulation.Ai.TownPlaces",throwOnError:false,ignoreCase:false);
        static readonly MethodInfo? Places=typeof(AiSystem).GetMethod("Places",BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.DeclaredOnly,null,[typeof(int)],null);
        static readonly PropertyInfo? Shops=PlacesType?.GetProperty("Shops",BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly);
        internal static bool Shape=>PlacesType is {IsSealed:true}&&Places is {IsPrivate:true,IsStatic:false,ContainsGenericParameters:false}&&
            Places.ReturnType==PlacesType&&Shops is {CanRead:true}&&Shops.GetMethod is {IsPublic:true,IsStatic:false}&&
            Shops.PropertyType==typeof(IReadOnlyList<TownBuilding>)&&Shops.GetIndexParameters().Length==0;
        internal static bool UniqueReference(IReadOnlyList<TownBuilding>? rows,TownBuilding exact)=>rows is not null&&rows.Count(x=>ReferenceEquals(x,exact))==1;
        internal static IReadOnlyList<TownBuilding>? Rows(AiSystem? ai,int town,out string reason)
        {
            reason="api-shape-missing";
            if(!Shape||ai is null||town<0)return null;
            try
            {
                var index=Places!.Invoke(ai,[town]);
                if(index is null||index.GetType()!=PlacesType){reason="index-unavailable";return null;}
                if(Shops!.GetValue(index) is not IReadOnlyList<TownBuilding> rows){reason="shop-list-unavailable";return null;}
                reason="exact-native-index-list";return rows;
            }
            catch(Exception ex) when(ex is TargetException or TargetInvocationException or MemberAccessException or ArgumentException)
            {reason="native-read-refused:"+ex.GetType().Name;return null;}
        }
        internal static bool Contains(AiSystem? ai,int town,TownBuilding exact,out string reason)
        {
            var rows=Rows(ai,town,out reason);if(rows is null)return false;
            if(!UniqueReference(rows,exact)){reason="exact-reference-not-unique";return false;}
            reason="exact-native-index-reference";return true;
        }
    }
    sealed class Watch(Action<string> log):ITickSystem,IWorldReady,IStockFillFilter,ITradeObserver
    {
        sealed record Cut(long Tick,double Hour,int Fills,long Due,long Money,long PlayerMoney,Squad Seller,Shop Shop,TownBuilding Home,CharacterId Leader,CharacterCold Cold,int Town,Fixture[] Fixtures,string[] FixtureIds,string[] ShopperIds,Inventory[] Grids,ItemInstance[] Items,int WheatUnits,int ShopperWheat);
        sealed record Roll(long Tick,int Fill,int Units,int WheatUnits,int HookWheat,Cut? Before);
        bool enabled,done;
        long deadline,tradeTick=-1;
        Cut? previous;
        Roll? roll;
        string? controlKey;
        int controlSquad=-1;
        Shop? controlShop; string? lastRefusal;
        void Note(string code,object v)=>log("RESTOCK_AUTHORITY052 "+code+" "+JsonSerializer.Serialize(v));
        bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&w.Start.SaveFolder is null&&w.Players.Seats[0].Held is null;
        public void Ready(World w,bool fromSave)
        {
            enabled=!fromSave&&Scope(w);deadline=w.Tick+100000;
            if(enabled)Note("ARMED",new{site=Source,town=Town,readOnly=true,daily=w.DailyRestock,clearFix=w.ShopRestockClearFix,normalTime=true});
        }
        void End(World w,string reason,bool pass=false)
        {done=true;Note("END",new{tick=w.Tick,reason,pass,readOnly=true,writes=false,control=controlKey});}
        bool Zone(World w,Vector3 pos)
        {
            if(!Finite(pos))return false;
            var z=WorldLayout.ZoneOf(pos.X,pos.Z);
            return w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true;
        }
        Cut? Read(World w,string site,bool target)
        {
            Cut? Refuse(string why){if(target&&lastRefusal!=why){lastRefusal=why;Note("WAIT",new{tick=w.Tick,site,why});}return null;}
            if(w.SystemOf<PopulationSystem>()?.Data is not {} p||p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is not [var town])return Refuse("exact-town-not-unique");
            int owner=p.FactionOfSite(town.Index);
            if(owner<0||owner==w.Player.Faction||p.FactionId(owner)!=Owner)return Refuse("native-town-owner-mismatch");
            if(town.Buildings.Where(x=>x.Key==site).Take(2).ToArray() is not [var home]||target&&(home.BuildingId!=SourceRecord||home.ResidentsTemplate!=Team)||
               p.LevelOwnerOf(home,owner)!=owner||w.Fixtures.IsDestroyed(home)||!Zone(w,home.Position))return Refuse("exact-home-owner-record-or-mesh-mismatch");
            if(!NativeShopAuthority.Contains(w.SystemOf<AiSystem>(),town.Index,home,out var authority))return Refuse("native-shop-index:"+authority);
            var sellers=w.Squads.All.Where(x=>ReferenceEquals(x.Ai?.OwnHome??x.HomeBuilding,home)&&x.Shop is {Building:not null}).Take(2).ToArray();
            if(sellers is not [var seller]||!ReferenceEquals(w.Squads.Find(seller.Id),seller)||seller.Faction!=owner||seller.Town!=town.Index||seller.TemplateId!=home.ResidentsTemplate||
               seller.Shop is not {UsesBags:false} shop||(shop.Building!=site&&(home.RuntimeKey is null||shop.Building!=home.RuntimeKey))||
               !w.Characters.TryResolveNext(seller.Leader,out int i)||!w.Characters.IsAlive(seller.Leader)||
               w.Characters.Cold(i) is not {IsPlayer:false,Medical:{Dead:false}} c||target&&c.RecordId!=Baker||c.SquadId!=seller.Id||c.Faction!=owner)return Refuse("native-shop-holder-mismatch");
            // Native refill uses HoldsShopStock (function 9 plus general/resource storage), not only the shopper counter list.
            var decl=home.Fixtures.Where(x=>x.HoldsShopStock).ToArray();
            var shopperIds=home.Fixtures.Where(x=>x.SellsToShoppers).Select(d=>d.Id).ToArray();
            var fixtureIds=decl.Select(d=>d.Id).ToArray();
            if(decl.Length==0||fixtureIds.Distinct(StringComparer.Ordinal).Count()!=fixtureIds.Length||shopperIds.Length==0||
               shopperIds.Any(id=>!fixtureIds.Contains(id,StringComparer.Ordinal))||!shop.Containers.SequenceEqual(fixtureIds))
                            {
                if(target&&lastRefusal!="native-refill-versus-shopper-container-declarations-mismatch")
                    Note("DECLARATIONS",new{tick=w.Tick,site,home.IsShop,nativeIndexed=true,fixtureIds,shopperIds,shop.Containers,all=home.Fixtures.Select(d=>new{d.Id,d.Function,d.HoldsShopStock,d.SellsToShoppers})});
                return Refuse("native-refill-versus-shopper-container-declarations-mismatch");
            }
            var grids=new List<Inventory>();var fixtures=new List<Fixture>();int shopperWheat=0;
            foreach(var d in decl)
            {
                if(w.Fixtures.Find(d.Id) is not {Contents:{} g,Floor:{} floor} f||f.Owner!=owner||f.RecordId!=d.RecordId||
                   (floor.Building!=site&&floor.Building!=home.RuntimeKey)||!Zone(w,f.Position)||ReferenceEquals(g,shop.Stock)||grids.Any(x=>ReferenceEquals(x,g)))
                    return Refuse("native-refill-fixture-grid-owner-or-floor-mismatch:"+d.Id);
                grids.Add(g);fixtures.Add(f);
                if(d.SellsToShoppers)shopperWheat+=g.Items.Where(x=>x.Record==Wheat).Sum(x=>x.Quantity);
            }
            var items=grids.SelectMany(g=>g.Items).ToArray();
            if(items.Distinct(ReferenceEqualityComparer.Instance).Count()!=items.Length||items.Any(x=>x.Quantity<=0))return Refuse("native-physical-stock-row-alias-or-invalid");
            if(target&&lastRefusal!="bound")
            {
                lastRefusal="bound";
                Note("AUTHORITY",new{tick=w.Tick,site,home.BuildingId,home.IsShop,nativeIndexed=true,authority,owner,seller=seller.Id,actor=seller.Leader.ToString(),
                  declared=home.Fixtures.Count,refillFixtures=decl.Select(d=>new{d.Id,d.RecordId,d.Function,d.HoldsShopStock,d.SellsToShoppers}),shopperIds,fixtureIds,shop.Containers,virtualStock=false});
            }
            return new(w.Tick,w.GameHours,shop.Fills,shop.NextRestockTick,seller.Money,w.Player.Money,seller,shop,home,seller.Leader,c,town.Index,fixtures.ToArray(),fixtureIds,shopperIds,grids.ToArray(),items,items.Where(x=>x.Record==Wheat).Sum(x=>x.Quantity),shopperWheat);
        }
        static bool Continuous(Cut a,Cut b)=>ReferenceEquals(a.Seller,b.Seller)&&ReferenceEquals(a.Shop,b.Shop)&&ReferenceEquals(a.Home,b.Home)&&
            a.Leader==b.Leader&&ReferenceEquals(a.Cold,b.Cold)&&a.Town==b.Town&&a.FixtureIds.SequenceEqual(b.FixtureIds)&&a.ShopperIds.SequenceEqual(b.ShopperIds)&&
            a.Fixtures.SequenceEqual(b.Fixtures,ReferenceEqualityComparer.Instance)&&a.Grids.SequenceEqual(b.Grids,ReferenceEqualityComparer.Instance);
        void SeeControl(World w,Cut target)
        {
            if(controlKey is null&&w.SystemOf<PopulationSystem>()?.Data is {} p&&p.Sites.Where(t=>t.InstanceId==Town).Take(2).ToArray() is [var town])
            {
                foreach(var h in (NativeShopAuthority.Rows(w.SystemOf<AiSystem>(),town.Index,out _)??[]).Where(h=>h.Key!=Source&&NativeShopAuthority.UniqueReference(town.Buildings,h)).OrderBy(h=>h.Key,StringComparer.Ordinal))
                {
                    var a=Read(w,h.Key,false);
                    if(a is null||a.Seller.Id==target.Seller.Id||a.Grids.Any(g=>target.Grids.Any(t=>ReferenceEquals(g,t))))continue;
                    controlKey=h.Key;controlSquad=a.Seller.Id;controlShop=a.Shop;break;
                }
            }
            if(controlKey is not null&&Read(w,controlKey,false) is {} c&&c.Seller.Id==controlSquad&&ReferenceEquals(c.Shop,controlShop))
                Note("CONTROL",new{tick=w.Tick,site=controlKey,squad=controlSquad,c.Fills,c.Due,c.WheatUnits,c.ShopperWheat,c.Money,rows=c.Items.Length});
        }
        public void Traded(World w,in TradeSale sale)
        {
            if(enabled&&!done&&previous is {} p&&(sale.Seller.Squad==p.Seller.Id||sale.Buyer.Squad==p.Seller.Id))tradeTick=sale.Tick;
        }
        public void Filter(World w,in StockFill context,List<ItemInstance> units)
        {
            // Deliberate pass-through: no writes to units or world. Roll has already increased Fills.
            if(!enabled||done||context.Home||context.Template!=Team||Read(w,Source,true) is not {} c||context.Squad!=c.Seller.Id||context.Tick!=w.Tick||context.Town!=c.Town||context.Faction!=c.Seller.Faction)return;
            if(roll is not null){End(w,"multiple-native-fill-callbacks-before-cut");return;}
            var p=previous;
            int newWheat=units.Where(x=>x.Record==Wheat).Sum(x=>x.Quantity);
            roll=new(w.Tick,c.Fills,units.Sum(x=>x.Quantity),newWheat,c.WheatUnits,p);
            Note("ROLL",new{tick=w.Tick,fill=c.Fills,seller=c.Seller.Id,actor=c.Leader.ToString(),generatedUnits=roll.Units,generatedWheat=newWheat,hookWheat=c.WheatUnits,
                priorCut=p?.Tick,priorDue=p?.Due,priorWheat=p?.WheatUnits,priorMoney=p?.Money,initial=c.Fills==1,passThrough=true});
        }
        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            if(!Scope(w)){End(w,"world-scope-changed");return;}
            if(w.Tick>deadline){End(w,"bounded-no-unconfounded-natural-periodic-refill");return;}
            if(Read(w,Source,true) is not {} c){if(previous is not null||roll is not null)End(w,"exact-holder-unloaded-or-ambiguous");return;}
            if(previous is null||w.Tick%900==0)
            {
                Note("SAMPLE",new{tick=c.Tick,hour=c.Hour,c.Fills,c.Due,c.Money,c.PlayerMoney,c.WheatUnits,c.ShopperWheat,squad=c.Seller.Id,rows=c.Items.Length});
                SeeControl(w,c);
            }
            if(previous is {} old&&!Continuous(old,c)){End(w,"exact-native-holder-or-grid-identity-changed");return;}
            if(roll is {} r)
            {
                roll=null;
                if(r.Tick!=c.Tick||r.Fill!=c.Fills){End(w,"callback-post-cut-not-same-tick");return;}
                if(r.Fill==1){Note("GENESIS",new{tick=c.Tick,c.Fills,c.WheatUnits,c.Money,c.Due});}
                else
                {
                    var b=r.Before;
                    if(b is null||!Continuous(b,c)||b.Tick+1!=c.Tick||b.Fills+1!=c.Fills||b.Due>c.Tick||tradeTick==c.Tick||b.PlayerMoney!=c.PlayerMoney)
                    {End(w,"periodic-refill-adjacent-due-or-sale-confounded");return;}
                    int beforeWheatRows=b.Items.Count(x=>x.Record==Wheat&&!x.Unique);
                    int missingWheat=b.Items.Count(x=>x.Record==Wheat&&!x.Unique&&!c.Items.Any(y=>ReferenceEquals(x,y)));
                    Note("PERIODIC",new{tick=c.Tick,beforeTick=b.Tick,beforeHour=b.Hour,afterHour=c.Hour,beforeFill=b.Fills,afterFill=c.Fills,
                      priorDue=b.Due,newDue=c.Due,beforeWheat=b.WheatUnits,beforeShopperWheat=b.ShopperWheat,afterShopperWheat=c.ShopperWheat,hookWheat=r.HookWheat,generatedWheat=r.WheatUnits,afterWheat=c.WheatUnits,
                      beforeWheatRows,missingWheat,beforeMoney=b.Money,afterMoney=c.Money,playerMoney=c.PlayerMoney,control=controlKey,seller=c.Seller.Id,actor=c.Leader.ToString(),identity=true,nativeIndexed=true,tradeConfound=false});
                    SeeControl(w,c);
                    End(w,missingWheat>0&&r.WheatUnits>0&&c.WheatUnits>0?"native-periodic-made-wheat-and-replaced-existing-object":"native-periodic-no-exact-wheat-replacement",missingWheat>0&&r.WheatUnits>0&&c.WheatUnits>0);return;
                }
            }
            else if(previous is {} prior&&c.Fills!=prior.Fills){End(w,"fill-counter-change-without-native-callback");return;}
            previous=c;
        }
    }
}
