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
using Meitou.Simulation.Carrying;
using Meitou.Simulation.Ai;
using Meitou.Simulation.Locks;
using LivingEconomyBridge.Meitou;
using A=LivingEconomyBridge.Meitou.NativePaidFlowAudit052;

namespace LivingEconomyBridge.Qa;

/// Generic native paid-shopping read-only QA collector; no city, SKU or actor pin.
public sealed class NativePaidFlowCollector052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_PAID_FLOW_"+k);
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
        if(Env("OPT")!="EXACT-GENERIC-NATIVE-PAID-FLOW-READ-ONLY"||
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
               !Regex.IsMatch(Path.GetFileName(run),@"^NativePaidFlow052-Run-[0-9]{8}-[0-9]{9}$")||
               profile!=Path.Combine(run,"profile")||game!=Path.Combine(run,"game")||
               Path.GetFullPath(ctx.Folder)!=Path.Combine(game,"mods","LEBNativePaidFlow052QA")||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run)||
               Path.Exists(Path.Combine(profile,"save"))||Directory.EnumerateFileSystemEntries(Path.Combine(game,"mods")).Count()!=1)return;
            ctx.AddSystem("leb-native-paid-flow-052-read-only",_=>new Watch(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("NATIVE_PAID_FLOW052 exact isolate refused: "+ex.GetType().Name);}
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
    internal static class CandidatePolicy
    {
        internal const int MaxSlots=16384,MaxSquads=16384,MaxSites=4096,MaxBuildings=1024,MaxCandidates=64,MaxGrids=16;
        internal static bool Due(long tick,long due)=>tick>=0&&tick<long.MaxValue&&due>0&&due<=tick+1;
        internal static bool Stationary(Vector3 position,Vector3 velocity)=>Finite(position)&&Finite(velocity)&&velocity.LengthSquared()<=1;
        internal static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
        internal static bool GridAliases(IEnumerable<A.Binding> bindings)
        {
            var rows=bindings.ToArray();
            if(rows.Length>MaxCandidates||rows.Select(b=>b.Actor).Distinct().Count()!=rows.Length||
                rows.Select(b=>b.Bag).Distinct(ReferenceEqualityComparer.Instance).Count()!=rows.Length)return true;
            var grids=new Dictionary<Inventory,(object Home,string Key)>(ReferenceEqualityComparer.Instance);
            var keys=new Dictionary<string,Inventory>(StringComparer.Ordinal);
            foreach(var b in rows)
            foreach(var g in b.Grids)
            {
                if(rows.Any(x=>ReferenceEquals(x.Bag,g.Value)))return true;
                if(grids.TryGetValue(g.Value,out var prior)&&(!ReferenceEquals(prior.Home,b.Home)||prior.Key!=g.Key))return true;
                if(keys.TryGetValue(g.Key,out var exact)&&!ReferenceEquals(exact,g.Value))return true;
                grids[g.Value]=(b.Home,g.Key);keys[g.Key]=g.Value;
            }
            return false;
        }
    }

    sealed class Watch(Action<string> log):ITickSystem,IWorldReady,ITradeObserver
    {
        sealed record Cut(A.Cut Native,object[] Fixtures,string TownRecord,string OwnerRecord,string BuildingRecord);
        readonly A audit=new();
        readonly Dictionary<CharacterId,Cut> prior=[];
        readonly Dictionary<CharacterId,Cut> atCallback=[];
        readonly Dictionary<string,int> rejects=new(StringComparer.Ordinal);
        long openedTick=-1,deadline,callbackCount,qualifiedCount,candidateCount;
        int consumed,retained,reportCount,windowCallbacks;
        bool enabled,done,poisoned;
        void Note(string code,object v)=>log("NATIVE_PAID_FLOW052 "+code+" "+JsonSerializer.Serialize(v));
        void Reject(string why){rejects.TryGetValue(why,out var n);if(n<int.MaxValue)rejects[why]=n+1;}
        void End(World w,string why,bool clean=false)
        {
            if(done)return;done=true;
            Note("END",new{tick=w.Tick,reason=why,pass=clean&&consumed>0&&retained>0,consumed,retained,callbacks=callbackCount,
                qualified=qualifiedCount,candidates=candidateCount,readOnly=true,writes=false,marketWrites=0,orders=0,delivery=false,
                rejects});
        }
        static bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&
            w.Start.SaveFolder is null&&w.Players.Seats[0].Held is null;
        bool Serial(World w)=>Scope(w)&&w.Characters.Phase==TablePhase.SlowWorld&&ReferenceEquals(w.Systems.LastOrDefault(),this);
        public void Ready(World w,bool fromSave)
        {
            enabled=!fromSave&&Scope(w)&&ReferenceEquals(w.Systems.LastOrDefault(),this);
            deadline=w.Tick+30000;
            if(enabled)Note("ARMED",new{tick=w.Tick,deadline,readOnly=true,generic=true,systemLast=true,maxCandidates=CandidatePolicy.MaxCandidates});
            else End(w,"native-serial-scope-or-system-order-unavailable");
        }
        static bool ReadyZone(World w,Vector3 p)
        {
            if(!CandidatePolicy.Finite(p))return false;
            var zone=WorldLayout.ZoneOf(p.X,p.Z);
            return w.ActiveZones?.Contains(zone)==true&&w.LoadedZones?.Contains(zone)==true&&w.RequestedZones?.Contains(zone)==true&&
                !w.Walkability.AwaitsMesh(p.X,p.Z);
        }
        static bool Alias(TownBuilding h,string? key)=>key is not null&&(key==h.Key||key==h.RuntimeKey);
        static bool SameFixtureRefs(Cut a,Cut b)=>a.TownRecord==b.TownRecord&&a.OwnerRecord==b.OwnerRecord&&a.BuildingRecord==b.BuildingRecord&&
            a.Fixtures.Length==b.Fixtures.Length&&a.Fixtures.Zip(b.Fixtures).All(x=>ReferenceEquals(x.First,x.Second));
        static bool BuyerBasic(World w,CharacterId actor,out int slot,out CharacterCold cold,out AiMind mind,out Squad squad,out Inventory bag)
        {
            cold=null!;mind=null!;squad=null!;bag=null!;slot=-1;
            if(!w.Characters.IsAlive(actor)||!w.Characters.TryResolveNext(actor,out slot)||
                w.Characters.Cold(slot) is not {IsPlayer:false,Age:>=.9f,SlaveOwner:<0,SlaveState:0,IsImprisoned:false,InCombat:false,Fleeing:false,
                    Medical:{Dead:false,Incapacitated:false},Inventory:{} actual,Ai:{} ai} c||
                c.NpcClass.ToString()!="Civilian"||c.Faction<0||c.Faction==w.Player.Faction||w.Players.Of(c.Faction) is not null||
                c.OrderQueue.Count!=0||!c.Carrying.IsNone||!c.CarriedBy.IsNone||CarrySystem.Asleep(w.Characters,slot)||
                ai.Behaviour!=AiBehaviour.Shop||ai.ShopAt is null||ai.ShopCounter is null||ai.Walking||
                w.Squads.Find(c.SquadId) is not {} team||team.Id!=c.SquadId||team.Faction!=c.Faction||team.Shop is not null||
                team.Ai?.Contract is not null||team.Members.Count is <1 or >16||team.Members.Count(x=>x==actor)!=1||
                team.Members.Distinct().Count()!=team.Members.Count)return false;
            ref var hot=ref w.Characters.Next[slot];
            if(hot.Dormant||!CandidatePolicy.Stationary(hot.Position,hot.Velocity)||!ReadyZone(w,hot.Position))return false;
            cold=c;mind=ai;squad=team;bag=actual;return true;
        }
        Cut? Capture(World w,CharacterId actor,bool due)
        {
            Cut? No(string why){Reject(why);return null;}
            if(!BuyerBasic(w,actor,out int slot,out var cold,out var mind,out var buyer,out var bag)||
                mind.NextBuyTick<=0||(due&&!CandidatePolicy.Due(w.Tick,mind.NextBuyTick)))return No("buyer-not-exact-due-lawful-stationary");
            var home=mind.ShopAt!;string counter=mind.ShopCounter!;
            var pos=w.Characters.Next[slot].Position;
            if(!Alias(home,w.Walkability.InteriorNear(pos,1))||!ReadyZone(w,home.Position)||
                w.Fixtures.IsDestroyed(home)||home.ResidentsTemplate is null||string.IsNullOrEmpty(home.BuildingId))
                return No("native-exact-home-interior-or-ready");
            if(w.SystemOf<PopulationSystem>()?.Data is not {} pop||pop.Sites.Count>CandidatePolicy.MaxSites||
                pop.Sites.Where(s=>s.Index==buyer.Town).Take(2).ToArray() is not [var town]||
                town.InstanceId is not {} townId||pop.Sites.Count(s=>s.InstanceId==townId)!=1||
                town.Buildings.Count>CandidatePolicy.MaxBuildings||
                town.Buildings.Where(h=>Alias(home,h.Key)).Take(2).ToArray() is not [var indexed]||!ReferenceEquals(indexed,home))
                return No("exact-town-home-scope");
            int owner=pop.FactionOfSite(town.Index);
            if(owner<0||pop.FactionId(owner) is not {} ownerRecord||owner!=buyer.Faction||owner!=cold.Faction||owner==w.Player.Faction||w.Players.Of(owner) is not null||
                pop.LevelOwnerOf(home,owner)!=owner||!NativeShopAuthority.Contains(w.SystemOf<AiSystem>(),town.Index,home,out _))
                return No("native-town-owner-or-shop-index");
            var teams=w.Squads.All.Take(CandidatePolicy.MaxSquads+1).ToArray();
            if(teams.Length>CandidatePolicy.MaxSquads)return No("native-squad-census-cap");
            var shops=teams.Where(s=>ReferenceEquals(s.Ai?.OwnHome??s.HomeBuilding,home)&&s.Shop is {Building:not null}).Take(2).ToArray();
            if(shops is not [var seller]||seller.Id==buyer.Id||seller.Faction!=owner||seller.Town!=town.Index||
                !ReferenceEquals(w.Squads.Find(seller.Id),seller)||seller.TemplateId!=home.ResidentsTemplate||
                seller.Shop is not {} shop||!Alias(home,shop.Building)||shop.Terms.Site!=town.Index||
                teams.Count(s=>s.Shop is {Building:{} k}&&Alias(home,k))!=1||
                !w.Characters.IsAlive(seller.Leader)||!w.Characters.TryResolveNext(seller.Leader,out int leader)||
                w.Characters.Cold(leader) is not {IsPlayer:false,Medical:{Dead:false}} sellerCold||
                sellerCold.SquadId!=seller.Id||sellerCold.Faction!=owner)
                return No("exact-native-resident-seller-purse");
            var declarations=home.Fixtures.Where(f=>f.SellsToShoppers).Take(CandidatePolicy.MaxGrids+1).ToArray();
            if(declarations.Length is <1 or >CandidatePolicy.MaxGrids||declarations.Select(d=>d.Id).Distinct(StringComparer.Ordinal).Count()!=declarations.Length)
                return No("native-shopper-grid-cap-or-duplicate");
            var grids=new Dictionary<string,Inventory>(StringComparer.Ordinal);
            var refs=new List<object>();
            bool contact=false;
            foreach(var d in declarations.OrderBy(d=>d.Id,StringComparer.Ordinal))
            {
                if(w.Fixtures.Find(d.Id) is not {} fixture||fixture.Contents is not {} current||fixture.Floor is not {} floor||
                    fixture.RecordId!=d.RecordId||fixture.Owner!=owner||!Alias(home,floor.Building)||!ReadyZone(w,fixture.Position)||
                    w.Machines.Find(d.Id) is not null||ReferenceEquals(current,bag)||grids.Values.Any(x=>ReferenceEquals(x,current)))
                    return No("actual-native-store-grid-owner-floor-alias");
                grids.Add(d.Id,current);refs.Add(fixture);
                if(d.Id==counter)contact=FixtureRegistry.AtFixture(fixture,pos,false);
            }
            // Native AtStore calls the same AtFixture predicate plus InStoreRoom; the latter's
            // broad fallback is not used as authority: require exact native InteriorNear above.
            if(!contact||!grids.ContainsKey(counter))return No("exact-native-counter-contact");
            var binding=new A.Binding(townId,home.Key,counter,owner,buyer.Id,seller.Id,actor,buyer.Members.ToArray(),w,home,buyer,seller,bag,grids);
            if(A.Capture(w.Tick,CityFlow.Hour(w.GameHours),binding,pos,mind.NextBuyTick,buyer.Money,seller.Money,w.Player.Money) is not {} cut)
                return No("native-inventory-variant-or-cut-cap");
            return new(cut,refs.ToArray(),town.Town.Id,ownerRecord,home.BuildingId);
        }

        public void Traded(World w,in TradeSale sale)
        {
            if(!enabled)return;
            if(done){return;}
            callbackCount++;
            if(!Serial(w)||openedTick!=sale.Tick-1||w.Tick!=sale.Tick)
            {poisoned=true;Reject("callback-outside-adjacent-serial-window");return;}
            if(++windowCallbacks>256){poisoned=true;Reject("native-callback-window-cap");return;}
            audit.Callback(sale); // EVERY native kind, including unqualified or non-shopping.
            if(sale.Kind!=TradeSaleKind.Shopping||!prior.TryGetValue(sale.Buyer.Character,out var before))return;
            if(atCallback.ContainsKey(sale.Buyer.Character)){Reject("duplicate-callback-actor");return;}
            var next=Capture(w,sale.Buyer.Character,false);
            if(next is null||!SameFixtureRefs(before,next)){Reject("callback-native-authority-drift");return;}
            atCallback.Add(sale.Buyer.Character,next);
        }
        static long Quantity(A.Row[] rows,string item,string variant)=>rows.Where(r=>r.Record==item&&r.Variant==variant).Sum(r=>(long)r.Units);
        void Report(World w,A.Receipt receipt,Cut before,Cut callback,Cut end)
        {
            if(!audit.Take(receipt,w.Tick,w)){Reject("native-warm-ticket-not-issued");poisoned=true;return;}
            qualifiedCount++;if(receipt.Intake==A.Route.EligibleConsumedOnly)consumed++;else retained++;
            var b=before.Native;var a=callback.Native;var z=end.Native;
            var grid=b.Native.Grids[receipt.Grid];
            bool sameObject=receipt.Intake==A.Route.AlreadyCountedNativeDelivered&&a.BagRows.Where(x=>x.Record==receipt.Item&&x.Variant==receipt.Variant).SingleOrDefault() is {} one&&
                z.BagRows.Any(x=>ReferenceEquals(x.Object,one.Object));
            Note("PAID",new{tick=w.Tick,beforeTick=b.Tick,callbackTick=a.Tick,endTick=z.Tick,route=receipt.Intake.ToString(),
                receipt.Town,building=b.Native.Building,townRecord=before.TownRecord,ownerRecord=before.OwnerRecord,buildingRecord=before.BuildingRecord,
                actor=receipt.Actor.ToString(),buyerSquad=receipt.Buyer,sellerSquad=receipt.Seller,owner=b.Native.Owner,
                members=b.Native.Members.Select(x=>x.ToString()).ToArray(),site=receipt.Grid,counter=b.Native.Counter,record=receipt.Item,
                receipt.Units,price=receipt.Cats,digest=receipt.Variant,buyerBefore=b.BuyerMoney,buyerAfter=z.BuyerMoney,
                sellerBefore=b.SellerMoney,sellerAfter=z.SellerMoney,playerBefore=b.PlayerMoney,playerAfter=z.PlayerMoney,
                stockBefore=Quantity(b.GridRows[receipt.Grid],receipt.Item,receipt.Variant),stockAfter=Quantity(z.GridRows[receipt.Grid],receipt.Item,receipt.Variant),
                bagBefore=Quantity(b.BagRows,receipt.Item,receipt.Variant),bagAfter=Quantity(z.BagRows,receipt.Item,receipt.Variant),
                sameGrid=ReferenceEquals(grid,z.Native.Grids[receipt.Grid]),sameBag=ReferenceEquals(b.Native.Bag,z.Native.Bag),
                sameObject,delivered=receipt.Intake==A.Route.AlreadyCountedNativeDelivered,retained=receipt.Intake==A.Route.AlreadyCountedNativeDelivered,
                sameWorld=true,sameContact=true,confounded=false,readOnly=true,writes=false,delivery=false,marketWrites=0});
        }

        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            if(!Serial(w)||poisoned){End(w,"native-callback-or-system-order-confounded");return;}
            if(openedTick>=0)
            {
                if(w.Tick!=openedTick+1){End(w,"native-tick-continuity-gap");return;}
                var cuts=new List<(A.Cut Callback,A.Cut End)>();
                var ends=new Dictionary<CharacterId,Cut>();
                foreach(var (actor,mid) in atCallback)
                {
                    if(Capture(w,actor,false) is {} end&&SameFixtureRefs(mid,end))
                    {cuts.Add((mid.Native,end.Native));ends.Add(actor,end);}
                    else Reject("end-native-authority-or-contact-drift");
                }
                var receipts=audit.Close(w.Tick,cuts);
                foreach(var receipt in receipts)
                {
                    if(reportCount>=128){End(w,"native-receipt-log-cap");return;}
                    reportCount++;Report(w,receipt,prior[receipt.Actor],atCallback[receipt.Actor],ends[receipt.Actor]);
                }
                if(poisoned){End(w,"native-ticket-confounded");return;}
                if(consumed>0&&retained>0){End(w,"native-both-paid-routes-witnessed",true);return;}
            }
            if(w.Tick>=deadline){End(w,consumed+retained>0?"native-one-paid-route-timeout":"native-no-paid-receipt-timeout",true);return;}
            prior.Clear();atCallback.Clear();windowCallbacks=0;
            if(w.Characters.HighWater>CandidatePolicy.MaxSlots){End(w,"native-character-census-cap");return;}
            var hot=w.Characters.Next;
            for(int i=0;i<hot.Length;i++)
            {
                if(!hot[i].Alive||hot[i].Dormant||w.Characters.Cold(i)?.Ai is not {Behaviour:AiBehaviour.Shop,NextBuyTick:>0} ai||
                    !CandidatePolicy.Due(w.Tick,ai.NextBuyTick))continue;
                var actor=new CharacterId(i,hot[i].Generation);
                candidateCount++;
                if(Capture(w,actor,true) is not {} cut)continue;
                if(prior.Count>=CandidatePolicy.MaxCandidates){End(w,"native-due-candidate-cap");return;}
                prior.Add(actor,cut);
            }
            if(CandidatePolicy.GridAliases(prior.Values.Select(x=>x.Native.Native))){End(w,"native-cross-home-grid-or-bag-alias");return;}
            if(!audit.Begin(w.Tick,prior.Values.Select(x=>x.Native))){End(w,"native-candidate-cut-refused");return;}
            openedTick=w.Tick;
            if(w.Tick%900==0)Note("SAMPLE",new{tick=w.Tick,slots=hot.Length,dueCandidates=candidateCount,exact=prior.Count,callbacks=callbackCount,qualified=qualifiedCount,
                consumed,retained,rejects});
        }
    }
}
