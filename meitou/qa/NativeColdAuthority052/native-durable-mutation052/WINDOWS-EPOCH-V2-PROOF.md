# Windows per-predecessor authority v2: M01/M28 QA only

Actual test time: 2026-12-31T23:42:37.1056971+03:00

## Design
V2 requires explicit fresh authority format marker. Legacy v1 single mutation-held is rejected, not silently migrated. Signed latest bytes must equal their immutable head-<sha256>.json archive. Claim hashes are canonical uppercase hexadecimal, tokens canonical Guid N. A current predecessor may have exactly one mutation-held-<head>.json, written CreateNew/Flush(true) under exclusive OS file lock. Its existence blocks all normal read and claim for that exact current head; historical completed holds do not block later valid current heads.
Successor commit validates current hash, exact held token, canonical held bytes, signed old/new head verification, same lineage and epoch+1 plus exact previous head. It writes never-overwritten mutation-resolved-<oldhead>.json intent first and flushes before creating immutable signed successor archive and replacing current pointer. If interrupted after intent but before pointer, the old current remains blocked; intent is not proof of completed commit. A pointer-only rollback to a prior head cannot reuse a token: resolution intent independently denies replay, even if its hold is missing. Publish now bootstrap-only with initialized marker; generic direct successor CAS is not an alternate mutation doorway.
Windows process-exit canary uses same fixed local NTFS / protected test-account ACL, write-through file creation, same-directory MoveFileExW write-through replacement. No portable Windows directory fsync. No promise of power-loss, whole-tree/key rollback resistance, distributed locking, automated resolution arbitration, or permissions against same privileged account. Immutable means the implementation never overwrites/deletes audit records; external privileged modification remains outside trust boundary. Audit grows one bounded record per successful/attempted mutation; retention must be reviewed separately. No production rollout or actual user saves.

## Real Windows native SDK regression, copied original synthetic fixture only
New V2 authority compiled with the existing Windows Meitou 0.52 native SDK canary and full native regression script completed exit 0, build 0 warnings/errors. This remains exactly two genuine native paid sales (60+60 cats), 26 causal journal rows, physical cold state + seven stable actors, actual crash exit73. The native JournalCold mutation mode is deliberately bounded to epoch1 -> epoch2; it does not dispatch a third native sale.

PASS contenders A=3928/exit=0, B=8580/exit=0, winner=contender-a
PASS second actual native paid chain plus once-only CAS
PASS stale mutation and stale cold read refused
PASS latest actual cold restored all seven actors, physical state and paid=120
PASS crash exit73, native archive/tree/head/hold unchanged, no epoch2
PASS crash mutation + read-only denied before native activation

Actual native success trace:
MUTATION_OS_PROCESS 3928 mode=mutate
COLD_NEW_NATIVE_PAID tick=3099 oldWarmTick=3464 price=60 buyer=9940->9880 seller=10060->10120 retained=False
PASS JOURNAL durable granted fresh native epoch appended one actual new paid event
PASS JOURNAL exact durable mutation grant cannot commit again
MUTATION_COMMITTED 15CE76EEC6872ECF748EAA1394CA99C1428BFBE3ED2F9D154633376A57DC78C6
MUTATION_OS_PROCESS 8580 mode=mutate
MUTATION_DENIED_HELD

## Detached authority-only administrative epochs (no invented payments)
Using exactly the same V2 Authority.cs, built standalone without native DLLs or physical economy rows. Four ECDSA-signed administrative heads and three successive grants/CAS. Two actual ready-barrier OS contender processes race at each predecessor; only one claim each. A new process verifies epoch2/3/4. Old tokens/head, wrong signature/lineage/predecessor/epoch, no hold and direct publication denied. All immutable historical audit bytes retained. Separate synthetic pointer-only rollback copy (no private key copied) verifies prior token denial even with historical hold removed and resolution intent intact; corrupted archive and format marker denied. Epoch4 process exit73 before event, latest remains four, no epoch5, old audit bytes and current hold remain unchanged. Actual process exit after hold tested; no claim that post-intent crash or power-loss was physically induced.

PASS signed epoch1 bootstrap
PASS duplicate bootstrap denied
PASS cannot bypass hold via direct successor publish
PASS no hold no commit
PASS epoch1 real contenders 20824,18016: one hold
PASS actual current unresolved hold blocks read and re-claim
PASS wrong token denied
PASS signed foreign lineage denied
PASS signed skipped epoch denied
PASS signed wrong predecessor denied
PASS incorrect signing key denied
PASS negative attempts do not change hold/head or write intent
CHILD_DENIED A pid=20824
CHILD_CLAIMED B pid=18016
PASS child commit exact successor
PASS child duplicate token rejected
PASS fresh reader exact signed epoch=2 pid=19944
PASS all historical audit objects immutable through successor
PASS cannot bypass hold via direct successor publish
PASS no hold no commit
PASS epoch2 real contenders 4184,15084: one hold
PASS actual current unresolved hold blocks read and re-claim
PASS wrong token denied
PASS signed foreign lineage denied
PASS signed skipped epoch denied
PASS signed wrong predecessor denied
PASS incorrect signing key denied
PASS all stale head/token pairs rejected
PASS negative attempts do not change hold/head or write intent
CHILD_CLAIMED A pid=4184
PASS child commit exact successor
PASS child duplicate token rejected
CHILD_DENIED B pid=15084
PASS fresh reader exact signed epoch=3 pid=19128
PASS all historical audit objects immutable through successor
PASS cannot bypass hold via direct successor publish
PASS no hold no commit
PASS epoch3 real contenders 8572,16948: one hold
PASS actual current unresolved hold blocks read and re-claim
PASS wrong token denied
PASS signed foreign lineage denied
PASS signed skipped epoch denied
PASS signed wrong predecessor denied
PASS incorrect signing key denied
PASS all stale head/token pairs rejected
PASS all stale head/token pairs rejected
PASS negative attempts do not change hold/head or write intent
CHILD_CLAIMED A pid=8572
PASS child commit exact successor
PASS child duplicate token rejected
CHILD_DENIED B pid=16948
PASS fresh reader exact signed epoch=4 pid=10400
PASS all historical audit objects immutable through successor
PASS three sequential grants/audits, four signed administrative heads
PASS rolled-back pointer denied even with valid old signed head/token and independent resolution audit
PASS missing old hold cannot bypass historical resolution intent
PASS current audit/head mismatch denied
PASS missing v2 format marker denied
PASS crash child obtained exact current hold pid=8864
PASS current epoch4 crash remains unresolved despite old completed history
PASS crash cannot bypass with ordinary successor and does not publish epoch5
PASS crash leaves all preceding audit bytes and current hold unchanged
AUTHORITY_EPOCH_TESTS_OK detached epochs=4 successors=3 real_contenders=6 crash_exit=73

## Reproduce
1. Preserve sibling native-durable-mutation052, native-npc-market-second-cold052 and authority-epoch-tests052. Native test: native-durable-mutation052/Run-Windows.ps1 with fresh isolated -RunRoot and local .NET11 -Dotnet, stock lab SDK; no client or user save. Detached test: authority-epoch-tests052/Run-Windows.ps1 with fresh isolated -RunRoot and local .NET11 -Dotnet. Output folders contain synthetic keys/saves, never commit them. Source-only QA, no ordinary game install.

## Reproducible detached runner rerun
Hardened runner checks plain fresh D paths and fixed marked synthetic test root. Initial extra safety check was accidentally placed before round directory creation, so that isolated harness run stopped after bootstrap (no claim). Corrected order; fresh runner run below exited 0 with build 0 warnings/errors. V2 authority itself was unchanged throughout.

PASS signed epoch1 bootstrap
PASS duplicate bootstrap denied
PASS cannot bypass hold via direct successor publish
PASS no hold no commit
PASS epoch1 real contenders 17484,15660: one hold
PASS actual current unresolved hold blocks read and re-claim
PASS wrong token denied
PASS signed foreign lineage denied
PASS signed skipped epoch denied
PASS signed wrong predecessor denied
PASS incorrect signing key denied
PASS negative attempts do not change hold/head or write intent
CHILD_CLAIMED A pid=17484
PASS child commit exact successor
PASS child duplicate token rejected
CHILD_DENIED B pid=15660
PASS fresh reader exact signed epoch=2 pid=21080
PASS all historical audit objects immutable through successor
PASS cannot bypass hold via direct successor publish
PASS no hold no commit
PASS epoch2 real contenders 18904,20816: one hold
PASS actual current unresolved hold blocks read and re-claim
PASS wrong token denied
PASS signed foreign lineage denied
PASS signed skipped epoch denied
PASS signed wrong predecessor denied
PASS incorrect signing key denied
PASS all stale head/token pairs rejected
PASS negative attempts do not change hold/head or write intent
CHILD_CLAIMED A pid=18904
PASS child commit exact successor
PASS child duplicate token rejected
CHILD_DENIED B pid=20816
PASS fresh reader exact signed epoch=3 pid=2868
PASS all historical audit objects immutable through successor
PASS cannot bypass hold via direct successor publish
PASS no hold no commit
PASS epoch3 real contenders 6240,17508: one hold
PASS actual current unresolved hold blocks read and re-claim
PASS wrong token denied
PASS signed foreign lineage denied
PASS signed skipped epoch denied
PASS signed wrong predecessor denied
PASS incorrect signing key denied
PASS all stale head/token pairs rejected
PASS all stale head/token pairs rejected
PASS negative attempts do not change hold/head or write intent
CHILD_CLAIMED A pid=6240
PASS child commit exact successor
PASS child duplicate token rejected
CHILD_DENIED B pid=17508
PASS fresh reader exact signed epoch=4 pid=17516
PASS all historical audit objects immutable through successor
PASS three sequential grants/audits, four signed administrative heads
PASS rolled-back pointer denied even with valid old signed head/token and independent resolution audit
PASS missing old hold cannot bypass historical resolution intent
PASS current audit/head mismatch denied
PASS missing v2 format marker denied
PASS crash child obtained exact current hold pid=2888
PASS current epoch4 crash remains unresolved despite old completed history
PASS crash cannot bypass with ordinary successor and does not publish epoch5
PASS crash leaves all preceding audit bytes and current hold unchanged
AUTHORITY_EPOCH_TESTS_OK detached epochs=4 successors=3 real_contenders=6 crash_exit=73
