using System;

namespace BridgeMarket.Wandering;

// Pure witness only; does not move inventory, settle money or persist a receipt.
internal static class VisitReceipt
{
    internal enum Origin { Unknown, Generated, Produced, PurchasedVerified, VerifiedBootstrap }
    internal enum Result { Match, AlreadyRecorded, BadIdentity, UntrustedOrigin, Stale, InvalidTerms, DeltaMismatch }

    internal sealed record Key(string Save, string Warehouse, string Template, string Visit, string Transaction,
        ulong Seller, ulong Keeper, string Source, string Destination, string SellerPurse, string BuyerPurse,
        string Lot, string Sku);

    internal sealed record Proof(Key Key, Origin Origin, long VerifiedUnits);

    internal sealed record Quote(Key Key, long Revision, long Maximum, long UnitPrice);

    internal sealed record Snapshot(Key Key, long Revision, bool TradeWindowIdle, bool SellerEligibleAndInReach,
        bool KeeperAuthorized, long SellerUnits, long KeeperUnits, long SellerFunds, long BuyerFunds, long DepotUnits);

    internal static Result Observe(Quote quote, Proof proof, Snapshot before, Snapshot after, long accepted, bool receiptAlreadyRecorded)
    {
        if (receiptAlreadyRecorded) return Result.AlreadyRecorded;
        var k = quote.Key;
        if (k != proof.Key || k != before.Key || k != after.Key || k.Seller == 0 || k.Keeper == 0 ||
            k.Seller == k.Keeper || k.Source == k.Destination || k.BuyerPurse == k.SellerPurse ||
            Array.Exists(new[] {k.Save, k.Warehouse, k.Template, k.Visit, k.Transaction, k.Source,
                k.Destination, k.BuyerPurse, k.SellerPurse, k.Lot, k.Sku}, string.IsNullOrWhiteSpace))
            return Result.BadIdentity;
        if (proof.Origin is not (Origin.Produced or Origin.PurchasedVerified or Origin.VerifiedBootstrap) ||
            proof.VerifiedUnits < accepted || proof.VerifiedUnits > before.SellerUnits)
            return Result.UntrustedOrigin;
        if (quote.Revision < 0 || before.Revision != quote.Revision || after.Revision <= before.Revision ||
            !before.TradeWindowIdle || !after.TradeWindowIdle || !before.SellerEligibleAndInReach ||
            !after.SellerEligibleAndInReach || !before.KeeperAuthorized || !after.KeeperAuthorized)
            return Result.Stale;
        if (accepted <= 0 || accepted > quote.Maximum || quote.UnitPrice <= 0 || accepted > long.MaxValue / quote.UnitPrice ||
            !NonNegative(before) || !NonNegative(after)) return Result.InvalidTerms;
        var total = accepted * quote.UnitPrice;
        if (before.SellerUnits - after.SellerUnits != accepted ||
            after.KeeperUnits - before.KeeperUnits != accepted ||
            after.SellerFunds - before.SellerFunds != total ||
            before.BuyerFunds - after.BuyerFunds != total ||
            before.DepotUnits != after.DepotUnits) return Result.DeltaMismatch;
        return Result.Match;
    }

    private static bool NonNegative(Snapshot s) =>
        s.SellerUnits >= 0 && s.KeeperUnits >= 0 && s.SellerFunds >= 0 && s.BuyerFunds >= 0 && s.DepotUnits >= 0;
}
