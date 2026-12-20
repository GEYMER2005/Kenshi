namespace LivingEconomyBridge.ConnectedOrder;

/// Structural rebind of the actual native modal acknowledgement to a proposed
/// journal row. The serial caller must also revalidate the real stock and price.
internal static class ExactBusinessConsent
{
    internal static bool Matches(BusinessCustodyEnvelope.Scope scope,BusinessCustodyEnvelope.Row proposed,
                                 WarehouseConsentBridge.Acknowledgement accepted,long nativeTick,long logicalNow)
    {
       var dialog=accepted.Issued;var q=dialog.Request;var w=q.Window;var o=proposed.Offer;
       // The native callback lease can reset on process restart; the saved
       // pickup clock must be checked independently on its own time scale.
       return proposed is {Phase:BusinessCustodyEnvelope.Stage.Accepted,Physical:null}&&
              logicalNow>=0&&proposed.AcceptedAt==logicalNow&&proposed.PickupDeadline>logicalNow&&
              nativeTick>=0&&accepted.AcceptedAt==nativeTick&&q.QuoteExpires>nativeTick&&
              dialog.Nonce!=System.Guid.Empty&&dialog.Nonce==proposed.Consent&&q.RowToken!=System.Guid.Empty&&q.RowRevision>=0&&
              w.Seat==0&&w.WindowEpoch>0&&w.Lineage==scope.Lineage&&w.Lineage==o.Lineage&&w.Business==o.Business&&
              w.Counter==o.Counter&&w.NativeBuyer!=0&&w.NativeBuyer==scope.Buyer&&w.NativeBuyer==o.Buyer&&
              w.NativeSeller!=0&&w.NativeSeller==o.Seller&&q.Order!=System.Guid.Empty&&q.Order==o.Order&&
              q.Variant==o.Variant&&q.Units==o.Units&&q.UnitPrice==o.UnitPrice;
    }
}
