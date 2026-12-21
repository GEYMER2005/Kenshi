using System;
using Meitou.Simulation;
using Meitou.Simulation.Items;
using Meitou.Simulation.Trading;

namespace LivingEconomyBridge.ConnectedOrder;

/// Unwired adapter for exactly one genuine native stack of three after an
/// explicit split selection. It cannot dispatch, save, accept a warehouse order
/// or turn a passive presentation test into purchase authority.
internal sealed class NativeShelfBuySelection
{
    internal enum Purpose { PreviewOnly, ExplicitShelfPurchase }

    // These are actual identity references sampled afresh by the future host.
    // Opaque identities allow the policy to be tested without an engine running.
    internal sealed record Mounted(object WorldSeat,object NativeWindowSeat,object BuyerPurse,object SellerPurse,
        object PhysicalShelfIdentity,object PhysicalDepotIdentity,int Seats,bool BuyerOwnedBySeat,bool PerPlayerVendorCats);
    internal sealed record Basis(Purpose Purpose,NativeShelfLegProvenance.Source Scope,Mounted Native,
        CharacterId Buyer,CharacterId Seller,InventoryItemToken NativeRow,long FrameRevision,
        bool RowEnabled,bool Held,int NativeRowUnits,long BuyerUnits,long Shelf,long Depot,long BuyerCats,long SellerCats,
        long QuotedShelfCats,long ConfirmedShelfCap,int VerifiedFits,bool FilterFree,bool NoBuyback);
    // SnapshotTick is a freshly attested engine-state tick, NOT the UI snapshot label.
    internal sealed record Current(Basis Basis,long WorldTick,long SnapshotTick);
    internal sealed class Intent
    {
       internal Intent(Guid selectionNonce,Basis selected,long issuedTick,long deadline)
          => (SelectionNonce,Selected,IssuedTick,Deadline)=(selectionNonce,selected,issuedTick,deadline);
       internal Guid SelectionNonce { get; }
       internal Basis Selected { get; }
       internal long IssuedTick { get; }
       internal long Deadline { get; }
    }

    readonly object gate=new();
    Intent? pending;
    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&x.Trim()==x;
    internal static bool Valid(Current c)
    {
       var b=c.Basis;var n=b.Native;var s=b.Scope.Session;
       return c.WorldTick>=0&&c.SnapshotTick==c.WorldTick&&b.Purpose==Purpose.ExplicitShelfPurchase&&
          s is {World:not null,Window:not null,Seat:0,Epoch:>0,Buyer:>0,Seller:>0}&&s.Buyer!=s.Seller&&
          Key(s.Save,2048)&&Key(s.Lineage)&&Key(s.Business)&&Key(s.Counter)&&Key(s.Owner)&&Key(s.Depot)&&s.Counter!=s.Depot&&
          Key(b.Scope.Record)&&Key(b.Scope.Variant,4096)&&n is {WorldSeat:not null,NativeWindowSeat:not null,
          BuyerPurse:not null,SellerPurse:not null,PhysicalShelfIdentity:not null,PhysicalDepotIdentity:not null,
          Seats:1,BuyerOwnedBySeat:true,PerPlayerVendorCats:false}&&ReferenceEquals(n.WorldSeat,n.NativeWindowSeat)&&
          !ReferenceEquals(n.BuyerPurse,n.SellerPurse)&&!ReferenceEquals(n.PhysicalShelfIdentity,n.PhysicalDepotIdentity)&&
          !b.Buyer.IsNone&&!b.Seller.IsNone&&b.Buyer!=b.Seller&&b.FrameRevision>=0&&
          b.NativeRow is {Index:>=0,Quantity:3}&&b.NativeRow.Record==b.Scope.Record&&
          b.RowEnabled&&!b.Held&&b.NativeRowUnits==3&&b.BuyerUnits>=0&&b.Shelf==3&&b.Depot==2&&
          b.QuotedShelfCats>0&&b.ConfirmedShelfCap>=b.QuotedShelfCats&&b.BuyerCats>=b.QuotedShelfCats&&
          b.SellerCats>=0&&b.SellerCats<=long.MaxValue-b.QuotedShelfCats&&b.VerifiedFits>=3&&b.FilterFree&&b.NoBuyback;
    }
    internal static bool Same(Basis a,Basis b)
    {
       // Record equality checks all immutable facts; require actual native reference
       // identity too, even if an opaque object implements value equality.
       if(a!=b)return false;
       var x=a.Native;var y=b.Native;var u=a.Scope.Session;var v=b.Scope.Session;
       return ReferenceEquals(u.World,v.World)&&ReferenceEquals(u.Window,v.Window)&&
          ReferenceEquals(x.WorldSeat,y.WorldSeat)&&ReferenceEquals(x.NativeWindowSeat,y.NativeWindowSeat)&&
          ReferenceEquals(x.BuyerPurse,y.BuyerPurse)&&ReferenceEquals(x.SellerPurse,y.SellerPurse)&&
          ReferenceEquals(x.PhysicalShelfIdentity,y.PhysicalShelfIdentity)&&ReferenceEquals(x.PhysicalDepotIdentity,y.PhysicalDepotIdentity);
    }

    // Caller supplies the same explicit-purchase basis used by the selector.
    // A native pilot initialized as PreviewOnly may never issue a live intent.
    internal Intent? Issue(PassiveQuantityIntent<Basis> selector,Current fresh)
    {
       lock(gate){
          if(!Valid(fresh))return null;
          if(pending is {} old){
             if(fresh.WorldTick<old.Deadline)return null;
             pending=null;
          }
          if(selector.TakeCompleted(fresh.Basis,fresh.WorldTick) is not {} choice||
             choice.Selected.Nonce==Guid.Empty||!Same(choice.Selected.Basis,fresh.Basis))return null;
          long next=fresh.WorldTick>long.MaxValue-2?long.MaxValue:fresh.WorldTick+2;
          long deadline=Math.Min(choice.Deadline,next);
          if(deadline<=fresh.WorldTick)return null;
          return pending=new(choice.Selected.Nonce,fresh.Basis,fresh.WorldTick,deadline);
       }
    }

    // A command may be materialized only for an immediate native Inputs call
    // inside the same verified serial boundary, never returned to a renderer,
    // serialized, scheduled, or enqueued for future evaluation. This type
    // does not call either Enqueue or Inputs. A future host that cannot provide
    // that atomic boundary must leave this method unwired.
    internal BuyItem? TakeForImmediateInputs(Intent expected,Current beforeInputs)
    {
       lock(gate){
          if(!ReferenceEquals(pending,expected))return null;
          pending=null;
          if(!Valid(beforeInputs)||beforeInputs.WorldTick<expected.IssuedTick||
             beforeInputs.WorldTick>=expected.Deadline||!Same(expected.Selected,beforeInputs.Basis))return null;
          var b=beforeInputs.Basis;
          return new BuyItem(b.NativeRow,3){Tick=beforeInputs.WorldTick,Seat=0,Into=b.Buyer,Equip=false,IntoBag=false};
       }
    }

    internal void Clear(){lock(gate){pending=null;}}
}
