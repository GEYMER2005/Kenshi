# Offline city porter vacancy ledger (.52 QA only)

Small serial admission/offer lifecycle backed by the existing discovery contract.
It is not a native controller, scheduler, wage system, shopping API, reservation of
stock or transfer implementation. No named character, town or commodity in the
ledger itself. The test names are synthetic IDs.

`TryOffer` takes the exact current NativeRead/Discovery.Pair, explicit owner/town
role+package+goal permit, and actual fresh free/resident/available generation
facts. It recomputes discovery from frozen slot and endpoint samples, and issues
an immutable scoped offer with world-ledger epoch, serial nonce, exact physical
recipient slot, donor and SKU, worker generation, native role/package/goal and
bounded expiry. One physical recipient/slot globally, even if a different donor,
recipe or owner is proposed; one live offer per generation. Identical Data.Id
at two different physical sites does not alias.

`TryAccept` checks the same exact generation, permit, unexpired nonce, fresh
native start/held receipt, no captivity/combat/conflicting duty and unchanged
physical scope, machine identities, recipe/slot/stock, and registry revision.
It is a bookkeeping receipt validation, not a way to invoke a goal. A genuine
native accepter is required: booleans alone cannot authenticate external agents.
No movement/stock/authority is implied.

An unaccepted expired/cancelled offer releases its vacancy without assigning
anyone. An accepted expired offer remains fenced until exact native End,
no remaining owned task, and independently confirmed no unsettled custody.
Duplicate or foreign receipts cannot release it. An adapter must acquire the
same serial offer before allowing Start, refuse activation if acceptance fails,
and never leave an unrecorded native job behind an unaccepted offer. A future
adapter unable to meet this contract must not mount the ledger. End verification
and custody evidence remain outside this module; no claim that SDK already
exposes them. Explicit admission must come from trusted real owner policy and
native decoded role/package, not broad free-owner census.

Suggested future integration: serial publication of immutable offers; only
immutable records may be read in native parallel IModGoal.Desire (never call
Snapshot or ledger there). In actual chooser serial Start/End re-read native
generation, owner, role, package, selection and demand, and consume the exact
receipt. Expiry is serial, never forced cancellation/reassignment of a real NPC.
A native job and its potential custody require separate runtime tests; do not
persist or restore a ledger from an unverified save. Each ledger is one world
epoch. This QA implementation is source-only and not mounted.

Test: dotnet run --project Porter.Tests.csproj (35 cases, .NET 11, no native
assembly or simulation loaded). Synthetic controls include duplicate vacancy,
alternate donor/SKU, wrong owner, unrelated package, stale and captive actors,
expiry boundary and accepted-expiry custody fence, duplicate/foreign receipt,
same-Data.Id distinct physical site, fractional input discovery with no writer,
and monotonic-clock rollback. Nothing is spawned or manufactured.
