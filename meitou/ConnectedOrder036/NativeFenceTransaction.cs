using System;

namespace LivingEconomyBridge.ConnectedOrder;

/// Phase ordering for a native custody mutation. A setter returning normally
/// is not proof: some native save fields can reject or mask a write.
internal static class NativeFenceTransaction
{
    internal enum Outcome { HoldNotWitnessed, MutationNotAttested, CommitNotWitnessed, Committed }

    internal static bool PutExact(Action<string> write, Func<string?> read, string expected)
    {
        write(expected);
        return string.Equals(read(), expected, StringComparison.Ordinal);
    }

    internal static Outcome Attest(Action<string> write, Func<string?> read,
        string hold, string commit, Func<bool> executeAndVerify)
    {
        if (!PutExact(write,read,hold)) return Outcome.HoldNotWitnessed;
        if (!executeAndVerify()) return Outcome.MutationNotAttested;
        // A nested writer replacing HOLD invalidates the transaction. Never
        // certify a native mutation under a marker we no longer own.
        if (!string.Equals(read(),hold,StringComparison.Ordinal)) return Outcome.CommitNotWitnessed;
        return PutExact(write,read,commit) ? Outcome.Committed : Outcome.CommitNotWitnessed;
    }
}
