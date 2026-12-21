using System;
using System.Collections.Generic;
using System.Linq;

namespace LivingEconomyBridge.ConnectedOrder;

/// Structural gate only. Supply is the physical count in exactly one live depot inventory.
/// A queued order still occupies that grid; InTransit units must already have left it.
internal static class SharedPhysicalAdmission
{
    internal enum Outcome { Refused, Unavailable, Stale, Insufficient, Eligible }
    internal sealed record Observation(string Lineage, long Revision, long Tick, string Owner, string Site,
        string Record, string Variant, object Grid, int? Units);
    internal sealed record Binding(string Owner, string Site, object Grid);

    internal static Outcome Inspect(BusinessCustodyEnvelope.Scope scope, BusinessCustodyEnvelope.Snapshot journal,
        BusinessCustodyEnvelope.Row proposed, Observation stock, Binding forProposedCounter,
        IReadOnlyList<Binding> exactAllDepotBindings, long now)
    {
        if (BusinessCustodyEnvelope.Encode(scope, journal) is null ||
            proposed.Phase != BusinessCustodyEnvelope.Stage.Accepted ||
            BusinessCustodyEnvelope.Next(scope, journal, journal.Revision, proposed) is null)
            return Outcome.Refused;
        if (stock.Lineage != scope.Lineage || stock.Revision != journal.Revision || stock.Tick != now || now < proposed.AcceptedAt || now >= proposed.PickupDeadline)
            return Outcome.Stale;
        if (stock.Units is not >= 0 || stock.Grid is null || forProposedCounter.Grid is null ||
            stock.Site != proposed.OriginalDepot || stock.Owner != proposed.Offer.Owner ||
            forProposedCounter.Site != stock.Site || forProposedCounter.Owner != stock.Owner ||
            !ReferenceEquals(forProposedCounter.Grid, stock.Grid) ||
            stock.Record != proposed.Offer.Record || stock.Variant != proposed.Offer.Variant)
            return Outcome.Unavailable;
        // A genuine shared depot has one exact key, owner and live grid even if
        // multiple counters point at it. Aliasing under different keys is unsafe.
        var expected = scope.VerifiedBusinesses.Select(x => (x.Owner, x.Depot)).ToHashSet();
        if (exactAllDepotBindings is null || exactAllDepotBindings.Count != expected.Count ||
            exactAllDepotBindings.Any(x => x is null || x.Grid is null) ||
            !expected.SetEquals(exactAllDepotBindings.Select(x => (x.Owner, x.Site))) ||
            exactAllDepotBindings.Select(x => x.Site).Distinct(StringComparer.Ordinal).Count() != exactAllDepotBindings.Count ||
            exactAllDepotBindings.Select(x => x.Grid).Distinct(ReferenceEqualityComparer.Instance).Count()
                != exactAllDepotBindings.Count ||
            exactAllDepotBindings.Count(x => x.Owner == stock.Owner && x.Site == stock.Site &&
                ReferenceEquals(x.Grid, stock.Grid)) != 1)
            return Outcome.Unavailable;
        long outstanding = journal.Orders.Where(x => x.Phase == BusinessCustodyEnvelope.Stage.Accepted &&
            x.OriginalDepot == stock.Site && x.Offer.Owner == stock.Owner && x.Offer.Record == stock.Record &&
            x.Offer.Variant == stock.Variant).Sum(x => (long)x.Offer.Units);
        return (long)stock.Units.Value - outstanding < proposed.Offer.Units ? Outcome.Insufficient : Outcome.Eligible;
    }
}
