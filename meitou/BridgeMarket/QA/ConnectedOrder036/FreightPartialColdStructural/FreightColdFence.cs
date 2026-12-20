namespace LivingEconomyBridge.Market;

// Structural witness only. A native adapter must supply exact identity, inventories,
// cash and archive provenance. These types do not move or create any items.
internal enum FreightResume { Reject, Awaiting, RecoverObservedOne, Complete }

internal sealed record FreightIdentity(string Route, ulong Carrier, string Depot, string Lot);
internal sealed record FreightStart(FreightIdentity Identity, long Units, long Baseline, long SquadCash, long PlayerCash);
internal sealed record FreightSnapshot(FreightIdentity Identity, long CarrierUnits, long DepotUnits, long SquadCash, long PlayerCash);

internal static class FreightColdFence
{
    // One means the only possibly unjournaled native operation was a one-unit unload
    // on this route. Never infer ownership from an untagged aggregate SKU.
    public static FreightResume Check(FreightStart start, long journalMoved, FreightSnapshot live,
        bool exactLotWitness, bool durableOneUnitIntent)
    {
        if (!exactLotWitness || start.Identity != live.Identity || !Valid(start.Identity) ||
            start.Baseline < 0 || start.Units <= 0 || start.Units > long.MaxValue - start.Baseline ||
            journalMoved < 0 || journalMoved > start.Units ||
            live.CarrierUnits < 0 || live.CarrierUnits > start.Units ||
            live.DepotUnits < start.Baseline || live.SquadCash != start.SquadCash || live.PlayerCash != start.PlayerCash)
            return FreightResume.Reject;
        long observed = start.Units - live.CarrierUnits;
        if (live.DepotUnits - start.Baseline != observed)
            return FreightResume.Reject;
        if (observed == journalMoved)
            return observed == start.Units ? FreightResume.Complete : FreightResume.Awaiting;
        if (durableOneUnitIntent && observed > journalMoved && observed - journalMoved == 1)
            return FreightResume.RecoverObservedOne; // reconcile journal, never move the observed unit again
        return FreightResume.Reject;
    }

    private static bool Valid(FreightIdentity identity) =>
        identity.Carrier != 0 && !string.IsNullOrWhiteSpace(identity.Route)
        && !string.IsNullOrWhiteSpace(identity.Depot) && !string.IsNullOrWhiteSpace(identity.Lot);
}
