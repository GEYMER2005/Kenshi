# Shared independent D QA client slot

The Holy Farm parallel runner and the Flour runner (including the paid
portal diagnostic, which is a Flour mode) hold the same
`Local\KenshiLEBDQA052Exclusive` mutex before checking for an occupied
process/port or starting a lab client. The lease spans the entire run,
including normal exits and any paired control/active or nav-prime
restart. Per-suite locks and the separate non-D game workflow remain.
An abandoned lease is acquired normally, but never bypasses the
existing executable-path/port checks. A pre-existing D lab client is not
stopped or taken over. Stage-only preparation never holds the D client
lease and has no path to a game launch.

On cleanup, only a process handle returned by this runner at launch
and matching its exact expected D executable can be terminated; verify
it has exited before releasing the shared lease. If its identity or
exit cannot be confirmed the lease is not explicitly released. A
subsequent process adopting an abandoned lease still checks actual D
clients. Never start a D lab game with a raw external command concurrently
with these guarded runners; any new independent D game launcher must
first use the same lease. This does not inspect or affect ordinary
profiles or processes beyond recognizing executable paths.
