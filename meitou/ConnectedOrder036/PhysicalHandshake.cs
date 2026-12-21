using System;
using System.Collections.Generic;
using System.Linq;

internal static class PhysicalHandshake
{
    internal sealed record Source(string Key,string Owner,object Entity);
    internal sealed record Place(string Kind,string Key,object Grid,object? Worn,Source Source);
    // ExactIdentity must be a complete native attestation in addition to the explicit
    // mutable fields here. Null means unknown; empty is valid only for optional fields.
    internal sealed record Lot(int Slot,object Native,string ExactIdentity,string Material,string Tags,
      string Section,int X,int Y,int Width,int Height,bool Rotated,int Quantity,int ChargesBits,int MaxChargesBits);
    internal sealed record Grid(Place Place,bool Complete,IReadOnlyList<Lot> Lots);
    internal sealed record Context(object World,object Buyer,object Seller,object Mount,long Tick);
    internal enum Policy { SnapshotEqualityOnly, DetectInterveningWrites }
    internal sealed class Snapshot
    {
        internal readonly Context Context;
        readonly Grid[] grids;
        internal Snapshot(Context c,Grid[] own){ Context=c; grids=own; }
        internal bool Owns(string key,string owner,object entity) => grids.Any(g=>g.Place.Source.Key==key&&g.Place.Source.Owner==owner&&ReferenceEquals(g.Place.Source.Entity,entity));
        internal bool Same(Snapshot that)
        {
            var a=Context;var b=that.Context;
            if(!ReferenceEquals(a.World,b.World)||!ReferenceEquals(a.Buyer,b.Buyer)||
               !ReferenceEquals(a.Seller,b.Seller)||!ReferenceEquals(a.Mount,b.Mount)||
               grids.Length!=that.grids.Length)return false;
            for(int i=0;i<grids.Length;i++){
                var j=grids[i];var k=that.grids[i];var p=j.Place;var q=k.Place;
                if(p.Kind!=q.Kind||p.Key!=q.Key||!ReferenceEquals(p.Grid,q.Grid)||!ReferenceEquals(p.Worn,q.Worn)||
                   p.Source.Key!=q.Source.Key||p.Source.Owner!=q.Source.Owner||!ReferenceEquals(p.Source.Entity,q.Source.Entity)||
                   j.Lots.Count!=k.Lots.Count)return false;
                for(int s=0;s<j.Lots.Count;s++)
                  if(j.Lots[s]!=k.Lots[s]||!ReferenceEquals(j.Lots[s].Native,k.Lots[s].Native))return false;
            }
            return true;
        }
    }
    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&!x.Any(char.IsControl);
    internal static Snapshot? Read(Context c,IReadOnlyList<Grid> supplied)
    {
        if(c is null||c.World is null||c.Buyer is null||c.Seller is null||ReferenceEquals(c.Buyer,c.Seller)||
           c.Mount is null||c.Tick<0||supplied is null||supplied.Count is <1 or >64)return null;
        var roots=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var items=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var worn=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var ids=new HashSet<(string,string)>();
        var entities=new Dictionary<string,Source>(StringComparer.Ordinal);
        var eRefs=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var result=new List<Grid>();
        foreach(var g in supplied){
            if(g is not {Complete:true,Place:{} p,Lots:{Count:<=2048}}||
               p.Source is not {} s||!Key(s.Key)||!Key(s.Owner)||s.Entity is null||
               !Key(p.Key)||p.Grid is null||!roots.Add(p.Grid)||!ids.Add((s.Key,p.Key))||
               p.Kind is not ("main" or "worn")||(p.Kind=="worn")!=(p.Worn is not null)||
               p.Worn is {} backpack&&!worn.Add(backpack))return null;
            if(entities.TryGetValue(s.Key,out var previous)){
                if(previous.Owner!=s.Owner||!ReferenceEquals(previous.Entity,s.Entity))return null;
            }else if(!eRefs.Add(s.Entity))return null;else entities.Add(s.Key,s);
            var lots=new List<Lot>();
            var slots=new HashSet<int>();
            foreach(var x in g.Lots)
            {
                if(x is null||x.Native is null||!items.Add(x.Native)||x.Slot<0||!slots.Add(x.Slot)||
                   !Key(x.ExactIdentity,8192)||x.Material is null||x.Material.Length>512||x.Tags is null||x.Tags.Length>8192||
                   !Key(x.Section)||x.X<0||x.Y<0||x.Width<=0||x.Height<=0||x.Quantity<=0||
                   !float.IsFinite(BitConverter.Int32BitsToSingle(x.ChargesBits))||
                   !float.IsFinite(BitConverter.Int32BitsToSingle(x.MaxChargesBits)))return null;
                lots.Add(x);
            }
            result.Add(new(p,true,Array.AsReadOnly(lots.OrderBy(x=>x.Slot).ToArray())));
        }
        foreach(var group in result.GroupBy(x=>x.Place.Source.Key))
          if(group.Count(x=>x.Place.Kind=="main")!=1||group.Count(x=>x.Place.Kind=="worn")>1||
             group.Any(x=>x.Place.Worn is {} w&&!group.Single(y=>y.Place.Kind=="main").Lots.Any(l=>ReferenceEquals(l.Native,w))))return null;
        return new(c,result.OrderBy(x=>x.Place.Source.Key,StringComparer.Ordinal).ThenBy(x=>x.Place.Key,StringComparer.Ordinal).ToArray());
    }
    // Not a UI-frame or consent token. Authority for a complete live census and
    // current serial phase remains external; pair refuses any unproven policy.
    internal static bool Matches(Snapshot? postSale,Snapshot? fresh,Policy policy,long maxTickDelta)
        => policy==Policy.SnapshotEqualityOnly&&postSale is not null&&fresh is not null&&
           maxTickDelta>=0&&fresh.Context.Tick>=postSale.Context.Tick&&
           fresh.Context.Tick-postSale.Context.Tick<=maxTickDelta&&postSale.Same(fresh);
}
