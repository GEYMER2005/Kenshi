using System;
using System.Linq;

internal static class Parity
{
    internal enum Stage { Match, Unknown, Conflict }
    internal enum Origin { RenderedNativePrice, ExistingPreDebitQuote, CachedRowEcho, Model, Receipt }
    internal sealed record Scope(string SaveSha,string Town,string Counter,string Owner,string Template,string BuyerHand,string SellerHand,
        int Seat,object Window,long Epoch,string RowToken,string Variant,int Units,bool Selling,long PriceRevision);
    internal sealed record Price(Scope Scope,Origin Origin,object Provenance,long Tick,long ValidUntil,long Unit,long Total);
    internal sealed record Guard(Scope Scope,long Tick,string PhysicalStock,string BuyerStock,long BuyerCats,long SellerCats,long SaleSeq,
        long OrderSeq,string? DemandRevision); // null=unobserved; "not-installed" is an explicit checked state
    internal sealed record Outcome(Stage State,string Reason,bool DemandObserved);
    static Outcome Unk(string x)=>new(Stage.Unknown,x,false);
    static Outcome Bad(string x)=>new(Stage.Conflict,x,false);
    static bool Text(string? x)=>x is {Length:>0 and <=1024}&&!x.Any(char.IsControl);
    static bool Hex(string? x)=>x is {Length:64}&&x.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    static bool Valid(Scope s)=>Hex(s.SaveSha)&&Text(s.Town)&&Text(s.Counter)&&Text(s.Owner)&&Text(s.Template)&&
        Text(s.BuyerHand)&&Text(s.SellerHand)&&s.BuyerHand!=s.SellerHand&&s.Seat==0&&s.Window is not null&&s.Epoch>0&&
        Text(s.RowToken)&&Hex(s.Variant)&&s.Units==1&&!s.Selling&&s.PriceRevision>=0;
    static bool Same(Scope a,Scope b)=>ReferenceEquals(a.Window,b.Window)&&a==b;
    internal static Outcome One(Price? painted,Price? quoted,Guard? before,Guard? after)
    {
        if(painted is null||quoted is null||before is null||after is null)return Unk("missing-existing-observation-no-republish");
        if(painted.Origin!=Origin.RenderedNativePrice||quoted.Origin!=Origin.ExistingPreDebitQuote||
           ReferenceEquals(painted.Provenance,quoted.Provenance)||painted.Provenance is null||quoted.Provenance is null)
           return Unk("independent-price-surfaces-required");
        if(!Valid(painted.Scope)||!Same(painted.Scope,quoted.Scope)||!Same(painted.Scope,before.Scope)||!Same(painted.Scope,after.Scope))
           return Bad("scope-window-token-or-revision-mismatch");
        if(before.Tick<0||after.Tick<before.Tick||painted.Tick<before.Tick||quoted.Tick<before.Tick||
           painted.Tick>after.Tick||quoted.Tick>after.Tick||painted.ValidUntil<=after.Tick||quoted.ValidUntil<=after.Tick)
           return Bad("unbracketed-or-expired");
        if(!Hex(before.PhysicalStock)||!Hex(before.BuyerStock)||!Hex(after.PhysicalStock)||!Hex(after.BuyerStock)||
           before.BuyerCats<0||before.SellerCats<0||before.SaleSeq<0||before.OrderSeq<0)return Unk("state-observation-not-attested");
        if(before.PhysicalStock!=after.PhysicalStock||before.BuyerStock!=after.BuyerStock||before.BuyerCats!=after.BuyerCats||
           before.SellerCats!=after.SellerCats||before.SaleSeq!=after.SaleSeq||before.OrderSeq!=after.OrderSeq||
           before.DemandRevision!=after.DemandRevision)return Bad("state-drift");
        if(painted.Unit<=0||quoted.Unit<=0||painted.Total!=painted.Unit||quoted.Total!=quoted.Unit||painted.Unit!=quoted.Unit)
           return Bad("price-mismatch");
        return new(Stage.Match,"per-city-single-unit-parity",Text(before.DemandRevision));
    }
    internal static Outcome Pair(Price? a,Price? aq,Guard? ab,Guard? aa,Price? b,Price? bq,Guard? bb,Guard? ba)
    {
        var left=One(a,aq,ab,aa);var right=One(b,bq,bb,ba);
        if(left.State!=Stage.Match)return left;
        if(right.State!=Stage.Match)return right;
        var s=a!.Scope;var t=b!.Scope;
        if(s.Town==t.Town||s.Counter==t.Counter||s.SellerHand==t.SellerHand||s.Owner!=t.Owner||
           s.Template!=t.Template||s.Variant!=t.Variant||ReferenceEquals(s.Window,t.Window))
           return Bad("not-independent-control-pair");
        return new(Stage.Match,"per-city-parity-only-no-scarcity-causality",left.DemandObserved&&right.DemandObserved);
    }
}
