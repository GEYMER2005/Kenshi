using System;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;

namespace LivingEconomyBridge.ConnectedOrder;

/// Equality fence between a bounded prevalidated custody journal and an independent
/// native save-field stamp. Digest is for equality/consistency, not authorization.
internal static class CustodySaveFence
{
    internal const int Limit=131072;
    internal enum Check { Missing, Exact, InFlightOrMismatch }
    static bool Key(string? x)=>x is {Length:>0 and <=128}&&x==x.Trim()&&
              x.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.');
    static string Revision(long revision)=>revision.ToString(CultureInfo.InvariantCulture);
    internal static string? InFlight(string lineage,long next)
       =>Key(lineage)&&next>=0?$"hold|{lineage}|{Revision(next)}":null;
    internal static string? Commit(string lineage,long rev,ReadOnlySpan<byte> validatedBytes)
       =>Key(lineage)&&rev>=0&&validatedBytes.Length is >0 and <=Limit
         ?$"committed|{lineage}|{Revision(rev)}|{Convert.ToHexString(SHA256.HashData(validatedBytes))}":null;
    // Explicit virgin enrollment, if authorized, is a separate host operation.
    // Missing or stale evidence in any existing scope is never a new ledger.
    internal static Check Match(string? native,string lineage,long rev,ReadOnlySpan<byte> validatedBytes)
    {
       if(native is null&&validatedBytes.IsEmpty)return Check.Missing;
       var expected=Commit(lineage,rev,validatedBytes);
       return native is not null&&expected is not null&&string.Equals(native,expected,StringComparison.Ordinal)
          ?Check.Exact:Check.InFlightOrMismatch;
    }
}
