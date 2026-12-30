#if LEB_CITY_FLOW_V2
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace LivingEconomyBridge.Meitou;

// Separate, unmounted supplement. Trusted caller must bind actual native save lineage and
// checkpoint, not derive identity from file path, clock, town or actor. No stable lineage
// discovery is provided by this pure serialization contract.
internal sealed class CityFlowV2
{
    internal sealed record Scope(string Lineage,string V1Signature,int Retention,int Pressure,int MaxChange,
        string[] Towns,string[]? Items=null,int ReceiptLimit=4096);
    internal readonly record struct Clock(long NativeTick,long LogicalSeconds)
    {
        internal long Hour=>LogicalSeconds/3600;
        internal bool Valid=>NativeTick>=0&&LogicalSeconds>=0&&Hour<=int.MaxValue;
    }
    // Supplied by trusted native save binding; exact revision + sequence prevents older valid
    // payload restored against a newer externally attested checkpoint. A payload cannot self-certify.
    internal readonly record struct Checkpoint(string Lineage,long Revision,long Generation,long LogicalSeconds,string PayloadSha256="");
    internal enum Kind { NativeConsumed=1, LebPaidDelivery=2 }
    internal enum Decision { Applied, AlreadyCountedNativeDelivered, Refused, ReplayOrConflict }
    internal sealed record Delivery(string Lineage,Guid Order,string ReceiptId,long Revision,Clock At,
        string Town,string Item,int Units,long Cats);
    internal sealed record Row(string Town,string Item,long Hour,int Units);
    sealed record Entry(string Key,Kind Kind,long Generation,long NativeTick,long LogicalSeconds,
        string Town,string Item,int Units,long Cats,int Buyer,int Seller,string Actor,string Grid,
        string Variant,Guid Order,long JournalRevision);
    sealed record State(long Revision,long Generation,Clock Last,long BaselineHour,Row[] Baseline,Entry[] Entries,Row[] Aggregate);
    const int MaxReceipts=4096,MaxPayload=16*1024*1024;
    readonly object gate=new();
    readonly Scope scope;
    readonly HashSet<string> towns;
    readonly HashSet<string>? items;
    readonly string signature;
    State? state;
    bool warm,taking,blocked;
    object? generationAuthority;
    long firstLiveTick;

    internal CityFlowV2(Scope config)
    {
        if(!Key(config.Lineage)||!Key(config.V1Signature)||config.Retention is <1 or >168||
            config.ReceiptLimit is <1 or >MaxReceipts||config.Pressure is <1 or >10000||config.MaxChange is <1 or >40||config.Towns.Length is <1 or >128||
            !config.Towns.All(Key)||config.Towns.Distinct(StringComparer.Ordinal).Count()!=config.Towns.Length||
            (config.Items is {} it&&(it.Length is <1 or >512||!it.All(Key)||it.Distinct(StringComparer.Ordinal).Count()!=it.Length)))
            throw new ArgumentException("Invalid exact scope.");
        scope=config with{Towns=config.Towns.Order(StringComparer.Ordinal).ToArray(),Items=config.Items?.Order(StringComparer.Ordinal).ToArray()};
        towns=new(scope.Towns,StringComparer.Ordinal);items=scope.Items is {} allowed?new(allowed,StringComparer.Ordinal):null;
        signature=Hash(JsonSerializer.Serialize(scope));
    }
    static bool Key(string value)=>CityFlow.ValidKey(value);
    static string Hash(string text)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    static bool Digest(string s)=>s.Length==64&&s.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    bool Allowed(string town,string item)=>towns.Contains(town)&&Key(item)&&(items is null||items.Contains(item));
    static string LebKey(string lineage,Guid id)=>Hash(JsonSerializer.Serialize(new{kind="LEB-physical-delivery-v1",lineage,id}));
    string NativeKey(long generation,long tick,int buyer)=>Hash(JsonSerializer.Serialize(new{kind="native-consumed-warm-v2",scope.Lineage,generation,tick,buyer}));
    bool Fresh(long now,long then)=>then>=0&&then<=now&&now-then<scope.Retention;
    static Row[] Ordered(IEnumerable<Row> rows)=>rows.OrderBy(r=>r.Town,StringComparer.Ordinal).ThenBy(r=>r.Item,StringComparer.Ordinal).ThenBy(r=>r.Hour).ToArray();
    static Entry[] Ordered(IEnumerable<Entry> entries)=>entries.OrderBy(e=>e.Key,StringComparer.Ordinal).ToArray();
    bool ValidRows(Row[] rows,long hour,bool activeOnly)
    {
        return rows.Length<=CityFlow.MaxRows&&rows.SequenceEqual(Ordered(rows))&&
            rows.Select(r=>(r.Town,r.Item,r.Hour)).Distinct().Count()==rows.Length&&
            rows.All(r=>Allowed(r.Town,r.Item)&&r.Hour>=0&&r.Hour<=hour&&(!activeOnly||Fresh(hour,r.Hour))&&
                r.Units!=0&&r.Units is >=-CityFlow.MaxPerBucket and <=CityFlow.MaxPerBucket);
    }
    // Retained native sale and ordinary window trades remain existing v1 paths. This optional
    // book does not count them again. A future mutually exclusive unified price hook is separate.
    internal bool InitializeEmpty(Clock exact,Checkpoint verified)
    {
        lock(gate)
        {
            if(blocked||taking||state is not null||!exact.Valid||verified!=new Checkpoint(scope.Lineage,0,0,exact.LogicalSeconds))return false;
            var next=new State(0,0,exact,exact.Hour,[],[],[]);if(Encode(next) is null)return false;state=next;return true;
        }
    }
    internal bool MigrateV1(Stream old,Clock exact,Checkpoint verified)
    {
        lock(gate)
        {
            if(blocked||taking||state is not null||!exact.Valid||verified!=new Checkpoint(scope.Lineage,0,0,exact.LogicalSeconds))return false;
            blocked=true;
            var v1=new CityFlow(scope.Retention,scope.Pressure,scope.MaxChange);
            v1.Deserialize(old,scope.V1Signature,towns);
            var baseline=Ordered(v1.Rows().Select(r=>new Row(r.Town,r.Item,r.Hour,r.Units)));
            if(v1.Disabled||!ValidRows(baseline,exact.Hour,false))return false;
            baseline=baseline.Where(r=>Fresh(exact.Hour,r.Hour)).ToArray();
            var next=new State(0,0,exact,exact.Hour,baseline,[],baseline.ToArray());if(Encode(next) is null)return false;state=next;blocked=false;return true;
        }
    }
    // Native startup/load generation is a fence, NOT a durable native sale identifier.
    // The verified world authority object must be new per actual native load, never retained across it.
    internal bool StartLive(object verifiedWorldAuthority,Clock boot,Checkpoint verified)
    {
        lock(gate)
        {
            if(blocked||taking||warm||state is not {} s||verifiedWorldAuthority is null||!boot.Valid||
                verified!=CheckpointOf(s)||boot.LogicalSeconds!=s.Last.LogicalSeconds||
                s.Revision==long.MaxValue||s.Generation==long.MaxValue||boot.NativeTick==long.MaxValue)return false;
            var next=s with{Revision=s.Revision+1,Generation=s.Generation+1,Last=boot};if(Encode(next) is null)return false;
            generationAuthority=verifiedWorldAuthority;firstLiveTick=boot.NativeTick+1;warm=true;
            state=next;return true;
        }
    }
    Checkpoint CheckpointOf(State s,byte[]? payload=null)=>new(scope.Lineage,s.Revision,s.Generation,s.Last.LogicalSeconds,
        Convert.ToHexString(SHA256.HashData(payload??Encode(s)??throw new InvalidOperationException("Unsealable state."))));
    internal Checkpoint? SavedCheckpoint {get{lock(gate)return state is {} s?CheckpointOf(s):null;}}
    bool Live(State s,object authority,Clock now)=>!blocked&&!taking&&warm&&ReferenceEquals(generationAuthority,authority)&&now.Valid&&
        now.NativeTick>=firstLiveTick&&now.NativeTick>=s.Last.NativeTick&&now.LogicalSeconds>=s.Last.LogicalSeconds&&(now.NativeTick!=s.Last.NativeTick||now.LogicalSeconds==s.Last.LogicalSeconds)&&s.Revision<long.MaxValue;
    bool ValidEntry(Entry e,long generation,long logical)
    {
        if(!Digest(e.Key)||e.Generation<=0||e.Generation>generation||e.NativeTick<0||e.LogicalSeconds<0||
            e.LogicalSeconds>logical||!Allowed(e.Town,e.Item)||e.Units is <=0 or >CityFlow.MaxPerBucket||e.Cats<=0)return false;
        return e.Kind switch
        {
            Kind.NativeConsumed=>e.Units==1&&e.Buyer>=0&&e.Seller>=0&&e.Buyer!=e.Seller&&Key(e.Actor)&&Key(e.Grid)&&Digest(e.Variant)&&
                e.Order==Guid.Empty&&e.JournalRevision==0&&e.Key==NativeKey(e.Generation,e.NativeTick,e.Buyer),
            Kind.LebPaidDelivery=>e.Buyer==-1&&e.Seller==-1&&e.Actor==""&&e.Grid==""&&e.Variant==""&&
                e.Order!=Guid.Empty&&e.JournalRevision>0&&e.Key==LebKey(scope.Lineage,e.Order),
            _=>false
        };
    }
    Row[]? Rebuild(Row[] baseline,Entry[] entries,long hour)
    {
        var dict=new Dictionary<(string Town,string Item,long Hour),long>();
        void Add(string t,string i,long h,int n)
        {if(Fresh(hour,h)){var k=(t,i,h);dict.TryGetValue(k,out var v);dict[k]=v+n;}}
        foreach(var b in baseline)Add(b.Town,b.Item,b.Hour,b.Units);
        foreach(var e in entries)Add(e.Town,e.Item,e.LogicalSeconds/3600,e.Units);
        if(dict.Values.Any(n=>n< -CityFlow.MaxPerBucket||n>CityFlow.MaxPerBucket)||dict.Count(x=>x.Value!=0)>CityFlow.MaxRows)return null;
        return Ordered(dict.Where(x=>x.Value!=0).Select(x=>new Row(x.Key.Town,x.Key.Item,x.Key.Hour,(int)x.Value)));
    }
    bool DistinctNativePurses(Entry[] entries)
    {
        var used=new HashSet<(long Gen,long Tick,int Purse)>();
        return entries.Where(e=>e.Kind==Kind.NativeConsumed).All(e=>
            used.Add((e.Generation,e.NativeTick,e.Buyer))&&used.Add((e.Generation,e.NativeTick,e.Seller)));
    }
    static bool Chronological(Entry[] entries)
    {
        Entry? prior=null;
        foreach(var e in entries.OrderBy(x=>x.Generation).ThenBy(x=>x.NativeTick).ThenBy(x=>x.LogicalSeconds))
        {
            if(prior is {} p&&(e.LogicalSeconds<p.LogicalSeconds||(p.Generation==e.Generation&&p.NativeTick==e.NativeTick&&p.LogicalSeconds!=e.LogicalSeconds)))return false;
            prior=e;
        }
        return true;
    }
    Decision Apply(State s,Entry e,Clock now,Func<bool>? take)
    {
        if(!ValidEntry(e,s.Generation,now.LogicalSeconds))return Decision.Refused;
        if(s.Entries.Any(x=>x.Key==e.Key))return Decision.ReplayOrConflict;
        if(s.Entries.Length>=scope.ReceiptLimit)return Decision.Refused;
        var entries=Ordered(s.Entries.Append(e));
        if(!DistinctNativePurses(entries))return Decision.ReplayOrConflict;
        if(Rebuild(s.Baseline,entries,now.Hour) is not {} aggregate)return Decision.Refused;
        var next=s with{Revision=s.Revision+1,Last=now,Entries=entries,Aggregate=aggregate};
        if(Encode(next) is null)return Decision.Refused;
        // The authorized one-use receipt must be taken only after all persistence and arithmetic
        // preconditions pass, before swapping a single in-memory state. Caller must be non-reentrant.
        if(take is not null)
        {
            bool authorized;
            taking=true;
            try{authorized=take();}
            catch{authorized=false;}
            finally{taking=false;}
            if(!authorized||!ReferenceEquals(s,state))return Decision.Refused;
        }
        state=next;return Decision.Applied;
    }
    // Native receipt must originate from the trusted adjacent native audit at exactly this live tick.
    // The caller must not reconstitute a receipt from an archive or a cold save; DTO is not authority.
    internal Decision Native(object authority,Clock now,NativePaidFlowAudit052.Receipt receipt,NativePaidFlowAudit052 issuer)
    {
        lock(gate)
        {
            if(state is not {} s||!Live(s,authority,now)||receipt.Tick!=now.NativeTick||receipt.Hour!=now.Hour||
                !Allowed(receipt.Town,receipt.Item)||receipt.Units!=1||receipt.Cats<=0||receipt.Actor==global::Meitou.Simulation.CharacterId.None)return Decision.Refused;
            if(receipt.Intake==NativePaidFlowAudit052.Route.AlreadyCountedNativeDelivered)return Decision.AlreadyCountedNativeDelivered;
            if(receipt.Intake!=NativePaidFlowAudit052.Route.EligibleConsumedOnly)return Decision.Refused;
            var e=new Entry(NativeKey(s.Generation,now.NativeTick,receipt.Buyer),Kind.NativeConsumed,s.Generation,now.NativeTick,
                now.LogicalSeconds,receipt.Town,receipt.Item,1,receipt.Cats,receipt.Buyer,receipt.Seller,receipt.Actor.ToString(),
                receipt.Grid,receipt.Variant,Guid.Empty,0);
            return Apply(s,e,now,()=>issuer.Take(receipt,now.NativeTick,authority));
        }
    }
    // Future trusted caller must implement take via exact NativeEconomySettlementReceipt052.
    // TakeForIndependentEconomy(ticket) in the issuing world/tick; not a boolean from UI/JSON.
    // The durable key is independently validated and never includes transient tick/generation.
    internal Decision Leb(object authority,Clock now,Delivery receipt,Func<bool> take)
    {
        lock(gate)
        {
            if(state is not {} s||!Live(s,authority,now)||receipt.At!=now||receipt.Lineage!=scope.Lineage||
                receipt.Order==Guid.Empty||receipt.ReceiptId!=LebKey(scope.Lineage,receipt.Order)||take is null)return Decision.Refused;
            var e=new Entry(receipt.ReceiptId,Kind.LebPaidDelivery,s.Generation,now.NativeTick,now.LogicalSeconds,
                receipt.Town,receipt.Item,receipt.Units,receipt.Cats,-1,-1,"","","",receipt.Order,receipt.Revision);
            return Apply(s,e,now,take);
        }
    }
    internal bool Advance(object authority,Clock now)
    {
        lock(gate)
        {
            if(state is not {} s||!Live(s,authority,now)||Rebuild(s.Baseline,s.Entries,now.Hour) is not {} rows)return false;
            var next=s with{Revision=s.Revision+1,Last=now,Aggregate=rows};if(Encode(next) is null)return false;state=next;return true;
        }
    }
    internal int ReceiptCount{get{lock(gate)return state?.Entries.Length??0;}}
    internal decimal Factor(string town,string item,long hour)
    {
        lock(gate)
        {
            if(state is not {} s||hour<s.Last.Hour||hour>int.MaxValue||!Allowed(town,item))return 1m;
            long weighted=s.Aggregate.Where(r=>r.Town==town&&r.Item==item&&Fresh(hour,r.Hour))
                .Sum(r=>(long)r.Units*(scope.Retention-(hour-r.Hour)));
            return 1m+Math.Clamp((decimal)weighted/(scope.Retention*(decimal)scope.Pressure),-1m,1m)*scope.MaxChange/100m;
        }
    }
    // Bounded canonical JSON payload inside a version+signature+checksum envelope. Checksum detects
    // corruption, not authenticity. Native save checkpoint binding supplies lineage/revision authority.
    sealed record Envelope(int Version,string Signature,State State);
    byte[]? Encode(State s)
    {
        byte[] body=JsonSerializer.SerializeToUtf8Bytes(new Envelope(2,signature,s));
        if(body.Length>MaxPayload-32)return null;
        return SHA256.HashData(body).Concat(body).ToArray();
    }
    internal sealed record SavedEnvelope(Checkpoint Checkpoint,byte[] Payload);
    internal SavedEnvelope? Seal(){lock(gate)return !blocked&&!taking&&state is {} s&&Encode(s) is {} payload?new(CheckpointOf(s,payload),payload):null;}
    internal byte[]? Serialize()=>Seal()?.Payload;
    internal bool Restore(Stream stream,Checkpoint verified,Clock current)
    {
        lock(gate)
        {
            if(blocked||taking||state is not null||warm)return false;
            blocked=true;
            if(!current.Valid)return false;
            try
            {
                using var buffer=new MemoryStream();byte[] chunk=new byte[8192];int count;
                while((count=stream.Read(chunk))>0){if(buffer.Length+count>MaxPayload)return false;buffer.Write(chunk,0,count);}
                var bytes=buffer.ToArray();if(bytes.Length<=32||!SHA256.HashData(bytes.AsSpan(32)).SequenceEqual(bytes.Take(32)))return false;
                var body=bytes.AsSpan(32);
                var envelope=JsonSerializer.Deserialize<Envelope>(body,new JsonSerializerOptions{UnmappedMemberHandling=System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow});
                if(envelope is not {Version:2,State:{} s}||envelope.Signature!=signature||
                    !JsonSerializer.SerializeToUtf8Bytes(envelope).AsSpan().SequenceEqual(body)||
                    verified!=CheckpointOf(s,bytes)||s.Revision<0||s.Generation<0||s.Generation>s.Revision||
                    !s.Last.Valid||s.Last.LogicalSeconds!=current.LogicalSeconds||s.BaselineHour<0||s.BaselineHour>s.Last.Hour||
                    s.Entries.Length>scope.ReceiptLimit||s.Entries.Length>s.Revision-s.Generation||
                    !ValidRows(s.Baseline,s.BaselineHour,true)||!ValidRows(s.Aggregate,s.Last.Hour,true)||
                    !s.Entries.SequenceEqual(Ordered(s.Entries))||s.Entries.Select(e=>e.Key).Distinct().Count()!=s.Entries.Length||
                    s.Entries.Any(e=>!ValidEntry(e,s.Generation,s.Last.LogicalSeconds)||e.LogicalSeconds/3600<s.BaselineHour||
                        (e.Generation==s.Generation&&e.NativeTick>s.Last.NativeTick))||!DistinctNativePurses(s.Entries)||!Chronological(s.Entries)||
                    Rebuild(s.Baseline,s.Entries,s.Last.Hour) is not {} rebuilt||!rebuilt.SequenceEqual(s.Aggregate))return false;
                state=s;blocked=false;return true;
            }
            catch(Exception ex) when(ex is IOException or ArgumentException or JsonException or InvalidOperationException or NullReferenceException or OverflowException)
            {return false;}
        }
    }
}
#endif
