using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Meitou.Modding;
using Meitou.Simulation;
using Meitou.Simulation.Saving;

namespace LivingEconomyBridge.ConnectedOrder;

/// Opt-in verifier of a previously committed custody journal. Does not
/// register a save writer or expose a path to enrollment or native mutation.
internal static class CustodyPreflight
{
    internal const string ConfigName="connected-order-custody-preflight.json";
    const string Key="leb-connected-custody-epoch";
    const string ProductStem="bridge-connected-order-036.dat";
    static readonly JsonSerializerOptions Strict=new(){MaxDepth=8,RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    sealed record Config(int Schema,string SaveFolder,string Lineage,ulong Buyer,string SidecarStem,string Section,
        BusinessCustodyEnvelope.Binding[] Businesses);

    static bool Identifier(string? s)=>s is {Length:>0 and <=96}&&s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_');
    static bool Unique(JsonElement e)=>e.ValueKind switch {
        JsonValueKind.Object=>e.EnumerateObject().GroupBy(x=>x.Name,StringComparer.Ordinal).All(g=>g.Count()==1&&Unique(g.First().Value)),
        JsonValueKind.Array=>e.EnumerateArray().All(Unique), _=>true
    };
    static byte[] Bounded(string path,int limit)
    {
        using var input=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(input.Length<1||input.Length>limit)throw new InvalidDataException("file length");
        byte[] result=new byte[(int)input.Length];input.ReadExactly(result);
        if(input.ReadByte()!=-1)throw new InvalidDataException("file length drift");
        return result;
    }
    static bool PlainPath(string path)
    {
        for(string? p=path;p is not null;p=Path.GetDirectoryName(p))
            if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)return false;
        return true;
    }
    internal static void Register(ModContext context,string path)
    {
        try {
            using var doc=JsonDocument.Parse(Bounded(path,8192),new JsonDocumentOptions{MaxDepth=8});
            if(!Unique(doc.RootElement))throw new InvalidDataException("duplicate config properties");
            var cfg=doc.RootElement.Deserialize<Config>(Strict);
            if(cfg is not {Schema:1,Buyer:>0,Businesses.Length:>=1 and <=16}||
                RetailScope.Normalize(cfg.SaveFolder) is not {} save||
                !Identifier(cfg.SidecarStem)||!Identifier(cfg.Section)||!Identifier(cfg.Lineage)||
                cfg.Businesses.Any(b=>b is null)||
                cfg.Businesses.Select(b=>b.Counter).Distinct(StringComparer.Ordinal).Count()!=cfg.Businesses.Length||
                cfg.Businesses.Select(b=>b.Depot).Distinct(StringComparer.Ordinal).Count()!=cfg.Businesses.Length||
                cfg.Businesses.Select(b=>b.Seller).Distinct().Count()!=cfg.Businesses.Length||
                cfg.Businesses.Select(b=>b.Business).Distinct(StringComparer.Ordinal).Count()!=cfg.Businesses.Length||
                cfg.Businesses.Select(b=>b.Counter).Intersect(cfg.Businesses.Select(b=>b.Depot),StringComparer.Ordinal).Any())
                throw new InvalidDataException("scope");
            var scope=new BusinessCustodyEnvelope.Scope(cfg.Lineage,cfg.Buyer,cfg.Businesses);
            if(BusinessCustodyEnvelope.Encode(scope,new(1,cfg.Lineage,cfg.Buyer,0,[])) is null)
                throw new InvalidDataException("business binding");
            context.AddSystem("connected-custody-preflight",_=>new Probe(save,cfg,scope,context.Log),SystemAnchor.End);
        } catch(Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException or InvalidOperationException) {
            context.LogError("CONNECTED_CUSTODY_PREFLIGHT closed config="+e.GetType().Name);
        }
    }

    internal static byte[]? Section(byte[] data,string section)=>MtmdInventory.Section(data,section);

    // Reuses the exact actively opted-in preflight world/anchor. Restrict the
    // extra census to disposable QA slots; never touch an unrelated user save.
    static bool IsQaSlot(string save)
    {
        var folder=Directory.GetParent(save);
        var profile=folder?.Parent;
        var run=profile?.Parent;
        return folder?.Name=="save"&&profile?.Name=="profile"&&
            run?.Name.StartsWith("tz06-m01-",StringComparison.Ordinal)==true&&
            run.Parent?.Name=="Kenshi-Dot-QA-Market036-1219";
    }
    static void InspectProduct(string save,Action<string> log)
    {
        if(!IsQaSlot(save))return;
        string status;
        try{
            if(!PlainPath(save)){log("CONNECTED_CUSTODY_PRODUCT status=inaccessible-blocked observational=True");return;}
            var qaRoot=Directory.GetParent(save)?.Parent?.Parent?.Parent;
            if(qaRoot is null)return;
            var marker=Path.Combine(qaRoot.FullName,".bridge-market-qa");
            if(!File.Exists(marker)||!PlainPath(marker)||
               Encoding.ASCII.GetString(Bounded(marker,64)).Trim()!="BRIDGE-MARKET-QA/1")return;
            string folder=Path.Combine(save,"meitou-mods");
            if(!PlainPath(folder)){log("CONNECTED_CUSTODY_PRODUCT status=inaccessible-blocked observational=True");return;}
            string path=Path.Combine(folder,ProductStem);
            var attrs=File.GetAttributes(path);
            if((attrs&FileAttributes.Directory)!=0||!PlainPath(path))
                status="inaccessible-blocked";
            else status=MtmdInventory.ProductStatus(Bounded(path,MtmdInventory.ContainerLimit));
        }catch(FileNotFoundException){status="absent-unproven";}
        catch(DirectoryNotFoundException){status="absent-unproven";}
        catch(InvalidDataException){status="invalid-blocked";}
        catch(Exception e)when(e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {status="inaccessible-blocked";}
        log($"CONNECTED_CUSTODY_PRODUCT status={status} observational=True");
    }
    sealed class Probe(string save,Config cfg,BusinessCustodyEnvelope.Scope scope,Action<string> log):ITickSystem
    {
        bool done;
        public void SlowWorld(World world)
        {
            if(done)return;
            if(world.Settings.Server is not null||world.Players.Seats.Count!=1||world.PerPlayerVendorCats||
               !string.Equals(save,RetailScope.Normalize(world.Start.SaveFolder),OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal)){
                done=true;log("CONNECTED_CUSTODY_PREFLIGHT closed exact-world-scope");return;
            }
            var actor=world.LastingIds.Find(new(cfg.Buyer));
            if(actor.IsNone||!world.Characters.TryResolveNext(actor,out var i)||!world.Characters.IsAlive(actor)||
              world.Characters.Cold(i) is not {IsPlayer:true,Medical:{Dead:false,HasStatsObject:true}} exact||
              exact.LastingId.Value!=cfg.Buyer){
                if(world.Tick>=6000){done=true;log("CONNECTED_CUSTODY_PREFLIGHT closed exact-anchor-unavailable");}
                return;
            }
            done=true;
            InspectProduct(save,log);
            try {
                string path=Path.Combine(save,"meitou-mods",cfg.SidecarStem+".dat");
                if(!File.Exists(path)||!PlainPath(path)||Section(Bounded(path,MtmdInventory.ContainerLimit),cfg.Section) is not {} payload){
                   log("CONNECTED_CUSTODY_PREFLIGHT closed journal-unavailable");return;
                }
                using var doc=JsonDocument.Parse(payload,new JsonDocumentOptions{MaxDepth=6});
                if(!Unique(doc.RootElement))throw new InvalidDataException("duplicate journal property");
                var state=doc.RootElement.Deserialize<PreparedCustodyJournal.State>(Strict);
                if(state is not {Schema:1,Revision:>=0,Payload.Length:>0 and <=96000}||state.Lineage!=cfg.Lineage||state.Anchor!=cfg.Buyer)
                    throw new InvalidDataException("journal scope");
                var body=Convert.FromBase64String(state.Payload);
                if(Convert.ToBase64String(body)!=state.Payload||BusinessCustodyEnvelope.Decode(scope,body) is not {} snapshot||
                  snapshot.Revision!=state.Revision)throw new InvalidDataException("journal content");
                string? native=world.SaveFields.String(actor,CharacterSaveRecord.Stats,Key);
                if(CustodySaveFence.Match(native,cfg.Lineage,state.Revision,payload)!=CustodySaveFence.Check.Exact){
                   log("CONNECTED_CUSTODY_PREFLIGHT closed native-fence-mismatch");return;
                }
                log($"CONNECTED_CUSTODY_PREFLIGHT verified revision={state.Revision} orders={snapshot.Orders.Length} readOnly=True");
            } catch(Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException or InvalidOperationException or FormatException) {
                log("CONNECTED_CUSTODY_PREFLIGHT closed "+e.GetType().Name);
            }
        }
    }
}
