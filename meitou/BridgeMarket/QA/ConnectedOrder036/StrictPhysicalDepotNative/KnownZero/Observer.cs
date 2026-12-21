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

public sealed class PlayerStorageZeroQa : IMod
{
    const string QaRoot=@"D:\Kenshi-Dot-QA-Market036-1219";
    const string SealSha="5F65FD67BD1C5FE2EACD33F1A12DF01FEB68B1DA3B5BE4C5765A6027F6039F49";
    const string Quick="A7E9AA4672CE1123810936EA71124968246FBEFF8290799B2EB6A92F2CC99206";
    const string ZoneFile="4EC9B833B1559D1B0FA2DB1398BA3318CD337390F724E9BA4A6C7045295D1BA5";
    const string Site="1-zone20.32-INGAME",Definition="1950-gamedata.base",Owner="204-gamedata.base",OwnerState="1-zone20.32-INGAME-S23";
    const int FinalTick=3000;
    static readonly ZoneCoordinate Zone=WorldLayout.ZoneOf(-50964,2947);
    static readonly StringComparison Comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;

    public void Initialize(ModContext ctx)
    {
        if(Environment.GetEnvironmentVariable("BRIDGE_TZ06_M12_MODE")!="player-storage-zero-read-only-v1")return;
        try
        {
            var seal=SealedSlot.Create();
            seal.Verify();
            ctx.AddSystem("m12-player-storage-zero-observer",_=>new Probe(seal,ctx.Log),SystemAnchor.End);
        }
        catch(Exception ex){ ctx.LogError("M12_ZERO_DISABLED "+ex.GetType().Name+" "+ex.Message); }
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
               !Path.GetFileName(lane).StartsWith("tz06-m12-player-storage-zero-",StringComparison.Ordinal)||
               !string.Equals(Path.GetDirectoryName(lane),root,Comparison))
                throw new InvalidOperationException("not exact isolated QA lane");
            var slot=Normal(Path.Combine(profile,"save","Bridge-QA-Smoke"));
            if(!string.Equals(slot,Normal(Environment.GetEnvironmentVariable("BRIDGE_TZ06_M12_SLOT")),Comparison))
                throw new InvalidOperationException("explicit clone slot mismatch");
            var argv=Environment.GetCommandLineArgs();
            var load=Array.IndexOf(argv,"--load");
            if(load<0||load+1>=argv.Length||argv.Count(x=>x=="--load")!=1||
                !string.Equals(Normal(argv[load+1]),slot,Comparison)||
                argv.Any(x=>x is "--new-game" or "--continue" or "--import" or "--reset-squad-positions" or "--sandbox" or "--terrain-sandbox" or "--duel" or "--battle" or "--no-population" or "--listen" or "--join"))
                throw new InvalidOperationException("not ordinary exact clone --load");
            using var f=typeof(PlayerStorageZeroQa).Assembly.GetManifestResourceStream("Zero.SealedManifest")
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
            if(expected.Count!=7||expected.GetValueOrDefault("quick.save")!=Quick||expected.GetValueOrDefault("zone/zone.20.32.zone")!=ZoneFile)
                throw new InvalidOperationException("not exact player-storage seed seal");
            return new SealedSlot(root,lane,profile,slot,expected);
        }
        public void Verify()
        {
            foreach(var p in new[]{root,lane,profile,Path.Combine(profile,"save"),PathValue})NoLink(p,true);
            Marker(Path.Combine(root,".bridge-market-qa"),"BRIDGE-MARKET-QA/1");
            Marker(Path.Combine(lane,".bridge-m12-player-storage-zero-qa"),"BRIDGE-M12-PLAYER-STORAGE-ZERO/1 "+SealSha);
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
        Inventory? pinned;
        bool seenReady,done;
        long next;
        int zeros,qualified,unexpected;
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
                    owner.StringId!=OwnerState||owner.Strings.GetValueOrDefault("owner faction ID")!=Owner||
                    states.Any(x=>x.RecordType==FcsRecordType.InventoryState))
                {End("archive-owner-or-absent-linked-inventory-state-unproved");return;}
                exactWorld=w;
                log($"M12_ZERO_READY tick={w.Tick} start={w.Start.Kind} sealedFiles=7 seed={Quick} zone={Zone} archiveSite={Site} archiveOwner={Owner} archiveInventoryLink=absent diskDoesNotProveZero=True");
            }
            catch(Exception e){End("cold-scope-or-archive-error-"+e.GetType().Name);}
        }
        public void SlowWorld(World w)
        {
            if(done||!ReferenceEquals(w,exactWorld)||w.Tick<next||w.Characters.Phase!=TablePhase.SlowWorld)return;
            try
            {
                if(w.Start.Kind!=WorldStartKind.Load||!seal.IsExact(w.Start.SaveFolder)||
                   w.Settings.Server is not null||w.Players.Seats.Count!=1)
                {End("native-world-or-slot-changed");return;}
                next=w.Tick+30;
                bool? active=w.ActiveZones?.Contains(Zone),loaded=w.LoadedZones?.Contains(Zone);
                var site=w.Buildings.Find(Site);
                var m=w.Machines.Find(Site);
                var data=m?.Data;
                if(site is {Complete:true,Destroyed:false,Stowed:false,TownBuilt:false}&&site.Id==Site&&site.Record==Definition&&site.Zone==Zone&&
                   site.Owner==w.Player.Faction&&active==true&&loaded==true)
                {
                    qualified++;
                    var excluded=new HashSet<Inventory>(ReferenceEqualityComparer.Instance);
                    bool fixtureAlias=false;
                    foreach(var squad in w.Squads.All)
                    {
                        if(squad.Shop is not {} shop)continue;
                        excluded.Add(shop.Stock);
                        foreach(var key in shop.Containers)
                        {
                            fixtureAlias|=key==Site;
                            if(w.Fixtures.Find(key)?.Contents is {} g)excluded.Add(g);
                        }
                    }
                    var exact=PhysicalDepotRead.Read(w,Site,site.Owner,excluded);
                    var wrong=PhysicalDepotRead.Read(w,Site,site.Owner==int.MaxValue?0:int.MaxValue,excluded);
                    bool sameRef=exact.Grid is not null&&ReferenceEquals(m?.Storage,exact.Grid);
                    bool realGrid=exact.State==PhysicalDepotRead.Status.Exact&&sameRef&&!fixtureAlias;
                    int? cells=null;long? units=null;string aliasStatus="not-tested";
                    if(realGrid&&exact.Grid is {} root)
                    {
                        var rows=root.Items.Take(257).ToArray();
                        if(rows.Length<=256&&rows.All(r=>r.Quantity>0)){cells=rows.Length;units=rows.Sum(r=>(long)r.Quantity);}
                        var aliasDenied=PhysicalDepotRead.Read(w,Site,site.Owner,new HashSet<Inventory>(excluded,ReferenceEqualityComparer.Instance){root});
                        aliasStatus=aliasDenied.State+":"+(aliasDenied.Grid is null?"null":"unexpected-grid");
                    }
                    bool verified=cells==0&&units==0&&wrong.State==PhysicalDepotRead.Status.UnknownSite&&wrong.Grid is null&&
                        aliasStatus=="Alias:null"&&(pinned is null||ReferenceEquals(pinned,exact.Grid));
                    if(verified){zeros++;pinned=exact.Grid;}else unexpected++;
                    if(qualified<=4||!verified||w.Tick>=FinalTick)
                        log($"M12_ZERO_LIVE tick={w.Tick} site={Site} def={Definition} playerOwner={site.Owner} active={active} loaded={loaded} strict={exact.State} exactRef={sameRef} pureStorage={data?.IsStorage} producer={data?.IsProducer} farm={data?.Farm is not null} fixtureAlias={fixtureAlias} wrongOwner={wrong.State}:{(wrong.Grid is null?"null":"unexpected-grid")} aliasControl={aliasStatus} physicalCells={cells?.ToString()??"unknown"} physicalUnits={units?.ToString()??"unknown"} verifiedKnownZero={verified}");
                }
                else if(pinned is not null){End("previously-exact-binding-lost");return;}
                else if(w.Tick<=60||w.Tick%300==0||w.Tick>=FinalTick)log($"M12_ZERO_WAIT tick={w.Tick} site={site?.Id??"absent"} def={site?.Record??"unknown"} owner={site?.Owner} player={w.Player.Faction} active={active} loaded={loaded} rawMachine={m is not null} physicalUnits=unknown");
                if(w.Tick>=FinalTick){seal.Verify();End("window-complete-seal-rechecked");}
            }
            catch(Exception e){End("read-only-observer-error-"+e.GetType().Name);}
        }
        void End(string why)
        {
            if(done)return;done=true;
            log($"M12_ZERO_END reason={why} qualified={qualified} exactZeroSamples={zeros} unexpected={unexpected} pass={why=="window-complete-seal-rechecked"&&zeros>=2&&unexpected==0} noHydration=True noGameActions=True noRightsGranted=True");
        }
    }
}
