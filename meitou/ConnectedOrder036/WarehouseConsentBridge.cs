using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Only binds an exact native modal reply to the pending quote and window.
/// Input bridge is deliberately independent of inventory and purse mutations.
internal sealed class WarehouseConsentBridge
{
    internal sealed record Session(string Lineage,string Business,string Counter,ulong NativeBuyer,ulong NativeSeller,
                                   int Seat,long WindowEpoch);
    internal sealed record Quote(Session Window,Guid RowToken,long RowRevision,Guid Order,string Variant,int Units,
                                 long UnitPrice,long QuoteExpires);
    internal sealed record Dialog(Guid Nonce,Quote Request);
    internal sealed record Acknowledgement(Dialog Issued,long AcceptedAt);
    readonly object gate=new();
    Session? visible;
    Dialog? prompt;
    Acknowledgement? accepted;
    long publishedRevision=-1;
    static bool Well(string? s,int max=512)=>s is {Length:>0}&&s.Length<=max&&s.Trim()==s;
    static bool Current(Session s)=>Well(s.Lineage)&&Well(s.Business)&&Well(s.Counter)&&s.Seat==0&&s.WindowEpoch>0&&
                                  s.NativeBuyer!=0&&s.NativeSeller!=0&&s.NativeBuyer!=s.NativeSeller;

    internal void Publish(Session? nativeWindow,long verifiedRevision)
    {
       lock(gate){
          if(nativeWindow is not {} incoming||!Current(incoming)||verifiedRevision<0){
             visible=null;prompt=null;publishedRevision=-1;return;
          }
          if(visible!=incoming||publishedRevision!=verifiedRevision)prompt=null;
          visible=incoming;publishedRevision=verifiedRevision;
       }
    }

    /// The world thread calls this after resolving the clicked token in the actual native
    /// trade frame and installing an exact quote. The renderer never supplies the terms.
    internal Dialog? Offer(Quote verified,long now)
    {
       lock(gate){
          if(visible!=verified.Window||verified.RowRevision!=publishedRevision||prompt is not null||accepted is not null||
             now<0||verified.QuoteExpires<=now||verified.QuoteExpires-now>4500||
             verified.RowToken==Guid.Empty||verified.Order==Guid.Empty||!Well(verified.Variant,4096)||
             verified.Units is <=0 or >4096||verified.UnitPrice is <=0 or >1_000_000)return null;
          prompt=new Dialog(Guid.NewGuid(),verified);
          return prompt;
       }
    }

    // Only the issued UI callback can enqueue these arguments; serial acceptance
    // also checks the effective live buyer/seller and latest snapshot revision.
    internal bool Reply(Guid issuedNonce,Session nativeWindow,bool yes,long currentRevision,long now)
    {
       lock(gate){
          if(prompt is not {} p||p.Nonce!=issuedNonce)return false;
          prompt=null;
          if(!yes||visible!=nativeWindow||p.Request.Window!=nativeWindow||publishedRevision!=currentRevision||
             p.Request.RowRevision!=currentRevision||now<0||now>=p.Request.QuoteExpires||accepted is not null)return false;
          accepted=new(p,now);
          return true;
       }
    }

    /// Consent is consumed exactly once. Closing the window after valid approval
    /// cannot annul already created real custody; caller owns exact claim/persistence.
    internal Acknowledgement? TakeAccepted(){
       lock(gate){var result=accepted;accepted=null;return result;}
    }
}
