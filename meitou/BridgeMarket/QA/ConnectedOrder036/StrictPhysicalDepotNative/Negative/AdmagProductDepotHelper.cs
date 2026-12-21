using System;
using LivingEconomyBridge.ConnectedOrder;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Security.Cryptography;
using Meitou.Data.Fcs;
using Meitou.Data.Save;
using Meitou.Data.World;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Population;

public sealed class AdmagProductDepotHelperQa : IMod
{
    const string QaRoot=@"D:\Kenshi-Dot-QA-Market036-1219";
    const string SealSha="7480413C1427948F709B5BB50696267128C0BB218C5D6C943E1107EFDEA3453F";
    const string Quick="1E6E3C32B065BA2E275C315CD592E595B451B76DF98A06A11178C75617BA0DCA";
    const string ZoneFile="1226D01D7DC4F957A11CE342D53C2C3B8819CE09BFB0EF898611AD5A91EE5A1B";
    const string Site="1-zone12.35-INGAME", Definition="5351-furniture_otto.mod", Owner="11624-Dialogue (10).mod";
    const string OwnerRecord="1-zone12.35-INGAME-S23", InventoryRecord="1-zone12.35-INGAME-inventory", ArchivedItem="67159-zone12.35-INGAME";
    const string Sku="12617-nodes_otto.mod", Material="5263-lanterns_otto.mod";
    const int Town=244, FinalTick=4200;
    static readonly ZoneCoordinate Zone=WorldLayout.ZoneOf(-89232.62,15330.554);
    static readonly StringComparison Comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_M12_MODE")!="admag-product-depot-helper-read-only-v1")return;
        try
        {
            var seal=SealedSlot.Create();
            seal.Verify();
            ctx.AddSystem("m12-admag-product-depot-helper-observer",_=>new Probe(seal,ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex){ ctx.LogError("M12_HELPER_DISABLED "+ex.GetType().Name+" "+ex.Message); }
    }

    sealed class SealedSlot(string root,string lane,string profile,string slot,Dictionary<string,string> expected)
    {
        public readonly string PathValue=slot;
        static readonly StringComparer Comparer=OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal;
        static string Normal(string? p)
        {
            if(string.IsNullOrEmpty(p)||!Path.IsPathFullyQualified(p))throw new InvalidOperationException("not absolute QA path");
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(p));
        }
        public bool IsExact(string? value)=>!string.IsNullOrEmpty(value)&&Path.IsPathFullyQualified(value)&&
            string.Equals(Normal(value),PathValue,Comparison);
        static void NoLink(string p,bool directory)
        {
            var a=File.GetAttributes(p);
            if(a.HasFlag(FileAttributes.ReparsePoint)||a.HasFlag(FileAttributes.Directory)!=directory)
                throw new InvalidOperationException("linked or wrong-kind QA path");
        }
        static void Marker(string p,string value)
        {
            NoLink(p,false);
            if(new FileInfo(p).Length is <=0 or >128||File.ReadAllText(p).Trim()!=value)
                throw new InvalidOperationException("QA marker mismatch");
        }
        public static SealedSlot Create()
        {
            var root=Normal(QaRoot);
            var profile=Normal(Environment.GetEnvironmentVariable("MEITOU_DATA_DIR"));
            var lane=Normal(Path.GetDirectoryName(profile));
            if(Path.GetFileName(profile)!="profile"||
               !Path.GetFileName(lane).StartsWith("tz06-m12-admag-product-depot-helper-",StringComparison.Ordinal)||
               !string.Equals(Path.GetDirectoryName(lane),root,Comparison))
                throw new InvalidOperationException("not exact isolated QA lane");
            var slot=Normal(Path.Combine(profile,"save","Bridge-QA-Limits"));
            if(!string.Equals(slot,Normal(Environment.GetEnvironmentVariable("BRIDGE_TZ06_M12_SLOT")),Comparison))
                throw new InvalidOperationException("explicit clone slot mismatch");
            var argv=Environment.GetCommandLineArgs();
            var load=Array.IndexOf(argv,"--load");
            if(load<0||load+1>=argv.Length||argv.Count(x=>x=="--load")!=1||
                !string.Equals(Normal(argv[load+1]),slot,Comparison)||
                argv.Any(x=>x is "--new-game" or "--continue" or "--import" or "--reset-squad-positions" or "--sandbox" or "--terrain-sandbox" or "--duel" or "--battle" or "--no-population" or "--listen" or "--join"))
                throw new InvalidOperationException("not ordinary exact clone --load");
            using var f=typeof(AdmagProductDepotHelperQa).Assembly.GetManifestResourceStream("Admag.SealedManifest")
                ??throw new InvalidOperationException("embedded seal missing");
            using var data=new MemoryStream();f.CopyTo(data);
            if(data.Length is <=0 or >65536||Convert.ToHexString(SHA256.HashData(data.ToArray()))!=SealSha)
                throw new InvalidOperationException("embedded seal digest mismatch");
            data.Position=0; using var reader=new StreamReader(data,System.Text.Encoding.UTF8,true);
            var expected=new Dictionary<string,string>(Comparer);
            while(reader.ReadLine() is {} line)
            {
                var parts=line.Split('\t');
                if(parts is not [var hash,var rel]||hash.Length!=64||!hash.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F')||
                   rel.Length is <=0 or >256||rel.Contains('\\')||rel.Contains(':')||
                   rel.Split('/').Any(s=>s is "" or "." or "..")||!expected.TryAdd(rel,hash))
                   throw new InvalidOperationException("malformed slot seal");
            }
            if(expected.Count!=161||expected.GetValueOrDefault("quick.save")!=Quick||expected.GetValueOrDefault("zone/zone.12.35.zone")!=ZoneFile)
                throw new InvalidOperationException("not exact Admag seed seal");
            return new SealedSlot(root,lane,profile,slot,expected);
        }
        public void Verify()
        {
            foreach(var p in new[]{root,lane,profile,Path.Combine(profile,"save"),PathValue})NoLink(p,true);
            Marker(Path.Combine(root,".bridge-market-qa"),"BRIDGE-MARKET-QA/1");
            Marker(Path.Combine(lane,".bridge-m12-admag-product-depot-helper-qa"),"BRIDGE-M12-ADMAG-PRODUCT-DEPOT-HELPER/1 "+SealSha);
            var seen=new HashSet<string>(Comparer);
            var work=new Stack<string>();work.Push(PathValue);
            int directories=0;long bytes=0;
            while(work.TryPop(out var dir))
            {
                if(++directories>32)throw new InvalidOperationException("slot dir cap");
                foreach(var path in Directory.EnumerateFileSystemEntries(dir))
                {
                    var attrs=File.GetAttributes(path);
                    if(attrs.HasFlag(FileAttributes.ReparsePoint))throw new InvalidOperationException("linked save member");
                    if(attrs.HasFlag(FileAttributes.Directory)){work.Push(path);continue;}
                    var rel=Path.GetRelativePath(PathValue,path).Replace('\\','/');
                    if(!expected.TryGetValue(rel,out var hash)||!seen.Add(rel))
                       throw new InvalidOperationException("unexpected exact slot member");
                    using var file=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                    bytes+=file.Length;
                    if(bytes>32L*1024*1024||Convert.ToHexString(SHA256.HashData(file))!=hash)
                       throw new InvalidOperationException("slot member digest mismatch");
                }
            }
            if(seen.Count!=expected.Count)throw new InvalidOperationException("incomplete slot seal");
        }
    }

    sealed class Probe(SealedSlot seal,Action<string> log):ITickSystem,IWorldReady
    {
        World? exactWorld;
        bool seenReady,done,siteProven,rawSeen,rawAbsentAtQualifiedSite,exactGridSeen,archiveMatchSeen;
        int matched, mismatched;
        long next;
        int transitions=24;
        string? last;
        static string Bit(bool x)=>x?"true":"false";
        static string S<T>(T? v) where T:struct=>v?.ToString()??"unknown";
        static bool ExactCargo(ItemInstance i)=>i.Record==Sku&&i.MaterialId==Material&&i.Quantity>0&&!i.Unique&&!i.Death&&
          !i.Rotated&&!i.IsLocked&&i.Contents is null&&i.Lock is null&&i.Mark==StolenMark.None&&i.Level==0&&(int)i.ItemFunction==0&&
          i.Quality==1&&i.Charges==1&&i.LimbDamage==0&&i.LimbWear==0&&i.LimbStun==0&&string.IsNullOrEmpty(i.TagOf("living-economy-bridge"));
        static string Id(string? x)=>string.IsNullOrWhiteSpace(x)?"none":x;

        public void Ready(World w,bool fromSave)
        {
            try
            {
                if(seenReady||!fromSave||w.Start.Kind!=WorldStartKind.Load||!seal.IsExact(w.Start.SaveFolder)||
                    w.Settings.Server is not null||w.Players.Seats.Count!=1)
                {End("not-one-exact-ordinary-cold-load");return;}
                seenReady=true;
                seal.Verify();
                var save=SaveGame.Load(seal.PathValue);
                if(save.RejectedFiles.Count!=0||!save.Zones.TryGetValue(Zone,out var z)||
                   z.BuildingList?.Instances.Where(x=>x.Id==Site).Take(2).ToArray() is not [var site]||
                   site.Target!=Definition||site.States.Count!=site.States.Distinct(StringComparer.Ordinal).Count())
                {End("archive-site-unproved");return;}
                var states=z.File.Records.Where(x=>site.States.Contains(x.StringId)).ToArray();
                if(states.Where(x=>x.RecordType==FcsRecordType.GamestateBuilding).ToArray() is not [var owner]||
                   states.Where(x=>x.RecordType==FcsRecordType.InventoryState).ToArray() is not [var stock]||
                   owner.StringId!=OwnerRecord||owner.Strings.GetValueOrDefault("owner faction ID")!=Owner||stock.StringId!=InventoryRecord||
                   SaveInventory.Read(z.File,stock).ToArray() is not [var lot]||lot.Source?.StringId!=ArchivedItem||
                   lot.BaseId!=Sku||lot.MaterialId!=Material||lot.Quantity!=3||lot.Quality!=1||lot.Charges!=1||
                   lot.Section!="backpack_content"||lot.Level!=0||lot.Death||lot.Unique||lot.Rotated||lot.Contents is not null||
                   lot.Lock is not null||!string.IsNullOrEmpty(lot.ModTag))
                {End("archive-owner-or-exact-physical-row-unproved");return;}
                exactWorld=w;
                log(FormattableString.Invariant($"M12_HELPER_READY tick={w.Tick} start={w.Start.Kind} sealedFiles=161 seed={Quick} zone={Zone} archiveSite={Site} archiveOwner={Owner} archiveItem={ArchivedItem} archiveUnits=3 diskOnly=True"));
            }
            catch(Exception e){End("cold-scope-or-archive-error-"+e.GetType().Name);}
        }

        public void SlowWorld(World w)
        {
            if(done||!ReferenceEquals(w,exactWorld)||w.Tick<240||w.Tick<next)return;
            try
            {
                if(w.Start.Kind!=WorldStartKind.Load||!seal.IsExact(w.Start.SaveFolder)||
                   w.Settings.Server is not null||w.Players.Seats.Count!=1)
                {End("native-world-or-slot-changed");return;}
                if(w.Characters.Phase!=TablePhase.SlowWorld)return;
                next=w.Tick+(w.Tick>=2250&&w.Tick<3000?30:90);
                var pop=w.SystemOf<PopulationSystem>();
                var town=pop?.Data.Sites.Where(t=>t.Index==Town).Take(2).ToArray();
                string townStatus=town is [var townSite]?pop!.StatusOf(townSite.Index).ToString():"unknown";
                string townOwner=town is [var t]?(pop!.Data.FactionId(pop.Data.FactionOfSite(t.Index))??"unknown"):"unknown";
                bool? requested=w.RequestedZones?.Contains(Zone),loaded=w.LoadedZones?.Contains(Zone),active=w.ActiveZones?.Contains(Zone);
                var site=w.Buildings.Find(Site);
                var siteWhy=new List<string>();
                if(pop is null||town is not [var _]||townStatus!="Loaded"||townOwner!=Owner)siteWhy.Add("town-not-exact-active-owner");
                if(active!=true)siteWhy.Add("exact-zone-not-active");
                if(site is null)siteWhy.Add("buildsite-absent");
                else
                {
                    if(site.Id!=Site||site.Record!=Definition||site.Zone!=Zone)siteWhy.Add("buildsite-id-definition-or-zone");
                    if(!site.TownBuilt||!site.Complete||site.Destroyed||site.Stowed)siteWhy.Add("buildsite-not-complete-live-townbuilt");
                    if(site.TownSiteIndex!=Town||site.Owner==w.Player.Faction||pop?.Data.FactionId(site.Owner)!=Owner)siteWhy.Add("buildsite-owner-or-town");
                }
                bool exactSite=siteWhy.Count==0;
                siteProven|=exactSite;
                var m=w.Machines.Find(Site); // read exactly one key; no Ensure, restore, hydration or world action.
                var data=m?.Data;
                var grid=m?.Storage;
                var machineWhy=new List<string>();
                if(m is null)machineWhy.Add("registry-entry-absent");
                else
                {
                    if(m.Site!=Site)machineWhy.Add("machine-site-key");
                    if(data is null)machineWhy.Add("machine-data-absent");
                    else
                    {
                        if(data.Id!=Definition)machineWhy.Add("machine-definition");
                        if(!data.IsStorage)machineWhy.Add("machine-data-not-storage");
                    }
                    if(m.ShopStock)machineWhy.Add("machine-shop-stock");
                    if(grid is null)machineWhy.Add("machine-storage-grid-absent");
                    if(grid is not null&&w.Squads.All.Any(s=>ReferenceEquals(s.Shop?.Stock,grid)))machineWhy.Add("machine-grid-aliases-shop-stock");
                }
                if(exactSite&&loaded==true&&site is not null)
                {
                    var excluded=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
                    foreach(var squad in w.Squads.All)
                        if(squad.Shop?.Stock is {} stock)excluded.Add(stock);
                    // Wrong owner is a deliberate argument only; do not resolve or modify another faction.
                    int wrongOwner=site.Owner==int.MaxValue?0:int.MaxValue;
                    var good=PhysicalDepotRead.Read(w,Site,site.Owner,excluded);
                    var wrong=PhysicalDepotRead.Read(w,Site,wrongOwner,excluded);
                    bool expected=m is null&&good.State==PhysicalDepotRead.Status.UnknownMachine&&good.Grid is null&&
                        wrong.State==PhysicalDepotRead.Status.UnknownSite&&wrong.Grid is null;
                    if(expected)matched++;else mismatched++;
                    log($"M12_HELPER_CASE tick={w.Tick} zone={Zone} exactSite={Site} ownerId={site.Owner} wrongOwnerId={wrongOwner} town={townStatus} requested={S(requested)} loaded={S(loaded)} active={S(active)} rawMachine={(m is null?"absent":"present")} exactOwner={good.State} exactGridNull={Bit(good.Grid is null)} wrongOwner={wrong.State} wrongGridNull={Bit(wrong.Grid is null)} expected={Bit(expected)} readOnly=True");
                }
                rawSeen|=m is not null;
                rawAbsentAtQualifiedSite|=exactSite&&m is null;
                int? cells=null;long? total=null,exactQty=null;
                string physical="unknown";
                string rows="none-attested";
                if(exactSite&&machineWhy.Count==0&&grid is not null)
                {
                    var items=grid.Items.Take(257).ToArray();
                    if(items.Length<=256&&items.All(x=>x.Quantity>0&&!string.IsNullOrEmpty(x.Record)))
                    {
                        cells=items.Length;total=items.Sum(x=>(long)x.Quantity);exactQty=items.Where(ExactCargo).Sum(x=>(long)x.Quantity);
                        physical=items.Length==1&&exactQty==3&&total==3?"exact-archive-compatible":"known-physical-other";
                        rows=string.Join(";",items.GroupBy(x=>(x.Record,x.MaterialId,x.Quality,x.Charges,x.Level))
                            .Take(16).Select(g=>FormattableString.Invariant($"{g.Key.Record}/{g.Key.MaterialId}/q{g.Key.Quality:R}/c{g.Key.Charges:R}/l{g.Key.Level}:{g.Sum(x=>(long)x.Quantity)}")));
                        if(items.Length==0)rows="observed-empty";
                        exactGridSeen=true;
                        archiveMatchSeen|=physical=="exact-archive-compatible";
                    }
                    else {machineWhy.Add("storage-census-nonpositive-invalid-or-over-cap");}
                }
                string signature=$"zone={Zone} requested={S(requested)} loaded={S(loaded)} active={S(active)} townState={townStatus} townOwner={townOwner} townLayoutContainsSite={S(town is [var t0]?(bool?)t0.Buildings.Any(x=>x.Key==Site):null)} "+
                    $"buildsiteRaw={(site is null?"absent":"present")} siteExact={Bit(exactSite)} siteOwner={Id(site is null?null:pop?.Data.FactionId(site.Owner))} siteDef={Id(site?.Record)} siteReject={string.Join(",",siteWhy.DefaultIfEmpty("none"))} "+
                    $"rawMachine={(m is null?"absent":"present")} machineSite={Id(m?.Site)} machineDef={Id(data?.Id)} isStorage={S(data?.IsStorage)} isProducer={S(data?.IsProducer)} hasFarm={S(data is null?(bool?)null:data.Farm is not null)} shopStock={S(m?.ShopStock)} rawStorageRef={(grid is null?"absent":"present")} filterReject={string.Join(",",machineWhy.DefaultIfEmpty("none"))} "+
                    $"physical={physical} cells={S(cells)} qty={S(total)} exactCargoQty={S(exactQty)} rows={rows}";
                if(w.Tick is >=2460 and <=2520||w.Tick>=FinalTick||signature!=last&&transitions-->0)
                    log($"M12_HELPER_LIVE tick={w.Tick} {signature}");
                last=signature;
                if(w.Tick>=FinalTick){seal.Verify();End("window-complete-seal-rechecked");}
            }
            catch(Exception e){End("read-only-observer-error-"+e.GetType().Name);}
        }
        void End(string why)
        {
            if(done)return;done=true;
            log($"M12_HELPER_END reason={why} expectedPairSeen={Bit(matched>0 && mismatched==0)} expectedPairSamples={matched} unexpectedPairSamples={mismatched} exactOwnedSiteSeen={Bit(siteProven)} rawMachineSeen={Bit(rawSeen)} rawMachineMissingWhenExactSite={Bit(rawAbsentAtQualifiedSite)} exactPhysicalGridSeen={Bit(exactGridSeen)} archiveCompatibleLiveStock={Bit(archiveMatchSeen)} windowOrTradeNotObserved=True");
        }
    }
}
