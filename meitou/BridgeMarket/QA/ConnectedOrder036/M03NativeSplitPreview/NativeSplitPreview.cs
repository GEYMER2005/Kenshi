using System;
using Meitou.Simulation.Items;

namespace BridgeMarket.QA;

internal static class NativeSplitPreview
{
    internal enum Status { Unknown, LeaveNativeUnchanged, SeparateWarehousePath, Preview }
    [Flags]
    internal enum Evidence
    {
        None=0, NativeMounted=1, SoleSeatOwnsBuyer=2, ExactEmittedRow=4, OneNativeWholeRow=8,
        IndependentPhysicalSources=16, VerifiedFreeDepot=32, FullFit=64, FilterAndPatchFree=128,
        PlainNoChargeNoBuyback=256, SerialFresh=512,
        All=1023
    }
    internal sealed record Scope(object World,object Window,object Seat,object BuyerPurse,object SellerPurse,
        object PhysicalShelf,object PhysicalDepot,ulong Buyer,ulong Seller,long Epoch,
        string SaveLineage,string Counter,string Owner,string Depot);
    internal sealed record Goods(string Record,string Variant);
    internal sealed record NativeRow(InventoryItemToken Token, Goods Goods, int MatchingRows,bool Enabled,bool Buyback,
        bool ChargeAccountingIndependent,bool ChargeFree,long NativeUnitCats,long ExactNativeWholeCats);
    internal sealed record Physical(Goods ShelfGoods,Goods DepotGoods,long ShelfUnits,long FreeDepotUnits,long StockGeneration);
    internal sealed record Sample(Scope Scope,NativeRow Row,Physical Physical,long CurrentTick,long SampleTick,long SemanticGeneration,
        long BuyerCats,long SellerCats,long VerifiedFits,bool Held,Evidence Known);
    internal sealed record Proposal(int Selected,int Immediate,int Deferred,long ObservedShelfCats,Goods ExactGoods);
    internal readonly record struct Result(Status State,Proposal? Terms);
    static Result Fail()=>new(Status.Unknown,null);
    static bool Text(string? s)=>!string.IsNullOrWhiteSpace(s)&&s.AsSpan().Trim().Length==s.Length&&
        !s.AsSpan().ContainsAny('\0','\r','\n');
    static bool Valid(Scope s)=>s.World is not null&&s.Window is not null&&s.Seat is not null&&
        s.BuyerPurse is not null&&s.SellerPurse is not null&&!ReferenceEquals(s.BuyerPurse,s.SellerPurse)&&
        s.PhysicalShelf is not null&&s.PhysicalDepot is not null&&!ReferenceEquals(s.PhysicalShelf,s.PhysicalDepot)&&
        s.Buyer>0&&s.Seller>0&&s.Buyer!=s.Seller&&s.Epoch>0&&Text(s.SaveLineage)&&Text(s.Counter)&&Text(s.Owner)&&
        Text(s.Depot)&&s.Counter!=s.Depot;
    static bool Same(Scope a,Scope b)=>ReferenceEquals(a.World,b.World)&&ReferenceEquals(a.Window,b.Window)&&
        ReferenceEquals(a.Seat,b.Seat)&&ReferenceEquals(a.BuyerPurse,b.BuyerPurse)&&ReferenceEquals(a.SellerPurse,b.SellerPurse)&&
        ReferenceEquals(a.PhysicalShelf,b.PhysicalShelf)&&ReferenceEquals(a.PhysicalDepot,b.PhysicalDepot)&&
        a.Buyer==b.Buyer&&a.Seller==b.Seller&&a.Epoch==b.Epoch&&a.SaveLineage==b.SaveLineage&&a.Counter==b.Counter&&a.Owner==b.Owner&&a.Depot==b.Depot;
    static bool Core(Sample a)=>a is {Scope:{},Row:{},Physical:{},CurrentTick:>=0,SemanticGeneration:>=0,Held:false}&&
        a.CurrentTick==a.SampleTick&&Valid(a.Scope)&&a.Physical.StockGeneration>=0&&a.Physical.ShelfUnits>=0&&
        a.Physical.FreeDepotUnits>=0&&a.BuyerCats>=0&&a.SellerCats>=0;
    internal static Result Read(Sample? selectedFrom,Sample? fresh,int selected,int diagnosedMax,long expiresExclusive)
    {
        if(selected<=0||diagnosedMax<=0||selected>diagnosedMax||selectedFrom is not {} a||fresh is not {} b||
           !Core(a)||!Core(b)||b.CurrentTick<a.CurrentTick||b.CurrentTick>=expiresExclusive||!Same(a.Scope,b.Scope)||
           a.Row!=b.Row||a.Physical!=b.Physical||a.SemanticGeneration!=b.SemanticGeneration||
           a.BuyerCats!=b.BuyerCats||a.SellerCats!=b.SellerCats||a.VerifiedFits!=b.VerifiedFits||a.Known!=b.Known)return Fail();
        var p=b.Physical;
        // These are routing labels only. They neither authorize a vanilla action nor a warehouse order.
        if(selected<=p.ShelfUnits)return new(Status.LeaveNativeUnchanged,null);
        if(p.ShelfUnits==0)return new(Status.SeparateWarehousePath,null);
        var r=b.Row;
        if(b.Known!=Evidence.All||r is not { Goods:{}, MatchingRows:1, Enabled:true, Buyback:false,
           ChargeAccountingIndependent:true,ChargeFree:true,NativeUnitCats:>0,ExactNativeWholeCats:>0}||
           !Text(r.Goods.Record)||!Text(r.Goods.Variant)||p.ShelfGoods!=r.Goods||p.DepotGoods!=r.Goods||
           r.Token.Index<0||r.Token.Record!=r.Goods.Record||r.Token.Quantity!=p.ShelfUnits||
           r.Token.Quantity<=0||b.VerifiedFits<r.Token.Quantity)return Fail();
        int immediate=r.Token.Quantity,deferred=selected-immediate;
        if(deferred<=0||deferred>p.FreeDepotUnits||r.NativeUnitCats>long.MaxValue/immediate||
           r.ExactNativeWholeCats!=r.NativeUnitCats*immediate||
           r.ExactNativeWholeCats>b.BuyerCats||b.SellerCats>long.MaxValue-r.ExactNativeWholeCats)return Fail();
        // Multiply only as a linear-subset consistency check; use the independently observed whole term.
        return new(Status.Preview,new(selected,immediate,deferred,r.ExactNativeWholeCats,r.Goods));
    }
    internal static string Describe(Proposal p)=>FormattableString.Invariant(
        $"Предпросмотр: {p.Immediate} шт. с прилавка за {p.ObservedShelfCats} катов; {p.Deferred} шт. со склада не заказаны. Покупка не выполняется.");
}
