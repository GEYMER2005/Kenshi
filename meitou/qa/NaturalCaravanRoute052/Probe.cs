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
public sealed class NaturalCaravanRoute052 : IMod
{
    const string Lab=@"D:\Kenshi-LEB-Test", Slot="Bridge-QA-FlourInput052";
    const string Town="155-rebirth-INGAME", Owner="defaultEmpireFactionSID";
    const string Source="43.11:12-Newwworld-INGAME", SourceRecord="4028-TwoStorey.mod";
    const string Team="56137-rebirth.mod", Baker="56138-rebirth.mod";
    const string Wheat="1913-gamedata.base", Flour="1932-gamedata.base", Silo="1930-gamedata.base";
    static string? Env(string k)=>Environment.GetEnvironmentVariable("LEB052_NATCAR_ROUTE_"+k);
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
        if(Env("OPT")!="EXACT-NATURAL-CARAVAN-ROUTE-READ-ONLY"||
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
               !Regex.IsMatch(Path.GetFileName(run),@"^NaturalCaravanRoute052-Run-[0-9]{8}-[0-9]{9}$")||
               profile!=Path.Combine(run,"profile")||game!=Path.Combine(run,"game")||
               Path.GetFullPath(ctx.Folder)!=Path.Combine(game,"mods","LEBNaturalCaravanRoute052QA")||
               !new[]{run,profile,game,Path.Combine(game,"mods"),ctx.Folder}.All(Plain)||!VerifiedAssets(game,run)||
               Path.Exists(Path.Combine(profile,"save"))||Directory.EnumerateFileSystemEntries(Path.Combine(game,"mods")).Count()!=1)return;
            ctx.AddSystem("leb-natural-caravan-route-052-read-only",_=>new Watch(ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex) when(ex is IOException or ArgumentException or UnauthorizedAccessException)
        {ctx.LogError("NATCAR_ROUTE052 exact isolate refused: "+ex.GetType().Name);}
    }
    static readonly Dictionary<string,string> Targets=new(StringComparer.Ordinal){["47188-Dialogue.mod"]="18000-gamedata.base",["1161-gamedata.base"]="1088-gamedata.base",["63537-rebirth.mod"]="42097-rebirth.mod"};
    sealed class Watch(Action<string> log):ITickSystem,IWorldReady,IStockFillFilter,ITradeObserver
    {
        sealed record Pack(CharacterId Who,CharacterCold Cold,Inventory Grid,ItemInstance Item,int Qty,string Digest);
        sealed record Cut(Squad Crew,CharacterCold Lead,CharacterId Leader,Vector3 At,int Sector,CharacterId[] Members,Pack[] Rows,int Town,int BoardTown,int StatusTown,int Left,int Target,bool Wandering,bool TargetEligible);
        Cut? bound;RouteGate? gate;bool enabled,done,confound;long deadline,next;int maxWild,maxMerchant,maxRoute;
        void Note(string code,object v)=>log("NATCAR_ROUTE052 "+code+" "+JsonSerializer.Serialize(v));
        bool Scope(World w)=>w.Settings.Server is null&&w.Players.Seats.Count==1&&!w.PerPlayerVendorCats&&w.Start.SaveFolder is null&&w.Players.Seats[0].Held is null;
        public void Ready(World w,bool fromSave){enabled=!fromSave&&Scope(w);deadline=w.Tick+80000;if(enabled)Note("ARMED",new{origin=Town,readOnly=true,nativeTime=true});}
        void End(World w,string why,bool pass=false){done=true;Note("END",new{tick=w.Tick,reason=why,pass,readOnly=true,writes=false,spawned=false,payment=false,continuousLoaded=pass,actor=bound?.Leader.ToString(),maxWild,maxMerchant,maxRoute});}
        static string Digest(ItemInstance i)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new{i.Record,i.Type,i.ItemFunction,i.Quality,i.Level,i.MaterialId,i.CompanyId,i.ColourId,i.Tags,i.ModTag,i.Mark,i.Charges,i.MaxCharges,i.Unique,i.IsLocked,i.Death})));
        static int Site(CampaignTown t)=>t.PlayerTown==0&&t.Nest==0?t.Site:-1;
        static bool TownEligible(PopulationData p,int site)=>site>=0&&site<p.Sites.Count&&p.Sites[site].Town.Type==Meitou.Data.Gameplay.TownType.Town&&p.FactionOfSite(site)>=0;
        static bool Surface(World w,Vector3 p){var z=WorldLayout.ZoneOf(p.X,p.Z);return float.IsFinite(p.X)&&float.IsFinite(p.Y)&&float.IsFinite(p.Z)&&w.ActiveZones?.Contains(z)==true&&w.LoadedZones?.Contains(z)==true&&!w.Walkability.AwaitsMesh(p.X,p.Z)&&w.Walkability.IsOnSurface(p.X,p.Z,p.Y);}
        static int Sector(PopulationSystem pop,int id)
        {
            int[] sectors=pop.WildSites.Where(s=>s.Kind==WildKind.Sector&&pop.WildStatusOf(s.Index)==SiteStatus.Loaded&&pop.WildSquadsOf(s.Index).Contains(id)).Select(s=>s.Index).Distinct().Take(2).ToArray();
            return sectors is [var exact]?exact:-1;
        }
        Cut? Read(World w,PopulationSystem pop,Squad crew,int sector)
        {
            if(sector<0||crew.PlatoonId>=0||!Targets.TryGetValue(crew.TemplateId,out var owner)||pop.Data.FactionId(crew.Faction)!=owner||crew.Faction==w.Player.Faction||
               crew.Ai is not {} ai||ai.Contract is not null||crew.Shop is not {UsesBags:true}||!crew.Members.Contains(crew.Leader)||!w.Characters.IsAlive(crew.Leader)||
               !w.Characters.TryResolveNext(crew.Leader,out int i)||w.Characters.Cold(i) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false},InCombat:false,Fleeing:false} lead||lead.Faction!=crew.Faction||lead.SquadId!=crew.Id)return null;
            var pos=w.Characters.Next[i].Position;if(!Surface(w,pos))return null;
            var rows=new List<Pack>();var grids=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);var items=new HashSet<ItemInstance>(ReferenceEqualityComparer.Instance);
            foreach(var who in crew.Members.OrderBy(x=>x.ToString(),StringComparer.Ordinal))
            {
                if(!w.Characters.IsAlive(who)||!w.Characters.TryResolveNext(who,out int j)||w.Characters.Cold(j) is not {IsPlayer:false,Medical:{Dead:false,Incapacitated:false}} cold||cold.SquadId!=crew.Id||cold.Faction!=crew.Faction)return null;
                if(cold.Inventory?.Backpack?.Contents is not {} grid)continue;
                if(!grids.Add(grid)||!Surface(w,w.Characters.Next[j].Position))return null;
                foreach(var item in grid.Items){if(!items.Add(item)||item.Quantity<=0)return null;rows.Add(new(who,cold,grid,item,item.Quantity,item.Record=="584-gamedata.base"?Digest(item):item.Record));}
            }
            // The very same real previously observed native SKU must exist on an actual worn grid. No virtual rows or repair.
            if(!rows.Any(x=>x.Item.Record=="584-gamedata.base"&&!x.Item.Unique&&!x.Item.Death&&x.Item.Contents is null)||rows.Count>512)return null;
            return new(crew,lead,crew.Leader,pos,sector,crew.Members.ToArray(),rows.ToArray(),pop.Data.TownAt(pos),Site(ai.InTown),Site(lead.StatusTown),Site(ai.TraderLeft),Site(ai.Destination),
              ai.CurrentClass==Meitou.Simulation.Ai.PackageClass.WanderingTrader,TownEligible(pop.Data,Site(ai.Destination)));
        }
        static bool Same(Cut a,Cut b)=>ReferenceEquals(a.Crew,b.Crew)&&ReferenceEquals(a.Lead,b.Lead)&&a.Leader==b.Leader&&a.Members.SequenceEqual(b.Members)&&a.Rows.SequenceEqual(b.Rows);
        public void Filter(World w,in StockFill context,List<ItemInstance> units){if(enabled&&!done&&bound is {} a&&context.Squad==a.Crew.Id)confound=true;}
        public void Traded(World w,in TradeSale sale){if(enabled&&!done&&bound is {} a&&(sale.Seller.Squad==a.Crew.Id||sale.Buyer.Squad==a.Crew.Id))confound=true;}
        public void SlowWorld(World w)
        {
            if(!enabled||done)return;
            if(!Scope(w)||w.SystemOf<PopulationSystem>() is not {} pop){End(w,"world-scope-changed");return;}
            if(w.Tick>deadline){End(w,gate?.Reason??"bounded-no-naturally-present-loaded-caravan-inside-exact-origin");return;}
            if(bound is null)
            {
                if(w.Tick<next)return;next=w.Tick+150;
                var origin=pop.Data.Sites.Where(t=>t.InstanceId==Town&&t.Town.Type==Meitou.Data.Gameplay.TownType.Town).Take(2).ToArray();
                if(origin is not [var site]||pop.Data.FactionId(pop.Data.FactionOfSite(site.Index))!=Owner)return;
                var ids=pop.WildSites.Where(s=>s.Kind==WildKind.Sector&&pop.WildStatusOf(s.Index)==SiteStatus.Loaded).SelectMany(s=>pop.WildSquadsOf(s.Index)).Distinct().ToArray();
                var merchants=ids.Select(w.Squads.Find).OfType<Squad>().Where(s=>Targets.ContainsKey(s.TemplateId)).ToArray();
                var routes=merchants.Where(x=>x.Ai?.CurrentClass==Meitou.Simulation.Ai.PackageClass.WanderingTrader).ToArray();
                maxWild=Math.Max(maxWild,ids.Length);maxMerchant=Math.Max(maxMerchant,merchants.Length);maxRoute=Math.Max(maxRoute,routes.Length);
                var eligible=routes.Select(x=>Read(w,pop,x,Sector(pop,x.Id))).OfType<Cut>().Where(x=>x.Town==site.Index&&x.BoardTown==site.Index&&x.StatusTown==site.Index).Take(2).ToArray();
                if(w.Tick%900<150)Note("CENSUS",new{tick=w.Tick,wild=ids.Length,merchants=merchants.Select(s=>new{id=s.Id,template=s.TemplateId,package=s.Ai?.Current?.Id,classification=s.Ai?.CurrentClass.ToString(),destination=s.Ai?.Destination.Site,inTown=s.Ai?.InTown.Site}),nativeTrader=routes.Length,eligible=eligible.Length});
                if(eligible is not [var chosen])return;
                bound=chosen;gate=new(site.Index);Note("ORIGIN",new{tick=w.Tick,site=Town,actor=chosen.Leader.ToString(),squad=chosen.Crew.Id,template=chosen.Crew.TemplateId,stable=chosen.Lead.LastingId.Value,sector=chosen.Sector,position=new{chosen.At.X,chosen.At.Y,chosen.At.Z},cloth=chosen.Rows.Where(x=>x.Item.Record=="584-gamedata.base").Sum(x=>x.Qty),physicalRows=chosen.Rows.Length});
            }
            var old=bound!;
            if(confound||w.Squads.Find(old.Crew.Id) is not {} current||Read(w,pop,current,Sector(pop,current.Id)) is not {} cut||!Same(old,cut))
            {End(w,"same-loaded-native-member-pack-row-or-untraded-stock-continuity-lost");return;}
            var stage=gate!.State;
            if(!gate.Pulse(w.Tick,cut.At,cut.Town,cut.BoardTown,cut.StatusTown,cut.Left,cut.Target,cut.Wandering,cut.TargetEligible,true))
            {End(w,gate.Reason);return;}
            if(stage!=gate.State||w.Tick%900==0)
                Note("CUT",new{tick=w.Tick,actor=cut.Leader.ToString(),squad=cut.Crew.Id,stage=gate.State.ToString(),target=gate.Target>=0?pop.Data.Sites[gate.Target].InstanceId:null,
                    targetIndex=gate.Target,actualTownIndex=cut.Town,actualTown=cut.Town>=0?pop.Data.Sites[cut.Town].InstanceId:null,cloth=cut.Rows.Where(x=>x.Item.Record=="584-gamedata.base").Sum(x=>x.Qty),physicalRows=cut.Rows.Length,boardTown=cut.BoardTown,statusTown=cut.StatusTown,cut.Left,cut.Target,position=new{cut.At.X,cut.At.Y,cut.At.Z},travel=gate.Travel,sameCargo=true,continuous=true});
            if(gate.State==RouteGate.Stage.Arrived)End(w,gate.Reason,true);
        }
    }
}
