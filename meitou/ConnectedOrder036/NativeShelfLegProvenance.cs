using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Single in-process fence for a native shelf leg that had a pre-existing, explicitly
/// confirmed split quantity. No engine hooks, journaling, dialogue or transfer API.
/// A future serial host must attest these fields from native queries and a single
/// actual native sale; they must never be populated from UI text, logs or quotations.
internal sealed class NativeShelfLegProvenance
{
    // Opaque keys are the actual world/window identities (not content-derived IDs).
    // Save is already normalized by the trusted host. Variant is the exact neutral
    // physical identity, with no order tag. Source fields must be independently resolved.
    internal sealed record Session(object World,object Window,string Save,string Lineage,string Business,
        string Counter,string Owner,string Depot,ulong Buyer,ulong Seller,int Seat,long Epoch);
    internal sealed record Source(Session Session,string Record,string Variant);
    // Token must be the full native token or a lossless canonical encoding thereof.
    internal interface IExactRowToken { int Index { get; } string Record { get; } int Quantity { get; } }
    internal sealed record Row(int Index,string Token,long Revision,IExactRowToken? ExactNative=null);
    internal sealed record Stamp(Source Source,long Tick,long StockRevision,long BuyerUnits,long Shelf,
        long Depot,long BuyerCats,long SellerCats,bool Held);
    internal sealed record Spec(Guid ProposedOrder,int Immediate,int Deferred,long Expires);
    internal sealed record NativeSale(int EventCount,bool WindowBuy,bool Delivered,bool Buyback,
        ulong Buyer,ulong Seller,string Record,int Units,long Paid,long Tick);
    internal sealed record Observation(object NativeDispatch,Row Selected,Stamp Before,Stamp After,NativeSale Event);

    // Tickets are matched by reference to the single current slot; copying all
    // fields or replaying an old nonce cannot recreate a live ticket.
    internal sealed class Ticket
    {
        internal Ticket(Guid nonce,Spec spec,Stamp selection,Row row)
          => (Nonce,Spec,Selection,Row)=(nonce,spec,selection,row);
        internal Guid Nonce { get; }
        internal Spec Spec { get; }
        internal Stamp Selection { get; }
        internal Source Source=>Selection.Source;
        internal Row Row { get; }
        internal long IssuedTick=>Selection.Tick;
    }

    // Only the fence creates the receipt. No dispatch object is returned to consumers.
    internal sealed class Receipt
    {
        internal Receipt(Ticket ticket,Stamp before,Stamp after,NativeSale sale)
          => (Ticket,Before,After,Sale)=(ticket,before,after,sale);
        internal Ticket Ticket { get; }
        internal Stamp Before { get; }
        internal Stamp After { get; }
        internal NativeSale Sale { get; }
    }

    sealed record Slot(Ticket Ticket,object Dispatch,Receipt? Proof,PhysicalHandshake.Snapshot? Manifest=null,long ProofExpires=0,object? Depot=null);
    readonly object gate=new();
    Slot? current;

    static bool Key(string? x,int max=512)=>x is {Length:>0}&&x.Length<=max&&x.Trim()==x&&!x.AsSpan().ContainsAny('\0','\r','\n');
    static bool Valid(Source x)=>x.Session is {World:not null,Window:not null,Seat:0,Epoch:>0,Buyer:>0,Seller:>0} s&&
       s.Buyer!=s.Seller&&Key(s.Save,2048)&&Key(s.Lineage)&&Key(s.Business)&&Key(s.Counter)&&Key(s.Owner)&&
       Key(s.Depot)&&s.Counter!=s.Depot&&Key(x.Record)&&Key(x.Variant,4096);
    static bool SameSession(Session a,Session b)=>ReferenceEquals(a.World,b.World)&&ReferenceEquals(a.Window,b.Window)&&
       a.Save==b.Save&&a.Lineage==b.Lineage&&a.Business==b.Business&&a.Counter==b.Counter&&a.Owner==b.Owner&&a.Depot==b.Depot&&
       a.Buyer==b.Buyer&&a.Seller==b.Seller&&a.Seat==b.Seat&&a.Epoch==b.Epoch;
    static bool Same(Source a,Source b)=>SameSession(a.Session,b.Session)&&a.Record==b.Record&&a.Variant==b.Variant;
    static bool Valid(Stamp x)=>Valid(x.Source)&&!x.Held&&x.Tick>=0&&x.StockRevision>=0&&x.BuyerUnits>=0&&
       x.Shelf>=0&&x.Depot>=0&&x.BuyerCats>=0&&x.SellerCats>=0;
    static bool SameAmounts(Stamp a,Stamp b)=>a.StockRevision==b.StockRevision&&a.BuyerUnits==b.BuyerUnits&&
       a.Shelf==b.Shelf&&a.Depot==b.Depot&&a.BuyerCats==b.BuyerCats&&a.SellerCats==b.SellerCats;
    static bool Current(Ticket t,long tick)=>tick>=t.IssuedTick&&tick<t.Spec.Expires;

    // This method is an integration boundary, not a way to infer consent. Only
    // the future confirmed quantity callback may produce a matching dispatch.
    // The trade host must preserve exact invocation identity, not reconstruct it
    // from quantities, a command string, tick proximity, or either trade result.
    internal Ticket? Arm(Spec spec,Stamp selected,Row row,object nativeDispatch)
    {
       lock(gate){
          if(!Valid(selected)||spec.ProposedOrder==Guid.Empty||spec.Immediate is <=0 or >4096||
             spec.Deferred is <=0 or >4096||spec.Immediate+spec.Deferred>4096||
             selected.Shelf!=spec.Immediate||selected.Depot<spec.Deferred||nativeDispatch is null||
             row.Index<0||row.Revision!=selected.StockRevision||!Key(row.Token,4096)||
             (row.ExactNative is {} native&&(row.Token!="native-typed"||native.Index!=row.Index||native.Record!=selected.Source.Record||native.Quantity!=spec.Immediate))||
             (row.ExactNative is null&&row.Token=="native-typed")||
             spec.Expires<=selected.Tick||spec.Expires-selected.Tick>4500)return null;
          if(current is {} prior){
             if(selected.Tick<(prior.Manifest is null?prior.Ticket.Spec.Expires:prior.ProofExpires))return null;
             current=null;
          }
          var ticket=new Ticket(Guid.NewGuid(),spec,selected,row);
          current=new(ticket,nativeDispatch,null);
          return ticket;
       }
    }

    internal bool Submit(Ticket expected,Observation observed)
    {
       lock(gate){
          if(current is not {Proof:null} slot||!ReferenceEquals(slot.Ticket,expected))return false;
          // A failed observation can never be retried under the same ticket.
          current=null;
          if(!ReferenceEquals(slot.Dispatch,observed.NativeDispatch)||observed.Selected!=expected.Row||
             expected.Row.ExactNative is {} exact&&!ReferenceEquals(exact,observed.Selected.ExactNative)||
             !Valid(observed.Before)||!Valid(observed.After)||!Same(expected.Source,observed.Before.Source)||
             !Same(expected.Source,observed.After.Source))return false;
          var before=observed.Before;var after=observed.After;var sale=observed.Event;
          if(!Current(expected,before.Tick)||before.Tick!=after.Tick||sale.Tick!=before.Tick||
             !SameAmounts(expected.Selection,before)||after.StockRevision<before.StockRevision||
             sale is not {EventCount:1,WindowBuy:true,Delivered:true,Buyback:false}||
             sale.Buyer!=expected.Source.Session.Buyer||sale.Seller!=expected.Source.Session.Seller||
             sale.Record!=expected.Source.Record||sale.Units!=expected.Spec.Immediate||sale.Paid<=0||
             before.Shelf<sale.Units||before.Depot<expected.Spec.Deferred||
             before.BuyerUnits>long.MaxValue-sale.Units||before.BuyerCats<sale.Paid||
             before.SellerCats>long.MaxValue-sale.Paid||after.BuyerUnits!=before.BuyerUnits+sale.Units||
             after.Shelf!=before.Shelf-sale.Units||after.Depot!=before.Depot||
             after.BuyerCats!=before.BuyerCats-sale.Paid||after.SellerCats!=before.SellerCats+sale.Paid)return false;
          current=slot with{Proof=new Receipt(expected,before,after,sale)};
          return true;
       }
    }

    // Host-only entry: sample sealed synchronously inside the observed sale invocation.
    // The supplied opaque physical depot must have been resolved in that invocation.
    internal bool SubmitWithManifest(Ticket ticket,Observation observed,PhysicalHandshake.Snapshot manifest,object depot,long lifetime)
    {
       lock(gate){
          if(current is not {Proof:null} slot||!ReferenceEquals(slot.Ticket,ticket))return false;
          var a=observed.After;var s=a.Source.Session;
          if(lifetime is <1 or >90||a.Tick>long.MaxValue-lifetime||manifest is null||depot is null||
             manifest.Context.Tick!=a.Tick||!ReferenceEquals(manifest.Context.World,s.World)||
             !ReferenceEquals(manifest.Context.Mount,s.Window)||!manifest.Owns(s.Depot,s.Owner,depot)){
             current=null;return false;
          }
          if(!Submit(ticket,observed)||current is not {Proof:not null} proof)return false;
          current=proof with {Manifest=manifest,ProofExpires=a.Tick+lifetime,Depot=depot};
          return true;
       }
    }
    // No UI-frame or synthetic stock revisions are compared here. The dispatch
    // remains bound to its original deadline; only proof pickup gets a new bound.
    internal Receipt? TakeComplete(Ticket ticket,Stamp fresh,PhysicalHandshake.Snapshot manifest,object depot,PhysicalHandshake.Policy policy)
    {
       lock(gate){
          if(current is not {Proof:{} r,Manifest:{} post,Depot:{} actual} slot||!ReferenceEquals(slot.Ticket,ticket))return null;
          current=null;
          var a=r.After;var s=a.Source.Session;
          if(policy!=PhysicalHandshake.Policy.SnapshotEqualityOnly||!Valid(fresh)||!Same(fresh.Source,a.Source)||
             !ReferenceEquals(actual,depot)||manifest is null||!manifest.Owns(s.Depot,s.Owner,depot)||
             fresh.Tick<a.Tick||fresh.Tick>=slot.ProofExpires||manifest.Context.Tick!=fresh.Tick||
             fresh.BuyerUnits!=a.BuyerUnits||fresh.Shelf!=a.Shelf||fresh.Depot!=a.Depot||
             fresh.BuyerCats!=a.BuyerCats||fresh.SellerCats!=a.SellerCats||
             !PhysicalHandshake.Matches(post,manifest,policy,slot.ProofExpires-a.Tick))return null;
          return r;
       }
    }
    // Stamp is a fresh post-sale source/actor/stock observation, using the same
    // authoritative revision series as the after-stamp. The original clicked
    // row may have vanished; only the sealed after-stamp must still match.
    internal Receipt? Take(Ticket expected,Stamp fresh)
    {
       lock(gate){
          if(current is not {Proof:{} proof,Manifest:null} slot||!ReferenceEquals(slot.Ticket,expected))return null;
          current=null;
          var a=proof.After;
          if(!Valid(fresh)||!Same(expected.Source,fresh.Source)||!Current(expected,fresh.Tick)||fresh.Tick<a.Tick||
             !SameAmounts(a,fresh))return null;
          return proof;
       }
    }

    // The caller must invoke this on a native close/unmount (including a reopen),
    // or Clear(null) for destruction of the entire runtime host.
    internal void Clear(Session? exact)
    {
       lock(gate)
          if(exact is null||current is {} slot&&SameSession(slot.Ticket.Source.Session,exact))current=null;
    }
}
