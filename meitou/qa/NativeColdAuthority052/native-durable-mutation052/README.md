# M28 exact durable mutation grant across real OS processes (stock .52 only)

Independent synthetic source built from native-durable-authority052 and prior native epoch2 chain. No Windows/game/player save or MeitouClient/ModHost executable; no remote service. Test key and authority reside outside native archives in private temporary test directory. First process genuinely produces and sells one product through native autonomous workers, physical carrier, native Shopping, then actual SaveCapture publishes epoch1. Generator stops at epoch1; no detached continuation fallback. Next mutation is accessible only through persisted exclusive claim.

A second actual process verifies signed latest whole native archive and real prior causal payload, takes exclusive OS file lock and creates exact immutable hold (head hash, fresh token), flushes file and directory. No native world instantiated before claim. Same-head competing process cannot claim. No ordinary Publish bypass while hold exists. Grant binds exact actual cold SaveLoader state (all seven original stable NPC identities; physical checkpoint quantities, purses, items and variants), authenticates WorkGrant frame through signed full archive tree, restores only exact pre-authorized role links (not outputs), invokes genuine new native production and movement. Native raw stock picked from prior lawful physical outputs, actual new replenishment, two genuine ItemUse callbacks, finished product actual native output, same physical item delivered by porter, native Shopping paid 60. Old buyer retained item unchanged, second native item consumed, buyer9940→9880/vendor10060→10120. Journal appended 12 new rows to exact original 14, two paid total120. Actual new SaveCapture seals native raw/full, signs new external head with same explicit test signer, durable exclusive commit checks exact held token/head/signature/lineage/epoch/predicate and atomic rename + fsync directory. Retained hold serves permanent audit; same token cannot commit twice; no second mutation grant allowed in this bounded source even on new epoch.

Test runs two actual concurrent processes for same predecessor; one obtains hold and commits, other denies before physical native activation. Fresh OS process trying stale first archive refuses, latest epoch2 restores exact real native checkpoint (read-only), 120 additional native ticks unchanged. Old signed archive denied. Separate fresh fixture crashes abruptly via Environment.Exit(73) after durable hold and before any native world/event. Next process cannot re-claim; even read-only cold restore fails closed unresolved hold. Old native archive tree/head hash unchanged, hold intact, no new archive, no refunds, no replay. No automatic release on elapsed time. Only independent trusted recovery may decide unresolved state; none implemented.

Scope: no true power-loss, storage corruption immunity, privileged attacker resisting wholesale authority rollback, multi-host/distributed locks or external key service. Local Linux exclusive lock/atomic rename/fsync semantics only. Actual process exit before event tested; later post-event/pre-publication ambiguous state would conservatively hold, but not separately tested. One exact mutation capability for this synthetic lineage; no arbitrary multi-epoch grants, no general live integration. Native SDK canary, not user assembly. Prior role repair uses proven test seam, not full generalized release mechanism. Test key never included in deliverable.

Reproduce with SDK and linked files pinned as in native-durable-authority052. Use DOTNET_CLI_TELEMETRY_OPTOUT=1 for stock SDK CLI build; no rerunning or touching prior externally blocked client process.

    export DOTNET_CLI_TELEMETRY_OPTOUT=1
    dot=../workshop-fixture-check/runtime/sdk11/dotnet
    sdk="$(realpath ../offline-052/sdk/Meitou-0.52.0-linux-x64)"
    "$dot" build Journal.csproj -c Release --disable-build-servers -p:UseSharedCompilation=false --configfile NuGet.Config -p:MeitouSdk="$sdk"
    fixture="/tmp/leb-mutation-$(date +%s%N).mod"
    "$dot" bin/Release/net11.0/Journal.dll "$fixture"
    "$dot" bin/Release/net11.0/Journal.dll "$fixture" "$fixture.native-save" mutate &
    "$dot" bin/Release/net11.0/Journal.dll "$fixture" "$fixture.native-save" mutate &
    wait
    "$dot" bin/Release/net11.0/Journal.dll "$fixture" "$fixture.native-save" mutate
    "$dot" bin/Release/net11.0/Journal.dll "$fixture" "$fixture.native-save-epoch2" allow
    "$dot" bin/Release/net11.0/Journal.dll "$fixture" "$fixture.native-save" deny
    crash="/tmp/leb-crash-$(date +%s%N).mod"
    "$dot" bin/Release/net11.0/Journal.dll "$crash"
    "$dot" bin/Release/net11.0/Journal.dll "$crash" "$crash.native-save" crash # expected exit 73
    "$dot" bin/Release/net11.0/Journal.dll "$crash" "$crash.native-save" mutate
    "$dot" bin/Release/net11.0/Journal.dll "$crash" "$crash.native-save" deny

Pinned SDK SHA256: Meitou.Core.dll 7cadd8c573c1615c43e328b34cf8f8f583ae3f4688d5315f685f06bf6cfdad70; Meitou.Data.dll 7ee0eb14e055ba4b2244ee51ae220a09624ad1f84388a54b26e0e97556d36990; Meitou.Simulation.dll 46601c3bfb925ef5360c9daa7a6bd3fc96117a34781fb965991953cd28ac4b68; CoreMathSharp.dll b189661a17c1c35c09800170e784066dadff778a4156c01e4b05a086bec3c03d. RESULT.txt and CRASH-RESULT.txt contain native cuts and process controls. BUILD.txt zero warnings/errors.

## Windows detached verification (2026-12-31)

The original Linux proof and repro above remain historical. This source also supports Windows on a fixed local NTFS volume, with write-through file creation and same-directory MoveFileExW replacement, owner-only test authority ACL, and slash-normalized native archive seals. Windows directory fsync is not implemented. This is a process-exit fail-closed canary, not hardware power-loss durability or actual user-game release.

Use Run-Windows.ps1 with a fresh -RunRoot under D:\Kenshi-LEB-Test, an explicit local .NET 11 -Dotnet, and, if needed, an isolated -MeitouSdk directory under the lab. The script generates a fresh synthetic fixture and a throwaway test key in the run directory, verifies two separate processes competing for a single predecessor, exact cold restoration and replays, and a process exit73 unresolved-hold negative. Keep all generated keys, DLLs, saves and run directories out of Git. WINDOWS-PROOF.md records the completed Windows native tests.
## V2 per-predecessor audit (2026-12-31)

This version changes the authority implementation, not native mutation capability. The original Linux and V1 Windows one-successor reports remain historical. V2 creates an exact immutable hold per predecessor and immutable successor publication intent and signed-head archive; historical successful holds do not block a new current epoch. Current hold/intent fails closed with no automatic release, old token/head cannot commit, and Publish is bootstrap-only. Legacy directories are deliberately rejected and no real migration/recovery mechanism is shipped.

The copied native Windows canary still proves two real paid native sales only; independent authority-epoch-tests052 (same Authority.cs) proves three administrative successor CAS epochs without payment/stock/actor rows. See WINDOWS-EPOCH-V2-PROOF.md for both tests and boundaries.