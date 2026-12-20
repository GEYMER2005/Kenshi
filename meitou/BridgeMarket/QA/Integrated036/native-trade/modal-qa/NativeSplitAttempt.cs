using System;
namespace LivingEconomyBridge.Trading;

internal readonly record struct NativeTradeQuote(Guid Epoch, ulong Seller, ulong Buyer, string Counter,
    string Row, long UnitPrice, long Revision)
{
    internal bool IsValid => Epoch != Guid.Empty && Seller != 0 && Buyer != 0 && Seller != Buyer &&
        !string.IsNullOrWhiteSpace(Counter) && !string.IsNullOrWhiteSpace(Row) && UnitPrice >= 0 && Revision >= 0;
    internal bool SameOffer(NativeTradeQuote next) => IsValid && next.IsValid && next.Revision >= Revision &&
        this == (next with { Revision = Revision });
}

// A row key must identify a compatible item variant, not just its base record; the live adapter also
// validates real containers, unreserved/owned warehouse units, and authoritative native delivery.
internal readonly record struct NativeTradeStock(int Immediate, int ConfirmedFreeWarehouse)
{
    internal bool IsValid => Immediate >= 0 && ConfirmedFreeWarehouse >= 0;
}

internal readonly record struct NativePurchasePlan(Guid Attempt, NativeTradeQuote Quote, int Immediate, int Deferred);

// Produced by the simulation adapter, never inferred from the UI click or sent by the buyer.
internal readonly record struct NativeImmediateReceipt(Guid Attempt, NativeTradeQuote Quote, int Delivered, bool Settled, NativeTradeQuote? RemainingQuote = null)
{
    // Warehouse-only plans have no native purchase to settle, so the trusted adapter may attest zero.
    internal static NativeImmediateReceipt NoImmediate(NativePurchasePlan plan) =>
        new(plan.Attempt, plan.Quote, 0, Settled: plan.Immediate == 0);
}

internal readonly record struct NativeRemainderPrompt(Guid Attempt, NativeTradeQuote Quote, int Units);
internal readonly record struct NativeDeferredOnlyIntent(Guid Attempt, NativeTradeQuote Quote, int Units);

internal sealed class NativeSplitAttempt
{
    readonly object gate = new();
    NativeTradeQuote pendingQuote;
    int stage; // 0 awaiting authoritative receipt, 1 awaiting choice, 2 terminal
    internal NativePurchasePlan Plan { get; }

    NativeSplitAttempt(NativePurchasePlan plan) => Plan = plan;

    internal static bool TryPlan(Guid attempt, NativeTradeQuote quote, NativeTradeStock stock,
        int requested, out NativeSplitAttempt? transaction)
    {
        transaction = null;
        if (attempt == Guid.Empty || !quote.IsValid || !stock.IsValid || requested <= 0 ||
            requested > (long)stock.Immediate + stock.ConfirmedFreeWarehouse) return false;
        int now = Math.Min(requested, stock.Immediate);
        transaction = new(new(attempt, quote, now, requested - now));
        return true;
    }

    internal bool TryCompleteImmediate(NativeImmediateReceipt receipt, out NativeRemainderPrompt prompt)
    {
        prompt = default;
        lock (gate)
        {
            if (stage != 0 || receipt.Attempt != Plan.Attempt || receipt.Quote != Plan.Quote) return false;
            stage = 2; // The correlated authoritative result is terminal, unless a prompt is issued below.
            if (!receipt.Settled || receipt.Delivered != Plan.Immediate || Plan.Deferred == 0) return false;
            var next = receipt.RemainingQuote ?? Plan.Quote;
            if (!Plan.Quote.SameOffer(next)) return false;
            pendingQuote = next;
            stage = 1;
            prompt = new(Plan.Attempt, pendingQuote, Plan.Deferred);
            return true;
        }
    }

    internal bool TryResolve(NativeRemainderPrompt prompt, bool accept, NativeTradeQuote currentQuote,
        int currentConfirmedFreeWarehouse, out NativeDeferredOnlyIntent intent)
    {
        intent = default;
        lock (gate)
        {
            if (stage != 1 || prompt.Attempt != Plan.Attempt || prompt.Quote != pendingQuote ||
                prompt.Units != Plan.Deferred) return false;
            stage = 2; // One decision; a stale accept must not resurrect when stock later changes.
            if (!accept || currentQuote != pendingQuote || currentConfirmedFreeWarehouse < Plan.Deferred) return false;
            intent = new(Plan.Attempt, pendingQuote, Plan.Deferred); // no wallet mutation, shelf sale, or reservation
            return true;
        }
    }
}



