namespace LivingEconomyBridge.Trading;

internal readonly record struct CustodyOrder(string Business, string Warehouse, string Variant, long Order,
    ulong Keeper, ulong Porter, ulong Customer)
{
    internal bool Valid => Exact(Business) && Exact(Warehouse) && Exact(Variant) && Order > 0 &&
        Keeper != 0 && Porter != 0 && Customer != 0 && Keeper != Porter && Porter != Customer && Keeper != Customer;
    static bool Exact(string s) => !string.IsNullOrWhiteSpace(s) && s.Length <= 160 &&
        s == s.Trim() && !s.Any(char.IsControl);
}

internal enum CustodyMoveKind { WarehouseToKeeper, KeeperToPorter, PorterToCustomer, MissingAtKeeper, MissingAtPorter }
internal enum CustodyStage { Reserved, KeeperHolding, PorterHolding, InProgress, Delivered, ResolvedWithLoss }
internal enum CustodyMoveResult { Applied, AlreadyApplied, Rejected }

internal readonly record struct CustodyAttestation(Guid TransferId, CustodyOrder Identity, CustodyMoveKind Kind,
    ulong From, ulong To, int Units, bool PhysicalVerified, bool SourceAccessible);

internal readonly record struct CustodyTotals(int WarehouseReserved, int KeeperHeld, int PorterHeld, int Delivered, int Lost)
{
    internal long Sum => (long)WarehouseReserved + KeeperHeld + PorterHeld + Delivered + Lost;
    internal CustodyStage Stage
    {
        get
        {
            if (WarehouseReserved == 0 && KeeperHeld == 0 && PorterHeld == 0)
                return Lost == 0 ? CustodyStage.Delivered : CustodyStage.ResolvedWithLoss;
            if (Delivered > 0 || Lost > 0 ||
                (WarehouseReserved > 0 ? 1 : 0) + (KeeperHeld > 0 ? 1 : 0) + (PorterHeld > 0 ? 1 : 0) > 1)
                return CustodyStage.InProgress;
            return KeeperHeld > 0 ? CustodyStage.KeeperHolding :
                PorterHeld > 0 ? CustodyStage.PorterHolding : CustodyStage.Reserved;
        }
    }
}

internal sealed record CustodyCheckpoint(int Version, CustodyOrder Identity, int ReservedInitially,
    CustodyTotals Totals, CustodyAttestation[] Events);

internal sealed class WarehouseOrderCustody
{
    internal const int MaximumOrder = 10000;
    internal const int MaximumEvents = MaximumOrder * 3; // Each unit can traverse at most three edges.
    const int Version = 1;

    readonly object gate = new();
    readonly Dictionary<Guid, CustodyAttestation> seen = new();
    readonly List<CustodyAttestation> moves = new();
    CustodyTotals totals;

    internal CustodyOrder Identity { get; }
    internal int ReservedInitially { get; }
    internal CustodyTotals Totals { get { lock (gate) return totals; } }

    WarehouseOrderCustody(CustodyOrder identity, int units)
    {
        Identity = identity;
        ReservedInitially = units;
        totals = new(units, 0, 0, 0, 0);
    }

    // The adapter must supply confirmed, accessible stock free of other orders and create at most one
    // authoritative ledger per business/order after its atomic warehouse reservation.
    internal static bool TryReserve(CustodyOrder identity, int units, int confirmedAccessibleFree,
        bool warehouseAccessible, out WarehouseOrderCustody? order)
    {
        order = null;
        if (!identity.Valid || units is <= 0 or > MaximumOrder || !warehouseAccessible ||
            confirmedAccessibleFree < units) return false;
        order = new(identity, units);
        return true;
    }

    // Adapter attestations are trusted evidence from the simulation, not commands from click handlers.
    // The adapter commits the physical move exactly once and persists the matching attestation;
    // deliveredNow is an accounting trigger only. No money or actual inventory is moved here.
    internal CustodyMoveResult Apply(CustodyAttestation a, out int deliveredNow)
    {
        lock (gate)
        {
            deliveredNow = 0;
            if (a.Identity != Identity || a.TransferId == Guid.Empty || a.Units <= 0 ||
                !a.PhysicalVerified || !a.SourceAccessible) return CustodyMoveResult.Rejected;
            if (seen.TryGetValue(a.TransferId, out var previous))
                return previous == a ? CustodyMoveResult.AlreadyApplied : CustodyMoveResult.Rejected;
            if (moves.Count >= MaximumEvents) return CustodyMoveResult.Rejected;
            var t = totals;
            switch (a.Kind)
            {
                case CustodyMoveKind.WarehouseToKeeper when a.From == 0 && a.To == Identity.Keeper && a.Units <= t.WarehouseReserved:
                    t = t with { WarehouseReserved = t.WarehouseReserved - a.Units, KeeperHeld = t.KeeperHeld + a.Units };
                    break;
                case CustodyMoveKind.KeeperToPorter when a.From == Identity.Keeper && a.To == Identity.Porter && a.Units <= t.KeeperHeld:
                    t = t with { KeeperHeld = t.KeeperHeld - a.Units, PorterHeld = t.PorterHeld + a.Units };
                    break;
                case CustodyMoveKind.PorterToCustomer when a.From == Identity.Porter && a.To == Identity.Customer && a.Units <= t.PorterHeld:
                    t = t with { PorterHeld = t.PorterHeld - a.Units, Delivered = t.Delivered + a.Units };
                    deliveredNow = a.Units;
                    break;
                case CustodyMoveKind.MissingAtKeeper when a.From == Identity.Keeper && a.To == 0 && a.Units <= t.KeeperHeld:
                    t = t with { KeeperHeld = t.KeeperHeld - a.Units, Lost = t.Lost + a.Units };
                    break;
                case CustodyMoveKind.MissingAtPorter when a.From == Identity.Porter && a.To == 0 && a.Units <= t.PorterHeld:
                    t = t with { PorterHeld = t.PorterHeld - a.Units, Lost = t.Lost + a.Units };
                    break;
                default:
                    return CustodyMoveResult.Rejected;
            }
            totals = t;
            seen.Add(a.TransferId, a);
            moves.Add(a);
            return CustodyMoveResult.Applied;
        }
    }

    internal CustodyCheckpoint Export()
    {
        lock (gate) return new(Version, Identity, ReservedInitially, totals, moves.ToArray());
    }

    // The outer persisted order is authority for the identity and original reservation.
    // Replayed delivery signals are ignored. Unsupported or corrupt state never becomes live.
    internal static bool TryRestore(CustodyCheckpoint? checkpoint, CustodyOrder expected, int authoritativeReservation,
        out WarehouseOrderCustody? order)
    {
        order = null;
        if (checkpoint is null || checkpoint.Version != Version || checkpoint.Identity != expected ||
            !expected.Valid || authoritativeReservation is <= 0 or > MaximumOrder ||
            checkpoint.ReservedInitially != authoritativeReservation || checkpoint.Events is null ||
            checkpoint.Events.Length > MaximumEvents) return false;
        var candidate = new WarehouseOrderCustody(expected, authoritativeReservation);
        foreach (var a in checkpoint.Events)
            if (candidate.Apply(a, out _) != CustodyMoveResult.Applied) return false;
        if (candidate.totals != checkpoint.Totals) return false;
        order = candidate;
        return true;
    }
}


