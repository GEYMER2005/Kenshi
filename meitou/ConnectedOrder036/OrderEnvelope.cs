using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LivingEconomyBridge.ConnectedOrder;

/// Structural persistence compatibility for an order boundary. Successful decode is not an
/// entitlement or a custody witness. Consumers must reconcile against the live game.
internal static class OrderEnvelope
{
    internal const int Version=1, Limit=16384;
    internal enum Phase { Reserved, Keeper, Porter, AwaitingWitness, Paid, Returned, Diverted, Lost }
    internal sealed record Lot(string Tag,string Record,string Variant,int Units);
    internal sealed record Receipt(Guid Id,long Paid,long Tick);
    internal sealed record Snapshot(int Schema,Guid Order,string WorldLineage,long Revision,long Tick,Phase State,
        string Source,string Seller,string Buyer,string Holder,int DeferredUnits,long AgreedCats,
        string NativePriceRevision,Lot[] Lots,Receipt? Settlement);
    static readonly JsonSerializerOptions Options=new(){MaxDepth=10,RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow};
    static bool Key(string? s)=>s is {Length:>0 and <=512}&&s==s.Trim()&&!s.Any(char.IsControl);
    static bool Validate(Snapshot x)
    {
        if(x.Schema!=Version||x.Order==Guid.Empty||x.Revision<0||x.Tick<0||!Enum.IsDefined(x.State)||
           !Key(x.WorldLineage)||!Key(x.Source)||!Key(x.Seller)||!Key(x.Buyer)||!Key(x.Holder)||
           string.Equals(x.Buyer,x.Seller,StringComparison.Ordinal)||!Key(x.NativePriceRevision)||
           x.DeferredUnits is <=0 or >1000000||x.AgreedCats<0||x.Lots is not {Length:>0 and <=128})return false;
        int n=0;var tags=new HashSet<string>(StringComparer.Ordinal);
        foreach(var lot in x.Lots)
        {
            if(lot is null||!Key(lot.Tag)||!Key(lot.Record)||!Key(lot.Variant)||!tags.Add(lot.Tag)||
               lot.Units<=0||lot.Units>x.DeferredUnits-n)return false;
            n+=lot.Units;
        }
        if(n!=x.DeferredUnits)return false;
        if(x.State==Phase.Paid)return x.Settlement is {Paid:>=0,Tick:>=0} r&&r.Id!=Guid.Empty&&r.Tick<=x.Tick&&r.Paid==x.AgreedCats;
        return x.Settlement is null;
    }
    static bool NoDuplicates(JsonElement node)
    {
        if(node.ValueKind==JsonValueKind.Object)
        {
            var keys=new HashSet<string>(StringComparer.Ordinal);
            return node.EnumerateObject().All(p=>keys.Add(p.Name)&&NoDuplicates(p.Value));
        }
        return node.ValueKind!=JsonValueKind.Array||node.EnumerateArray().All(NoDuplicates);
    }
    internal static byte[]? Encode(Snapshot x)
    {
        if(!Validate(x))return null;
        var body=JsonSerializer.SerializeToUtf8Bytes(x,Options);
        return body.Length<=Limit?body:null;
    }
    internal static Snapshot? Decode(ReadOnlyMemory<byte> body,string expectedLineage)
    {
        if(body.IsEmpty||body.Length>Limit||!Key(expectedLineage))return null;
        try
        {
            using var json=JsonDocument.Parse(body,new JsonDocumentOptions{MaxDepth=10});
            if(json.RootElement.ValueKind!=JsonValueKind.Object||!NoDuplicates(json.RootElement))return null;
            var x=json.RootElement.Deserialize<Snapshot>(Options);
            return x is not null&&string.Equals(x.WorldLineage,expectedLineage,StringComparison.Ordinal)&&Validate(x)?x:null;
        }
        catch(JsonException){return null;}
    }
}
