#if LEB_CITY_FLOW_NATIVE_SAVE_AUDIT
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Meitou.Data.Save;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Saving;
using LivingEconomyBridge.Meitou;

namespace LivingEconomyBridge.ConnectedOrder;

/// Read-only named-copy prequalification. No registration, Save As, native SaveFields.Set,
/// lasting-id allocation, journal enrollment, warm generation or actual economy commit.
internal sealed class CityFlowNativeSave052 : IModSaveData
{
    internal const string Lab=@"D:\Kenshi-LEB-Test", SlotName="Bridge-QA-CityFlowV2";
    internal const string MarketStatsKey="leb-city-flow-v2-epoch", CustodyStatsKey="leb-connected-custody-epoch";
    const string SimulationSha="3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4";
    const int MaxPayload=16*1024*1024, MaxModFile=32*1024*1024, MaxFiles=8192;
    const long MaxTreeBytes=8L*1024*1024*1024;
    internal enum Mode { Cold, ExplicitVirginCandidate }
    internal sealed record Entry(string Mod,string System);
    // Exact externally reviewed permit. No value is taken from the protected market payload
    // to establish authority, including tree seal, lineage, anchor, revision or checkpoint hash.
    internal sealed record Permit(string Slot,string TreeSeal,string QuickSha,Mode Mode,string Lineage,
        ulong Anchor,string AnchorRecord,long CustodyRevision,string CustodyPayloadSha,
        long NativeLogicalSeconds,Entry CustodyEntry,Entry MarketEntry,CityFlowV2.Checkpoint? MarketCheckpoint);
    internal sealed record Result(bool Pass,string Reason,CityFlowV2.Checkpoint? Checkpoint,bool VirginCandidate,bool Writes=false);
    sealed record DiskCut(string Tree,string Quick,string CustodyStamp,string? MarketStamp,byte[]? Payload,long LogicalSeconds);
    internal sealed record TreeFoot(string Seal,string Quick,int Files,long Bytes);
    readonly Permit permit;
    readonly BusinessCustodyEnvelope.Scope custodyScope;
    readonly CityFlowV2.Scope marketScope;
    bool didRead,invalid,finished;
    byte[]? pending;

    internal CityFlowNativeSave052(Permit permit,BusinessCustodyEnvelope.Scope custody,CityFlowV2.Scope market)
    {this.permit=permit;custodyScope=custody with{VerifiedBusinesses=custody.VerifiedBusinesses.ToArray()};marketScope=market with{Towns=market.Towns.ToArray(),Items=market.Items?.ToArray()};}
    static Result Fail(string reason)=>new(false,reason,null,false);
    static string Hash(byte[] bytes)=>Convert.ToHexString(SHA256.HashData(bytes));
    static string HashFile(string path){using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);return Convert.ToHexString(SHA256.HashData(stream));}
    static bool Digest(string? value)=>value is {Length:64}&&value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    static bool Token(string? value)=>value is {Length:>0 and <=128}&&value.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.');
    static bool Plain(string p)=>(File.GetAttributes(p)&FileAttributes.ReparsePoint)==0;
    internal static bool ExactSlot(string path)
    {
        if(!OperatingSystem.IsWindows()||!Path.IsPathFullyQualified(path)||path!=Path.GetFullPath(path)||
            !string.Equals(Path.GetFileName(path),SlotName,StringComparison.Ordinal))return false;
        string? saves=Path.GetDirectoryName(path), profile=Path.GetDirectoryName(saves),run=Path.GetDirectoryName(profile);
        return saves is not null&&profile is not null&&run is not null&&Path.GetFileName(saves)=="save"&&Path.GetFileName(profile)=="profile"&&
            string.Equals(Path.GetDirectoryName(run),Lab,StringComparison.OrdinalIgnoreCase)&&
            Regex.IsMatch(Path.GetFileName(run),@"^CityFlowV2Cold052-Run-[0-9]{8}-[0-9]{9}$",RegexOptions.CultureInvariant);
    }
    static bool ExactQAInvocation(string slot)
    {
        if(Environment.GetEnvironmentVariable("LEB052_CITYFLOW_NATIVE_SAVE")!="READONLY-NAMED-COPY"||
            Environment.GetEnvironmentVariable("MEITOU_DATA_DIR") is not {} p||!Path.IsPathFullyQualified(p)||
            !string.Equals(Path.GetFullPath(p),Path.GetDirectoryName(Path.GetDirectoryName(slot)),StringComparison.OrdinalIgnoreCase))return false;
        var args=Environment.GetCommandLineArgs();int at=Array.IndexOf(args,"--load");
        return args.Count(a=>a=="--load")==1&&at>=0&&at+1<args.Length&&Path.IsPathFullyQualified(args[at+1])&&
            string.Equals(Path.GetFullPath(args[at+1]),slot,StringComparison.OrdinalIgnoreCase)&&
            args.Contains("--no-gpu")&&!args.Contains("--server")&&!args.Contains("--new-game");
    }
    static bool ConfinedPlain(string root,string path)
    {
        if(!Path.IsPathFullyQualified(root)||!Path.IsPathFullyQualified(path)||root!=Path.GetFullPath(root)||path!=Path.GetFullPath(path)||
            !(path==root||path.StartsWith(root+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase)))return false;
        for(string? p=path;p is not null;p=Path.GetDirectoryName(p))
        {if(!Plain(p))return false;if(p==root)return true;if(p.Length<root.Length)return false;}
        return false;
    }
    // Generic detached tree checksum utility. Production entry below is hard-bound to D named
    // slot and verifies every ancestor (including drive and lab), so no arbitrary save traversal.
    internal static TreeFoot? FingerprintScratch(string slot)
    {
        try
        {
            if(!Path.IsPathFullyQualified(slot)||slot!=Path.GetFullPath(slot)||!Directory.Exists(slot))return null;
            for(string? p=slot;p is not null;p=Path.GetDirectoryName(p))if(!Plain(p))return null;
            var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var map=new SortedDictionary<string,string>(StringComparer.Ordinal);
            var pending=new Queue<string>();pending.Enqueue(slot);
            int files=0;long bytes=0;string? quick=null;
            while(pending.TryDequeue(out var directory))
            foreach(var path in Directory.EnumerateFileSystemEntries(directory))
            {
                if(!ConfinedPlain(slot,path)||map.Count>=MaxFiles)return null;
                string name=Path.GetRelativePath(slot,path).Replace('\\','/');
                if(name.Any(char.IsControl)||!names.Add(name)||name.Length>1024)return null;
                if(Directory.Exists(path)){map.Add(name,"D");pending.Enqueue(path);continue;}
                if(!File.Exists(path))return null;
                long length=new FileInfo(path).Length;if(length<0||length>MaxTreeBytes-bytes)return null;
                string hash=HashFile(path);if(new FileInfo(path).Length!=length)return null;
                bytes+=length;files++;map.Add(name,"F|"+length.ToString(CultureInfo.InvariantCulture)+"|"+hash);
                if(name=="quick.save")quick=hash;
            }
            if(quick is null||files<2)return null;
            return new(Hash(Encoding.UTF8.GetBytes(string.Join("\n",map.Select(x=>x.Key+"|"+x.Value)))),quick,files,bytes);
        }
        catch(Exception ex) when(ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {return null;}
    }
    static bool Valid(Permit p,BusinessCustodyEnvelope.Scope custody,CityFlowV2.Scope market)=>
        Digest(p.TreeSeal)&&Digest(p.QuickSha)&&Token(p.Lineage)&&p.Lineage==custody.Lineage&&p.Lineage==market.Lineage&&
        p.Anchor!=0&&p.Anchor==custody.Buyer&&CityFlow.ValidKey(p.AnchorRecord)&&p.CustodyRevision>=0&&Digest(p.CustodyPayloadSha)&&
        p.NativeLogicalSeconds>=0&&p.NativeLogicalSeconds%60==0&&p.NativeLogicalSeconds/3600<=int.MaxValue&&
        Token(p.CustodyEntry.Mod)&&Token(p.CustodyEntry.System)&&Token(p.MarketEntry.Mod)&&Token(p.MarketEntry.System)&&p.CustodyEntry!=p.MarketEntry&&
        (p.Mode==Mode.Cold?p.MarketCheckpoint is {} cp&&cp.Lineage==p.Lineage&&cp.Revision>=0&&cp.Generation>=0&&
            cp.Generation<=cp.Revision&&cp.LogicalSeconds==p.NativeLogicalSeconds&&Digest(cp.PayloadSha256):
            p.Mode==Mode.ExplicitVirginCandidate&&p.MarketCheckpoint is null&&p.CustodyRevision==0);
    // Independent STATS fence. The market payload hash and expected custody journal identity
    // are both stamped. No stamp may be generated from loaded payload alone as authorization.
    internal static string? ExpectedMarketStamp(Permit p)
    {
        if(p.Mode!=Mode.Cold||p.MarketCheckpoint is not {} cp||!Token(p.Lineage)||!Digest(cp.PayloadSha256)||!Digest(p.CustodyPayloadSha))return null;
        return FormattableString.Invariant($"committed|cityflow-v2|{p.Lineage}|{p.Anchor}|{cp.Revision}|{cp.Generation}|{cp.LogicalSeconds}|{cp.PayloadSha256}|{p.CustodyRevision}|{p.CustodyPayloadSha}");
    }
    static byte[]? ReadBounded(Stream input,int limit)
    {
        using var buffer=new MemoryStream();byte[] chunk=new byte[8192];int count;
        while((count=input.Read(chunk))>0){if(buffer.Length+count>limit)return null;buffer.Write(chunk,0,count);}
        return buffer.ToArray();
    }
    // Native 0.52 MTMD container format (ModSaveFile). Native public SaveGame exposes raw
    // bytes, not internal ModSaveFile. Strictly reject duplicate/trailing/unbounded entries
    // which native parser would silently overwrite/ignore.
    static Dictionary<string,byte[]>? ModEntries(byte[] bytes)
    {
        if(bytes.Length is <12 or >MaxModFile)return null;
        try
        {
            using var stream=new MemoryStream(bytes,false);using var read=new BinaryReader(stream,new UTF8Encoding(false,true),true);
            if(read.ReadUInt32()!=0x444D544D||read.ReadInt32()!=1)return null;
            int n=read.ReadInt32();if(n is <1 or >128)return null;
            var map=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            for(int i=0;i<n;i++)
            {
                string key=read.ReadString();int len=read.ReadInt32();
                if(!Token(key)||len is <1 or >MaxPayload||len>stream.Length-stream.Position||
                    !map.TryAdd(key,read.ReadBytes(len)))return null;
            }
            return stream.Position==stream.Length?map:null;
        }
        catch(Exception ex)when(ex is IOException or ArgumentException or FormatException or DecoderFallbackException)
        {return null;}
    }
    static bool EntryOf(SaveGame game,Entry e,out byte[]? bytes)
    {
        bytes=null;if(!game.ModData.TryGetValue(e.Mod,out var raw))return true;
        if(ModEntries(raw) is not {} rows)return false;
        rows.TryGetValue(e.System,out bytes);return true;
    }
    static long? ClockOf(SaveGame game)
    {
        var c=game.Camera;
        if(!c.Record.Ints.ContainsKey("time day")||!c.Record.Ints.ContainsKey("time hour")||!c.Record.Ints.ContainsKey("time minute")||c.Day<0||c.Hour is <0 or >23||c.Minute is <0 or >59)return null;
        long seconds=(long)c.Day*86400+c.Hour*3600+c.Minute*60;
        return seconds/3600<=int.MaxValue?seconds:null;
    }
    static SaveCharacter? AnchorOf(SaveGame game,Permit p)
    {
        if(game.LastingIds is not {Length:>0 and <=MaxPayload} ids||
            SaveLastingIds.Read(ids) is not {} table||!SaveLastingIds.Write(table.Entries,table.Prefix,table.Next).SequenceEqual(ids)||
            table.Entries.Where(x=>x.Id==p.Anchor&&x.Record==p.AnchorRecord).Take(2).ToArray() is not [var native]||
            game.PlayerFaction is not {} player)return null;
        var characters=game.Platoons.SelectMany(x=>x.Characters).Where(x=>x.Handle==native.Hand).Take(2).ToArray();
        return characters is [var actor]&&actor.RecordId==p.AnchorRecord&&actor.OwnerFactionId==player.Id&&actor.Platoon.FactionId==player.Id&&actor.Stats is { } stat&&stat.Type==(int)global::Meitou.Data.Fcs.FcsRecordType.Stats?actor:null;
    }
    static bool Custody(Permit p,BusinessCustodyEnvelope.Scope scope,byte[] bytes,string? stamp)
    {
        if(Hash(bytes)!=p.CustodyPayloadSha||CustodySaveFence.Match(stamp,p.Lineage,p.CustodyRevision,bytes)!=CustodySaveFence.Check.Exact)return false;
        try
        {
            var json=new JsonSerializerOptions{MaxDepth=6,RespectRequiredConstructorParameters=true,UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow};
            var current=JsonSerializer.Deserialize<PreparedCustodyJournal.State>(bytes,json);
            if(current is not {Schema:1}||current.Lineage!=p.Lineage||current.Anchor!=p.Anchor||current.Revision!=p.CustodyRevision||
                !JsonSerializer.SerializeToUtf8Bytes(current,json).SequenceEqual(bytes))return false;
            byte[] data=Convert.FromBase64String(current.Payload);
            return Convert.ToBase64String(data)==current.Payload&&BusinessCustodyEnvelope.Decode(scope,data) is {} revealed&&
                revealed.Lineage==p.Lineage&&revealed.Buyer==p.Anchor&&revealed.Revision==p.CustodyRevision&&
                (p.Mode!=Mode.ExplicitVirginCandidate||revealed.Orders.Length==0);
        }
        catch(Exception ex)when(ex is JsonException or FormatException or ArgumentException or InvalidOperationException)
        {return false;}
    }
    static bool OtherTyped(global::Meitou.Data.Fcs.FcsRecord s,string key)=>s.Ints.ContainsKey(key)||s.Floats.ContainsKey(key)||s.Bools.ContainsKey(key);
    static DiskCut? AuditDecoded(SaveGame game,TreeFoot foot,Permit p,BusinessCustodyEnvelope.Scope custody,CityFlowV2.Scope market)
    {
        if(!Valid(p,custody,market)||foot.Seal!=p.TreeSeal||foot.Quick!=p.QuickSha||ClockOf(game)!=p.NativeLogicalSeconds||
            AnchorOf(game,p) is not {} actor||actor.Stats is not {} stats||
            !EntryOf(game,p.CustodyEntry,out var custodyBytes)||custodyBytes is null||
            OtherTyped(stats,CustodyStatsKey)||OtherTyped(stats,MarketStatsKey)||!stats.Strings.TryGetValue(CustodyStatsKey,out var nativeCustody)||!Custody(p,custody,custodyBytes,nativeCustody)||
            !EntryOf(game,p.MarketEntry,out var payload))return null;
        stats.Strings.TryGetValue(MarketStatsKey,out var nativeMarket);
        if(p.Mode==Mode.ExplicitVirginCandidate)
        {
            // Missing existing data is not authorization. Exact external explicit virgin permit,
            // empty custody revision zero, and actual absence on both native sides only.
            if(payload is not null||nativeMarket is not null||stats.Ints.ContainsKey(MarketStatsKey)||
                stats.Floats.ContainsKey(MarketStatsKey)||stats.Bools.ContainsKey(MarketStatsKey))return null;
        }
        else
        {
            if(payload is null||nativeMarket!=ExpectedMarketStamp(p)||p.MarketCheckpoint is not {} expected)return null;
            var book=new CityFlowV2(market);
            if(!book.Restore(new MemoryStream(payload,false),expected,new(0,p.NativeLogicalSeconds)))return null;
        }
        return new(foot.Seal,foot.Quick,nativeCustody,nativeMarket,payload,p.NativeLogicalSeconds);
    }
    // Detached native SDK scratch saves may exercise the same typed checker; this method
    // cannot bind a live world or create an enrollment, and does not touch any files.
    internal static Result InspectDecoded(SaveGame game,TreeFoot foot,Permit p,BusinessCustodyEnvelope.Scope custody,CityFlowV2.Scope market)
        =>AuditDecoded(game,foot,p,custody,market) is {} ?new(true,"disk-prequalification-only",p.MarketCheckpoint,p.Mode==Mode.ExplicitVirginCandidate):Fail("disk-scope-anchor-custody-checkpoint-refused");

    public void Read(Stream input)
    {
        if(didRead||finished){invalid=true;pending=null;return;}
        didRead=true;
        try{pending=ReadBounded(input,MaxPayload);if(pending is not {Length:>0})invalid=true;}
        catch(Exception ex)when(ex is IOException or ArgumentException or InvalidOperationException){invalid=true;pending=null;}
    }
    bool ReadMatches(DiskCut disk)=>!invalid&&(permit.Mode==Mode.ExplicitVirginCandidate?!didRead&&pending is null:
        didRead&&pending is not null&&disk.Payload is not null&&pending.AsSpan().SequenceEqual(disk.Payload));
    // Detached SDK test seam: disk and callback consistency only, NOT live binding.
    internal Result InspectDecodedReadOnly(SaveGame game,TreeFoot foot)
        =>AuditDecoded(game,foot,permit,custodyScope,marketScope) is {} disk&&ReadMatches(disk)
            ?new(true,"disk-and-callback-prequalification-only",permit.MarketCheckpoint,permit.Mode==Mode.ExplicitVirginCandidate):Fail("disk-or-callback-refused");

    // Read-only QA adapter intentionally never serializes or replaces the actual sidecar.
    // Native ModHost catches a failed write and preserves old bytes; caller must never mount this
    // observer for a saving run. A future writer must have prospective serial STATS+payload hold.
    public void Write(Stream to)=>throw new InvalidOperationException("CityFlow native save witness is read-only.");

    internal Result BindCold(World world,FencedBusinessTransactions custody)
    {
        if(finished)return Fail("single-use-cold-bind");
        finished=true;
        try
        {
            if(invalid||!Valid(permit,custodyScope,marketScope)||!ExactSlot(permit.Slot)||!ExactQAInvocation(permit.Slot)||
                !string.Equals(world.Start.SaveFolder,permit.Slot,StringComparison.OrdinalIgnoreCase)||
                world.Settings.Server is not null||world.PerPlayerVendorCats||world.Players.Seats.Count!=1||
                world.Players.Seats[0].Held is not null||world.Characters.Phase!=TablePhase.SlowWorld||
                HashFile(typeof(World).Assembly.Location)!=SimulationSha||
                FingerprintScratch(permit.Slot) is not {} foot||foot.Seal!=permit.TreeSeal||foot.Quick!=permit.QuickSha)
                return Fail("exact-named-qa-native-scope-or-tree-refused");
            var game=SaveGame.Load(permit.Slot);
            if(AuditDecoded(game,foot,permit,custodyScope,marketScope) is not {} disk||
                FingerprintScratch(permit.Slot)!=foot)return Fail("native-disk-or-tree-changed");
            var actor=world.LastingIds.Find(new(permit.Anchor));double logical=world.GameHours*3600.0;
            if(actor.IsNone||!world.Characters.TryResolveNext(actor,out var i)||!world.Characters.IsAlive(actor)||
                world.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false,HasStatsObject:true}} exact||
                exact.LastingId.Value!=permit.Anchor||exact.RecordId!=permit.AnchorRecord||exact.Faction!=world.Player.Faction||
                !double.IsFinite(logical)||logical<0||logical>=long.MaxValue||(long)Math.Floor(logical)!=disk.LogicalSeconds||
                world.SaveFields.String(actor,CharacterSaveRecord.Stats,CustodyStatsKey)!=disk.CustodyStamp||
                world.SaveFields.String(actor,CharacterSaveRecord.Stats,MarketStatsKey)!=disk.MarketStamp||
                custody.ReadBound(world) is not {} journal||journal.Lineage!=permit.Lineage||journal.Buyer!=permit.Anchor||
                journal.Revision!=permit.CustodyRevision)
                return Fail("native-live-anchor-clock-journal-mismatch");
            using(var cached=new MemoryStream()){custody.Write(cached);if(Hash(cached.ToArray())!=permit.CustodyPayloadSha)return Fail("native-live-custody-payload-mismatch");}
            if(permit.Mode==Mode.ExplicitVirginCandidate)
                return ReadMatches(disk)&&journal.Orders.Length==0
                    ?new(true,"explicit-virgin-prequalification-only-no-enrollment",null,true):Fail("unexpected-market-read");
            if(!ReadMatches(disk)||pending is null)
                return Fail("native-IModSaveData-read-missing-or-different");
            var restored=new CityFlowV2(marketScope);
            return restored.Restore(new MemoryStream(pending,false),permit.MarketCheckpoint!.Value,new(world.Tick,disk.LogicalSeconds))
                ?new(true,"exact-cold-native-read-prequalification-only",permit.MarketCheckpoint,false):Fail("native-market-payload-refused");
        }
        catch(Exception ex)when(ex is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or JsonException or NullReferenceException or OverflowException)
        {return Fail("native-read-refused:"+ex.GetType().Name);}
    }
}
#endif
