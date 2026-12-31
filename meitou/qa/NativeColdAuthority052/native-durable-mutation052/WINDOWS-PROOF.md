# Windows Meitou 0.52 detached cold authority / M01-M28

Actual local test time: 2026-12-31T23:35:44.2926811+03:00

## Scope
Port of v25 source checkpoint. Stock Windows Meitou 0.52 native SDK DLLs, .NET 11.0.101, local NTFS. Fresh synthetic FCS and detached native worlds only. No MeitouClient process, original game files, normal player profiles, user saves, or network service. No full release acceptance.
No private key or generated binary/save included in source. Test-generated PKCS8 key resides only in fresh output authority directory outside the native save; Windows ACL restricts inherited access to current test account. Do not copy run artifacts.

Windows port: keep exclusive OS FileStream lock, exclusive CreateNew hold file, exact ECDSA predecessor/lineage/epoch checks; write-through and Flush(true) on files, same-directory MoveFileExW REPLACE_EXISTING | WRITE_THROUGH (no cross-volume copy). Normalize archive-relative slashes. Windows directory fsync not implemented: proves actual process-exit fail-closed behavior, not hardware/power-loss safety, physical storage corruption resistance, privileged full-key/branch rollback, distributed locks, or shipping game integration. No automatic release on elapsed time.

## Build
Native SDK build finished 0 warnings, 0 errors. Windows stock DLL SHA256 (read-only):
Meitou.Core.dll 226F90AC3D74529BA88273C6CB3659F141534FFACA21A29D40BDCA6884BB5EAF
Meitou.Data.dll 48720B3967CB5A3543DBC04CCE9D39757998067787D46FBD1774A863BE96C194
Meitou.Simulation.dll 3F9F2A8A737EC02F7EE706B91A36BFBA5D0F008D1474F09755DFBCF1404B92E4
CoreMathSharp.dll B189661A17C1C35C09800170E784066DADFF778A4156C01E4B05A086BEC3C03D

## Actual test traces (synthetic only)

### generate.log

PASS JOURNAL single actual native World unified causal journal: 5 production, 3 pickup, 3 deposit, 2 use, 1 paid market
PASS JOURNAL actual native SaveCapture raw native anchor independently sealed before sidecar
PASS JOURNAL external authority CAS bootstrap epoch1 durable
PASS JOURNAL duplicate bootstrap denied
PASS JOURNAL independent ECDSA signed and pinned external head written outside native archive
BOOTSTRAP_NATIVE_EPOCH1_ONLY
PASS cold-after-sale

### contender-a.log

MUTATION_OS_PROCESS 19360 mode=mutate
PASS JOURNAL durably exclusive mutation binds exact native cold physical state
PASS JOURNAL native no-event guard then authenticated actual cold work links
PASS JOURNAL one physical raw capability from signed prior real native outputs
PASS EPOCH2 cold exact one-lot claim consumed only on native input receipt
PASS EPOCH2 cold exact one-lot claim consumed only on native input receipt
PASS EPOCH2 native cold second full product chain
PASS EPOCH2 fresh cold native NPC paid exact physical product, not replayed prior warm receipt
PASS EPOCH2 warm retained physical item unchanged; second native consumed or exact delivered variant
PASS EPOCH2 spent raw receipts cannot reoffer after second sale
PASS EPOCH2 120 further native ticks no third sale or duplicated custody with active dispatcher exhausted
COLD_NEW_NATIVE_PAID tick=3099 oldWarmTick=3464 price=60 buyer=9940->9880 seller=10060->10120 retained=False
PASS JOURNAL durable granted fresh native epoch appended one actual new paid event
PASS JOURNAL native new archive and old immutable before external commit
PASS JOURNAL durable grant consumed by atomic next-head CAS
PASS JOURNAL exact durable mutation grant cannot commit again
MUTATION_COMMITTED A9824A27D2278EDE5CEF31802C4B9BF0FEB52441E09FB73D307F5BD1FD99DFCB

### contender-b.log

MUTATION_OS_PROCESS 10356 mode=mutate
MUTATION_DENIED_HELD

### replay.log

MUTATION_OS_PROCESS 10892 mode=mutate
MUTATION_DENIED_NOT_LATEST

### latest-cold.log

MUTATION_OS_PROCESS 5656 mode=allow
FRESH_PROCESS pid=5656 expected=allow
PASS JOURNAL fresh process native SaveLoader populated all seven stable actors
PASS JOURNAL fresh process latest signed checkpoint exact actual physical native state
PASS JOURNAL fresh process no new paid/use event or changed physical state after 120 native ticks
FRESH_LATEST_OK epoch=2 paid=120

### old-cold.log

MUTATION_OS_PROCESS 9464 mode=deny
FRESH_PROCESS pid=9464 expected=deny
FRESH_DENIED before native activation: not latest authority

### crash-assertions.txt

CRASH_PROCESS_EXIT=73
PASS native archive tree/head exact unchanged
PASS same durable hold remains
PASS no epoch2 archive created
PASS fresh mutation + read-only denied before native activation

### crash-mutate-denied.log

MUTATION_OS_PROCESS 18496 mode=mutate
MUTATION_DENIED_AUTHORITY unresolved mutation hold

### crash-cold-denied.log

MUTATION_OS_PROCESS 14516 mode=deny
FRESH_PROCESS pid=14516 expected=deny
FRESH_DENIED before native activation: unresolved mutation hold

Competing process outcome: A=19360 exit=0; B=10356 exit=0

## Reproduce
From the sibling-source layout, execute Run-Windows.ps1 with a fresh RunRoot under D:\Kenshi-LEB-Test and an explicit local .NET 11 dotnet.exe; default MeitouSdk is the isolated lab client SDK. The script refuses reparse paths or a non-NTFS D volume. Keep all outputs local; source files only for version control.

## Independent reproducibility run
Run-Windows.ps1 executed end-to-end from fresh synthetic path, build 0 warnings/errors, all six aggregate checks below, exit 0. No user save or game mounted.

PASS contenders A=12964/exit=0, B=18500/exit=0, winner=contender-a
PASS second actual native paid chain plus once-only CAS
PASS stale mutation and stale cold read refused
PASS latest actual cold restored all seven actors, physical state and paid=120
PASS crash exit73, native archive/tree/head/hold unchanged, no epoch2
PASS crash mutation + read-only denied before native activation

