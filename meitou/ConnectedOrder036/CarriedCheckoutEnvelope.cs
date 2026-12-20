using System;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LivingEconomyBridge.ConnectedOrder;

/// Structural, immutable facts for a checkout whose cargo is already in one
/// native porter. Acceptance of bytes is not live custody, permission, or payment.
internal static class CarriedCheckoutEnvelope
{
    internal const int Version=2;
    const int Limit=12_288;
    internal enum Stage { InTransit, Paid, Returned }
    internal sealed record Offer(Guid Order,string Lineage,string Business,string Counter,string Owner,
        ulong Seller,ulong Buyer,string PriceSnapshot,string Record,string Variant,int Units,long UnitPrice);
    internal sealed record NativePayment(Offer Original,ulong Carrier,long Tick,
        long BuyerBefore,long BuyerAfter,long SellerBefore,long SellerAfter);
    internal sealed record NativeOrigin(string Site,string Record,string Owner,int Town);
    internal sealed record NativeReturn(NativeOrigin ExactOrigin,ulong Carrier,long Tick,int Units);
    internal sealed record Snapshot(int Schema,Offer Original,ulong Carrier,string Tag,long Revision,long Tick,Stage Status,NativePayment? Paid,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] NativeOrigin? Origin=null,
        [property:JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)] NativeReturn? Returned=null);
    static readonly JsonSerializerOptions Options=new(){
        MaxDepth=12, RespectRequiredConstructorParameters=true, UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    static bool Key(string? s,int limit=512)=>s is {Length:>0}&&s.Length<=limit&&s==s.Trim()&&!s.Any(char.IsControl);
    static bool ValidOffer(Offer? o)=>o is not null&&o.Order!=Guid.Empty&&
         Key(o.Lineage)&&Key(o.Business)&&Key(o.Counter)&&Key(o.Owner)&&
         Key(o.PriceSnapshot)&&Key(o.Record)&&Key(o.Variant,4096)&&
         o.Seller!=0&&o.Buyer!=0&&o.Seller!=o.Buyer&&o.Units is >0 and <=4096&&o.UnitPrice is >0 and <=1_000_000;
    static bool Valid(Snapshot x)
    {
       var o=x.Original;
       if(x.Schema!=Version||!ValidOffer(o)||x.Carrier==0||x.Carrier==o.Buyer||x.Carrier==o.Seller||
          x.Revision<0||x.Tick<0||x.Tag!=o.Order.ToString("N")||!Enum.IsDefined(x.Status))return false;
       if(x.Origin is {} origin&&(!Key(origin.Site)||!Key(origin.Record)||origin.Owner!=o.Owner))return false;
       if(x.Status==Stage.InTransit)return x.Paid is null&&x.Returned is null;
       if(x.Status==Stage.Returned)return x.Paid is null&&x.Origin is {} src&&x.Returned is {} receipt&&
          receipt.ExactOrigin==src&&receipt.Carrier==x.Carrier&&receipt.Tick==x.Tick&&receipt.Units==o.Units;
       if(x.Returned is not null)return false;
       var r=x.Paid;
       if(r is null||r.Original!=o||r.Carrier!=x.Carrier||r.Tick<0||r.Tick>x.Tick||
          r.BuyerBefore<0||r.BuyerAfter<0||r.SellerBefore<0||r.SellerAfter<0)return false;
       long total=o.Units*o.UnitPrice;
       return r.BuyerBefore>=total&&r.BuyerAfter==r.BuyerBefore-total&&
          r.SellerBefore<=long.MaxValue-total&&r.SellerAfter==r.SellerBefore+total;
    }
    static bool NoDuplicates(JsonElement node)
    {
       if(node.ValueKind==JsonValueKind.Object){
          var keys=new System.Collections.Generic.HashSet<string>(StringComparer.Ordinal);
          return node.EnumerateObject().All(p=>keys.Add(p.Name)&&NoDuplicates(p.Value));
       }
       return node.ValueKind!=JsonValueKind.Array||node.EnumerateArray().All(NoDuplicates);
    }
    internal static byte[]? Encode(Snapshot x){
       if(!Valid(x))return null;
       var bytes=JsonSerializer.SerializeToUtf8Bytes(x,Options);
       return bytes.Length<=Limit?bytes:null;
    }
    // expected comes from separately authorized shop configuration and observed quote,
    // never from deserialized content alone. No implicit v1 recovery/upgrade.
    internal static Snapshot? Decode(ReadOnlyMemory<byte> bytes,Offer expected)
    {
       if(bytes.IsEmpty||bytes.Length>Limit||!ValidOffer(expected))return null;
       try{
          using var doc=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=12});
          if(doc.RootElement.ValueKind!=JsonValueKind.Object||!NoDuplicates(doc.RootElement))return null;
          var result=doc.RootElement.Deserialize<Snapshot>(Options);
          return result is not null&&result.Original==expected&&Valid(result)?result:null;
       }catch(JsonException){return null;}
    }
    internal static Snapshot? CloseReturned(Snapshot pending,NativeReturn witnessed)
    {
       if(!Valid(pending)||pending.Status!=Stage.InTransit||pending.Revision==long.MaxValue||witnessed.Tick<pending.Tick)return null;
       var result=pending with {Revision=pending.Revision+1,Tick=witnessed.Tick,Status=Stage.Returned,Returned=witnessed};
       return Valid(result)?result:null;
    }
    internal static Snapshot? Close(Snapshot pending,NativePayment witnessed,long nextTick)
    {
       if(!Valid(pending)||pending.Status!=Stage.InTransit||pending.Revision==long.MaxValue||
          nextTick<pending.Tick||witnessed.Tick<pending.Tick)return null;
       var settled=pending with {Revision=pending.Revision+1,Tick=nextTick,Status=Stage.Paid,Paid=witnessed};
       return Valid(settled)?settled:null;
    }
}
