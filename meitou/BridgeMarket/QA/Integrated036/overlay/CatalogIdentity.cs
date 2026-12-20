using System;
using System.Collections.Generic;

namespace LivingEconomyBridge.Meitou;

internal readonly record struct CatalogQuote(string Counter, string Item, Guid Epoch, long Revision, long UnitPrice)
{
    internal static Guid NewEpoch() => Guid.NewGuid();
    internal bool IsValid => !string.IsNullOrWhiteSpace(Counter) && !string.IsNullOrWhiteSpace(Item) &&
        Epoch != Guid.Empty && Revision >= 0 && UnitPrice >= 0;

    // expected must be the authoritative current row for the requested item/counter.
    internal bool Matches(CatalogQuote expected) => IsValid && expected.IsValid &&
        StringComparer.Ordinal.Equals(Counter, expected.Counter) &&
        StringComparer.Ordinal.Equals(Item, expected.Item) &&
        Epoch == expected.Epoch && Revision == expected.Revision && UnitPrice == expected.UnitPrice;
}

internal readonly record struct CatalogClaimKey(string Item, long OrderId)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(Item) && OrderId > 0;
    internal bool Matches(CatalogClaimKey expected) => IsValid && expected.IsValid &&
        StringComparer.Ordinal.Equals(Item, expected.Item) && OrderId == expected.OrderId;
}

internal enum CatalogTransportKind { Order, Return, Refill }

internal readonly record struct CatalogTransportKey(string Item, CatalogTransportKind Kind, long OrderId)
{
    internal bool IsValid => !string.IsNullOrWhiteSpace(Item) &&
        (Kind == CatalogTransportKind.Refill ? OrderId == 0 :
            (Kind is CatalogTransportKind.Order or CatalogTransportKind.Return) && OrderId > 0);
}

internal sealed class CatalogTransportSchedule
{
    internal CatalogTransportKey? Active {get; private set;}

    // All candidates must represent real desired work. Caller reports whether managed
    // cargo exists without an owner; this scheduler never adopts stock based on a matching SKU.
    internal bool TrySelect(IEnumerable<CatalogTransportKey> desired, bool hasUntrackedCargo,
        out CatalogTransportKey owner)
    {
        if(Active is {} active)
        {
            owner=active;
            return !hasUntrackedCargo;
        }
        owner=default;
        if(hasUntrackedCargo) return false;
        CatalogTransportKey? winner=null;
        foreach(var key in desired)
            if(key.IsValid && (winner is null || Compare(key,winner.Value)<0))winner=key;
        if(winner is not {} picked)return false;
        Active=picked;owner=picked;return true;
    }

    // Cold restore requires a separate validated persisted owner and pending ledger work.
    // Malformed restore cannot clear/reset a live owner or infer one from inventory.
    internal bool TryRestore(CatalogTransportKey? owner, bool ledgerMatches, bool hasUntrackedCargo)
    {
        if(Active is not null || hasUntrackedCargo || !ledgerMatches || owner is { IsValid: false }) return false;
        Active=owner;return true;
    }

    internal bool TryFinish(CatalogTransportKey owner, bool shipmentAccountedFor)
    {
        if(!shipmentAccountedFor || !owner.IsValid || Active!=owner)return false;
        Active=null;return true;
    }

    private static int Compare(CatalogTransportKey a,CatalogTransportKey b)
    {
        int kind=a.Kind.CompareTo(b.Kind);
        if(kind!=0)return kind;
        int item=StringComparer.Ordinal.Compare(a.Item,b.Item);
        return item!=0 ? item : a.OrderId.CompareTo(b.OrderId);
    }
}
