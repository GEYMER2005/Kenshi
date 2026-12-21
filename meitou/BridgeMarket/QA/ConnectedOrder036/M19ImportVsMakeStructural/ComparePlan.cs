using System;
using System.Collections.Generic;
using System.Linq;

namespace CivicChoiceQA;
internal enum Kind { Import, Local }
internal enum Result { Unattested, AlreadySupplied, NoFeasible, Tie, Import, Local }
internal enum Status { Unknown, Proved }
internal sealed record Scope(string World,string City,string Owner,string Site,string NativeBill,long Revision,long Tick);
internal sealed record NeedLine(string ExactVariant,int Required,int ConfirmedOnHand);
internal sealed record Need(Scope Scope,IReadOnlyList<NeedLine> Bill,long? NativeCash,long AlreadyCommitted,long DueTick);
internal sealed record OfferedLine(string ExactVariant,int Units);
internal sealed record Evidence(string Id,string Source,Status Status);
internal sealed record Delivery(Scope Scope,Kind Kind,string ExactQuote,IReadOnlyList<OfferedLine> Cargo,
    long FirstTick,long LastTick,long Expires,long BaseCats,long WorkCats,long EnergyCats,long FreightCats,
    Evidence Ownership,Evidence Resources,Evidence Staff,Evidence Route,Evidence ExactStockOrRecipe,
    string SourceIdentity,string DestinationIdentity);
internal sealed record Decision(Result State,long? ImportCost=null,long? LocalCost=null,long? ExpectedLatest=null);

internal static class ComparePlan
{
    const long MaxCats=1_000_000_000_000;
    static bool Key(string? x)=>!string.IsNullOrWhiteSpace(x)&&x.Length<=512&&!x.Any(char.IsControl);
    static bool Cash(long x)=>x is >=0 and <=MaxCats;
    static bool Good(Evidence? e)=>e is {Status:Status.Proved}&&Key(e.Id)&&Key(e.Source);
    static bool ScopeValid(Scope? s)=>s is {Revision:>0,Tick:>=0}&&Key(s.World)&&Key(s.City)&&
        Key(s.Owner)&&Key(s.Site)&&Key(s.NativeBill);
    static bool Check(Delivery? x,Scope scope,Kind kind,IReadOnlyDictionary<string,int> shortage)
    {
        if(x is null||x.Scope!=scope||x.Kind!=kind||x.Cargo is null||x.Cargo.Count!=shortage.Count||
           !Key(x.ExactQuote)||!Key(x.SourceIdentity)||!Key(x.DestinationIdentity)||
           x.SourceIdentity==x.DestinationIdentity||
           x.FirstTick<scope.Tick||x.LastTick<x.FirstTick||x.Expires<=scope.Tick||x.Expires-scope.Tick>600||
           !Cash(x.BaseCats)||!Cash(x.WorkCats)||!Cash(x.EnergyCats)||!Cash(x.FreightCats)||
           !new[]{x.Ownership,x.Resources,x.Staff,x.Route,x.ExactStockOrRecipe}.All(Good)||
           new[]{x.Ownership.Id,x.Resources.Id,x.Staff.Id,x.Route.Id,x.ExactStockOrRecipe.Id}.Distinct(StringComparer.Ordinal).Count()!=5)
           return false;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        return x.Cargo.All(row=>row is not null&&Key(row.ExactVariant)&&seen.Add(row.ExactVariant)&&
           shortage.TryGetValue(row.ExactVariant,out var needed)&&row.Units==needed);
    }
    public static Decision Choose(Need? n,Delivery? incoming,Delivery? local)
    {
        if(n is null||!ScopeValid(n.Scope)||n.Bill is not {Count:>0 and <=64}||n.NativeCash is not {} cash||
           !Cash(cash)||!Cash(n.AlreadyCommitted)||n.AlreadyCommitted>cash||n.DueTick<n.Scope.Tick)
            return new(Result.Unattested);
        var distinct=new HashSet<string>(StringComparer.Ordinal);
        var shortage=new Dictionary<string,int>(StringComparer.Ordinal);
        foreach(var line in n.Bill)
        {
            if(line is null||!Key(line.ExactVariant)||!distinct.Add(line.ExactVariant)||
               line.Required is <=0 or >100000||line.ConfirmedOnHand<0)
                return new(Result.Unattested);
            if(line.Required>line.ConfirmedOnHand)shortage.Add(line.ExactVariant,line.Required-line.ConfirmedOnHand);
        }
        if(shortage.Count==0)return new(Result.AlreadySupplied);
        if(!Check(incoming,n.Scope,Kind.Import,shortage)||!Check(local,n.Scope,Kind.Local,shortage)||
           incoming is null||local is null||incoming.ExactQuote==local.ExactQuote||
           incoming.SourceIdentity==local.SourceIdentity||incoming.DestinationIdentity!=local.DestinationIdentity)
            return new(Result.Unattested);
        var i=checked(incoming.BaseCats+incoming.WorkCats+incoming.EnergyCats+incoming.FreightCats);
        var l=checked(local.BaseCats+local.WorkCats+local.EnergyCats+local.FreightCats);
        if(!Cash(i)||!Cash(l))return new(Result.Unattested);
        long left=cash-n.AlreadyCommitted;
        bool ic=i<=left&&incoming.LastTick<=n.DueTick,lc=l<=left&&local.LastTick<=n.DueTick;
        if(!ic&&!lc)return new(Result.NoFeasible,i,l);
        if(ic&&(!lc||i<l||i==l&&incoming.LastTick<local.LastTick))return new(Result.Import,i,l,incoming.LastTick);
        if(lc&&(!ic||l<i||i==l&&local.LastTick<incoming.LastTick))return new(Result.Local,i,l,local.LastTick);
        return new(Result.Tie,i,l);
    }
}
