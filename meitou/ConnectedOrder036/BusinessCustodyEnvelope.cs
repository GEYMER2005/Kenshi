using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LivingEconomyBridge.ConnectedOrder;

/// Journal schema for a bounded pilot. One save and one native money anchor.
/// Scope comes from configuration, never from a missing sidecar; no native writes here.
internal static class BusinessCustodyEnvelope
{
    internal enum Stage { Accepted, InTransit, Paid, Returned, Voided }
    internal sealed record Binding(string Business,string Counter,string Owner,string Depot,ulong Seller);
    internal sealed record Scope(string Lineage,ulong Buyer,IReadOnlyList<Binding> VerifiedBusinesses);
    internal sealed record Row(CarriedCheckoutEnvelope.Offer Offer,ulong Porter,string OriginalDepot,Guid Consent,
           long AcceptedAt,long PickupDeadline,Stage Phase,CarriedCheckoutEnvelope.Snapshot? Physical);
    internal sealed record Snapshot(int Schema,string Lineage,ulong Buyer,long Revision,Row[] Orders);
    const int Limit=96_000;
    static readonly JsonSerializerOptions Options=new(){
        MaxDepth=12,RespectRequiredConstructorParameters=true,UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow
    };
    static bool Key(string? s)=>s is {Length:>0 and <=512}&&s.Trim()==s&&!s.Any(char.IsControl);
    static bool ValidScope(Scope s)=>Key(s.Lineage)&&s.Buyer!=0&&s.VerifiedBusinesses is {Count:>0 and <=16}&&
        s.VerifiedBusinesses.All(b=>b is not null&&Key(b.Business)&&Key(b.Counter)&&Key(b.Owner)&&Key(b.Depot)&&
           b.Counter!=b.Depot&&b.Seller!=0&&b.Seller!=s.Buyer)&&
        s.VerifiedBusinesses.Select(b=>(b.Business,b.Counter)).Distinct().Count()==s.VerifiedBusinesses.Count;
    static bool Active(Row r)=>r.Phase is Stage.Accepted or Stage.InTransit;
    static bool ValidRow(Scope scope,Row row)
    {
       var o=row.Offer;
       if(o is null||o.Order==Guid.Empty||row.Consent==Guid.Empty||o.Lineage!=scope.Lineage||o.Buyer!=scope.Buyer||
          !Key(o.Record)||!Key(o.PriceSnapshot)||o.Variant is not {Length:>0 and <=4096}||o.Variant.Any(char.IsControl)||
          o.Seller==0||o.Seller==scope.Buyer||row.Porter==0||row.Porter==scope.Buyer||row.Porter==o.Seller||
          o.Units is <=0 or >4096||o.UnitPrice is <=0 or >1_000_000||row.AcceptedAt<0||row.PickupDeadline<=row.AcceptedAt||
          row.PickupDeadline-row.AcceptedAt>100_000||
          !scope.VerifiedBusinesses.Any(b=>b.Business==o.Business&&b.Counter==o.Counter&&b.Owner==o.Owner&&
             b.Seller==o.Seller&&b.Depot==row.OriginalDepot))return false;
       if(row.Phase is Stage.Accepted or Stage.Voided)return row.Physical is null;
       var physical=row.Physical;
       if(physical is null||physical.Original!=o||physical.Carrier!=row.Porter||physical.Tick<row.AcceptedAt||
          physical.Origin?.Site!=row.OriginalDepot||physical.Origin.Owner!=o.Owner||
          CarriedCheckoutEnvelope.Encode(physical) is null)return false;
       return row.Phase switch {
          Stage.InTransit=>physical.Status==CarriedCheckoutEnvelope.Stage.InTransit&&physical.Tick<row.PickupDeadline,
          Stage.Paid=>physical.Status==CarriedCheckoutEnvelope.Stage.Paid&&
                      physical.Paid is {} receipt&&receipt.Tick>=row.AcceptedAt,
          Stage.Returned=>physical.Status==CarriedCheckoutEnvelope.Stage.Returned,
          _=>false
       };
    }
    static bool Exact(Scope scope,Snapshot s)=>ValidScope(scope)&&s.Schema==1&&s.Lineage==scope.Lineage&&s.Buyer==scope.Buyer&&
        s.Revision>=0&&s.Orders is {Length:<=96}&&s.Orders.All(x=>x is not null&&ValidRow(scope,x))&&
        s.Orders.Select(r=>r.Offer.Order).SequenceEqual(s.Orders.Select(r=>r.Offer.Order).Order())&&
        s.Orders.Select(r=>r.Offer.Order).Distinct().Count()==s.Orders.Length&&
        s.Orders.Select(r=>r.Consent).Distinct().Count()==s.Orders.Length&&
        s.Orders.Count(Active)<=2&&s.Orders.Where(Active).Select(r=>r.Porter).Distinct().Count()==s.Orders.Count(Active);
    static bool NoDuplicates(JsonElement e)=>e.ValueKind switch{
       JsonValueKind.Object=>e.EnumerateObject().GroupBy(p=>p.Name,StringComparer.Ordinal).All(g=>g.Count()==1&&NoDuplicates(g.First().Value)),
       JsonValueKind.Array=>e.EnumerateArray().All(NoDuplicates),_=>true
    };
    internal static byte[]? Encode(Scope scope,Snapshot state)
    {
       if(!Exact(scope,state))return null;
       var raw=JsonSerializer.SerializeToUtf8Bytes(state,Options);
       return raw.Length<=Limit?raw:null;
    }
    internal static Snapshot? Decode(Scope scope,ReadOnlyMemory<byte> raw)
    {
       if(raw.Length is <=0 or >Limit)return null;
       try{
          using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions{MaxDepth=12});
          if(!NoDuplicates(doc.RootElement)||doc.RootElement.Deserialize<Snapshot>(Options) is not {} state||
             Encode(scope,state) is not {} canonical||!raw.Span.SequenceEqual(canonical))return null;
          return state;
       }catch(JsonException){return null;}
    }
    internal static bool CanAffordAdditional(Scope scope,Snapshot current,Row upcoming,long nativeWallet)
    {
       // A journal reservation is not a debit. The actual native sum can fall later,
       // so each settlement still has to recheck this same purse from scratch.
       if(nativeWallet<0||!Exact(scope,current)||upcoming.Phase!=Stage.Accepted||
          !ValidRow(scope,upcoming)||current.Orders.Any(x=>x.Offer.Order==upcoming.Offer.Order))return false;
       long remaining=nativeWallet;
       foreach(var row in current.Orders.Where(Active)){
          long charge=row.Offer.Units*row.Offer.UnitPrice;
          if(charge>remaining)return false;
          remaining-=charge;
       }
       return upcoming.Offer.Units*upcoming.Offer.UnitPrice<=remaining;
    }
    internal static Snapshot? Next(Scope scope,Snapshot previous,long expectedRevision,Row proposed)
    {
       if(!Exact(scope,previous)||previous.Revision!=expectedRevision||expectedRevision==long.MaxValue||
          !ValidRow(scope,proposed))return null;
       var old=previous.Orders.SingleOrDefault(x=>x.Offer.Order==proposed.Offer.Order);
       bool legal;
       if(old is null)legal=proposed.Phase==Stage.Accepted;
       else{
          if(old.Offer!=proposed.Offer||old.Consent!=proposed.Consent||old.Porter!=proposed.Porter||
             old.OriginalDepot!=proposed.OriginalDepot||old.AcceptedAt!=proposed.AcceptedAt||old.PickupDeadline!=proposed.PickupDeadline)return null;
          legal=old.Phase==Stage.Accepted&&(proposed.Phase is Stage.InTransit or Stage.Voided)||
                old.Phase==Stage.InTransit&&(proposed.Phase is Stage.Paid or Stage.Returned)&&
                proposed.Physical is {} fin&&old.Physical is {} pending&&fin.Origin==pending.Origin&&fin.Carrier==pending.Carrier&&
                fin.Tag==pending.Tag&&fin.Tick>=pending.Tick&&pending.Revision<long.MaxValue&&fin.Revision==pending.Revision+1&&
                (fin.Status!=CarriedCheckoutEnvelope.Stage.Paid||fin.Paid is {} receipt&&receipt.Tick>=pending.Tick);
       }
       if(!legal)return null;
       var ordered=previous.Orders.Where(x=>x.Offer.Order!=proposed.Offer.Order).Append(proposed).OrderBy(x=>x.Offer.Order).ToArray();
       var next=previous with {Revision=expectedRevision+1,Orders=ordered};
       return Encode(scope,next) is not null?next:null;
    }
}

