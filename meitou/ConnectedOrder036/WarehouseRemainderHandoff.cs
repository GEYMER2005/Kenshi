using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Structural, unwired gate between a real, already-proven shelf leg and a
/// separate warehouse yes/no prompt. It does not derive evidence from logs,
/// drive UI, create a custody row, reserve stock, or charge.
internal sealed class WarehouseRemainderHandoff
{
    // Serial host must source Live from a fresh physical inspection after the
    // shelf sale. Quote comes from WarehouseOnlyQuote + PreparedNativeQuoteBinding;
    // its tagged Variant is NOT the neutral exact identity in Live.Source.Variant.
    // MeasuredUiFrame is the post-sale warehouse catalogue frame, not shelf UI index.
    internal sealed record Attestation(NativeShelfLegProvenance.Stamp Live,long MeasuredUiFrameTick,long MeasuredUiFrame,
        object PhysicalDepot,object BuyerPurse,object SellerPurse,string NeutralVariant,long QuoteTotal,long OutstandingCats,
        int FreeWarehouseUnits,bool ExactWarehouseQuote,bool NoMatchingNativeShelfRow,WarehouseConsentBridge.Quote Quote);

    internal sealed class Pending
    {
        internal Pending(NativeShelfLegProvenance.Receipt receipt,WarehouseConsentBridge.Dialog dialog)
          => (ShelfReceipt,Dialog)=(receipt,dialog);
        internal NativeShelfLegProvenance.Receipt ShelfReceipt { get; }
        internal WarehouseConsentBridge.Dialog Dialog { get; }
    }

    /// This is consent evidence only. Future hosts must revalidate live native
    /// bindings and journal capacity before any separate real acceptance.
    internal sealed record Evidence(Pending Prompt,WarehouseConsentBridge.Acknowledgement Yes);
    sealed record Slot(Pending Prompt,Attestation Issue,WarehouseConsentBridge Bridge,object? OwnedModal);
    readonly object gate=new();
    Slot? current;

    static bool SameScope(NativeShelfLegProvenance.Source a,NativeShelfLegProvenance.Source b)
       =>a==b&&ReferenceEquals(a.Session.World,b.Session.World)&&ReferenceEquals(a.Session.Window,b.Session.Window);

    static bool SameAmounts(NativeShelfLegProvenance.Stamp a,NativeShelfLegProvenance.Stamp b)
       =>a.StockRevision==b.StockRevision&&a.BuyerUnits==b.BuyerUnits&&a.Shelf==b.Shelf&&a.Depot==b.Depot&&
         a.BuyerCats==b.BuyerCats&&a.SellerCats==b.SellerCats;

    static bool Valid(NativeShelfLegProvenance.Ticket shelf,Attestation x)
    {
       var live=x.Live;var q=x.Quote;var scope=shelf.Source;var s=scope.Session;var w=q.Window;
       return shelf.Spec is {Immediate:3,Deferred:2}&&SameScope(scope,live.Source)&&!live.Held&&
          live.Tick>=shelf.IssuedTick&&live.Tick<shelf.Spec.Expires&&live.Tick==x.MeasuredUiFrameTick&&
          live.StockRevision>=shelf.Row.Revision&&x.MeasuredUiFrame>=0&&q.RowRevision==x.MeasuredUiFrame&&
          live.Shelf==0&&live.Depot==2&&x.FreeWarehouseUnits==2&&x.ExactWarehouseQuote&&x.NoMatchingNativeShelfRow&&
          x.PhysicalDepot is not null&&x.BuyerPurse is not null&&x.SellerPurse is not null&&
          !ReferenceEquals(x.BuyerPurse,x.SellerPurse)&&scope.Variant==x.NeutralVariant&&
          w.Lineage==s.Lineage&&w.Business==s.Business&&w.Counter==s.Counter&&w.Seat==0&&w.Seat==s.Seat&&
          w.WindowEpoch==s.Epoch&&w.NativeBuyer==s.Buyer&&w.NativeSeller==s.Seller&&
          q.Order!=Guid.Empty&&q.Order==shelf.Spec.ProposedOrder&&q.RowToken!=Guid.Empty&&
          q.Variant is {Length:>0 and <=4096}&&q.Units==2&&q.UnitPrice is >0 and <=1_000_000&&
          x.QuoteTotal==q.UnitPrice*2&&live.Tick<q.QuoteExpires&&q.QuoteExpires<=shelf.Spec.Expires&&
          x.OutstandingCats>=0&&live.BuyerCats>=x.OutstandingCats&&live.BuyerCats-x.OutstandingCats>=x.QuoteTotal&&
          live.SellerCats>=0&&live.SellerCats<=long.MaxValue-x.QuoteTotal;
    }

    static bool SameLive(Attestation previous,Attestation fresh)
       =>SameScope(previous.Live.Source,fresh.Live.Source)&&SameAmounts(previous.Live,fresh.Live)&&
         fresh.Live.Tick>=previous.Live.Tick&&previous.MeasuredUiFrame==fresh.MeasuredUiFrame&&
         previous.Quote==fresh.Quote&&previous.NeutralVariant==fresh.NeutralVariant&&
         previous.QuoteTotal==fresh.QuoteTotal&&previous.OutstandingCats==fresh.OutstandingCats&&
         ReferenceEquals(previous.PhysicalDepot,fresh.PhysicalDepot)&&
         ReferenceEquals(previous.BuyerPurse,fresh.BuyerPurse)&&ReferenceEquals(previous.SellerPurse,fresh.SellerPurse);

    // Stage only when the post-sale native snapshot really shows the valid
    // warehouse-only offer. A stale snapshot with shelf row still present
    // never consumes a good receipt; the host can wait for one fresh view.
    internal Pending? Prepare(NativeShelfLegProvenance nativeFence,NativeShelfLegProvenance.Ticket shelf,Attestation fresh)
    {
       lock(gate){
          if(current is not null||!Valid(shelf,fresh))return null;
          // Only the original fence's one-shot Take can grant a shelf proof.
          // There is no API that accepts a caller-created Receipt as authority.
          if(nativeFence.Take(shelf,fresh.Live) is not {} receipt||!ReferenceEquals(receipt.Ticket,shelf)||
             receipt.Sale is not {EventCount:1,WindowBuy:true,Delivered:true,Buyback:false,Units:3,Paid:>0} paid||
             receipt.Before.Shelf!=3||receipt.After.Shelf!=0||receipt.Before.Depot!=2||receipt.After.Depot!=2||
             paid.Record!=shelf.Source.Record||paid.Buyer!=shelf.Source.Session.Buyer||
             paid.Seller!=shelf.Source.Session.Seller)return null;
          // Per prompt instance: dropping the slot also drops unconsumed replies,
          // including any after a native close/reopen.
          var bridge=new WarehouseConsentBridge();
          bridge.Publish(fresh.Quote.Window,fresh.MeasuredUiFrame);
          if(bridge.Offer(fresh.Quote,fresh.Live.Tick) is not {} dialog)return null;
          var result=new Pending(receipt,dialog);
          current=new(result,fresh,bridge,null);
          return result;
       }
    }

    // The future native bridge does this only after the actual Confirm operation
    // returns with its exact PendingConfirmation instance. A forwarded display
    // descriptor is not a displayed modal, and cannot authorize a reply.
    internal bool BindDisplayed(Pending expected,object nativeModal,Attestation fresh)
    {
       lock(gate){
          if(current is not {OwnedModal:null} s||!ReferenceEquals(expected,s.Prompt)||nativeModal is null)return false;
          if(!Valid(expected.ShelfReceipt.Ticket,fresh)||!SameLive(s.Issue,fresh)){current=null;return false;}
          current=s with{OwnedModal=nativeModal};
          return true;
       }
    }

    // Only the exact owned modal callback may submit the exact dialog object,
    // via a future serial UI bridge. Non-matching controls are not later Yes.
    internal Evidence? Reply(Pending expected,WarehouseConsentBridge.Dialog clicked,object actualNativeModal,bool yes,Attestation fresh)
    {
       lock(gate){
          if(current is not {OwnedModal:{} own} s||!ReferenceEquals(expected,s.Prompt)||
             !ReferenceEquals(clicked,s.Prompt.Dialog)||!ReferenceEquals(actualNativeModal,own))return null;
          current=null;
          if(!Valid(expected.ShelfReceipt.Ticket,fresh)||!SameLive(s.Issue,fresh))return null;
          s.Bridge.Publish(fresh.Quote.Window,fresh.MeasuredUiFrame);
          if(!s.Bridge.Reply(clicked.Nonce,fresh.Quote.Window,yes,fresh.MeasuredUiFrame,fresh.Live.Tick)||
             s.Bridge.TakeAccepted() is not {} response||!ReferenceEquals(response.Issued,clicked)||
             response.AcceptedAt!=fresh.Live.Tick)return null;
          return new(expected,response);
       }
    }

    // Call before processing a replacement/closed window or inactive/unloaded
    // attestation. An old dialog callback cannot reopen this consumed proof.
    internal void Clear(){lock(gate){current=null;}}
}
