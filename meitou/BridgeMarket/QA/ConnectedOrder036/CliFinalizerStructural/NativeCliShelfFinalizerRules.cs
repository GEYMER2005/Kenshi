using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Structural terminal check. Inputs stand for separately observed native facts;
/// this type neither authenticates a caller nor dispatches or mints a receipt.
internal static class NativeCliShelfFinalizerRules
{
    internal enum Outcome { Exact, UnknownFrozen }
    internal sealed record Frame(object Scope,object World,object Trade,long Tick,int Thread);
    internal sealed record Physical(bool ExactSameScope,long Tick,long BuyerUnits,long Shelf,long Depot,long BuyerCats,long SellerCats);
    internal sealed record Captured<TParty>(Frame Frame,IReadOnlyList<object> Batch,object Command,
        TParty Buyer,TParty Seller,string Record,Physical Before);
    internal sealed record NativeEvent<TParty>(bool WindowBuy,bool Delivered,bool Buyback,
        TParty Buyer,TParty Seller,string Record,long Tick,int Units,long Paid);
    internal sealed record Current<TParty>(Frame? Frame,IReadOnlyList<object> Batch,bool OriginalRan,
        bool ExclusiveNormalPhase,bool Invalid,Exception? Failure,int EventCount,NativeEvent<TParty>? Event);

    internal static bool MayReadPost<TParty>(Captured<TParty> a,Current<TParty> b)
    {
        if(b.Frame is not {} f||b.Failure is not null||!b.OriginalRan||!b.ExclusiveNormalPhase||b.Invalid||
           !ReferenceEquals(a.Frame.Scope,f.Scope)||!ReferenceEquals(a.Frame.World,f.World)||
           !ReferenceEquals(a.Frame.Trade,f.Trade)||a.Frame.Tick!=f.Tick||a.Frame.Thread!=f.Thread||
           !ReferenceEquals(a.Batch,b.Batch)||a.Batch.Count(x=>ReferenceEquals(x,a.Command))!=1||
           b.EventCount!=1||b.Event is not {WindowBuy:true,Delivered:true,Buyback:false,Units:3,Paid:90} sale||
           sale.Tick!=a.Frame.Tick||sale.Record!=a.Record)return false;
        return EqualityComparer<TParty>.Default.Equals(sale.Buyer,a.Buyer)&&
               EqualityComparer<TParty>.Default.Equals(sale.Seller,a.Seller);
    }

    internal static Outcome Complete<TParty>(Captured<TParty> a,Current<TParty> b,Physical? after)
    {
        if(!MayReadPost(a,b)||after is not {ExactSameScope:true} p||
           a.Before is not {ExactSameScope:true,Shelf:3,Depot:2} pre||pre.Tick!=a.Frame.Tick||
           p.Tick!=a.Frame.Tick||b.Event is not {} sale||
           pre.BuyerUnits<0||pre.BuyerUnits>long.MaxValue-3||pre.BuyerCats<sale.Paid||
           pre.SellerCats<0||pre.SellerCats>long.MaxValue-sale.Paid||
           p.BuyerUnits!=pre.BuyerUnits+3||p.Shelf!=0||p.Depot!=pre.Depot||
           p.BuyerCats!=pre.BuyerCats-sale.Paid||p.SellerCats!=pre.SellerCats+sale.Paid)return Outcome.UnknownFrozen;
        return Outcome.Exact;
    }
}
